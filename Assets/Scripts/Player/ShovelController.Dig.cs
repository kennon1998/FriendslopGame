using System.Collections.Generic;
using UnityEngine;
using Friendslop.Common;
using UnityEngine.Rendering;
using Unity.Netcode;

namespace Friendslop.Player
{
    // Digging: aim, block highlight, the dig request the server validates, step reports for block decay
    public partial class ShovelController
    {
        private Game.BreakableBlock targetBlock;

        // Same ray the server uses, so the highlighted block is exactly what a dig will hit
        // Shared hit buffer: these casts run every frame, so avoid allocating new arrays
        private static readonly RaycastHit[] HitBuffer = new RaycastHit[32];
        private static readonly IComparer<RaycastHit> ByDistance = Comparer<RaycastHit>.Create((a, b) => a.distance.CompareTo(b.distance));

        private static Game.BreakableBlock FindBlock(Vector3 origin, Vector3 direction, float range)
        {
            int count = Physics.RaycastNonAlloc(origin, direction, HitBuffer, range, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            System.Array.Sort(HitBuffer, 0, count, ByDistance);
            for (int i = 0; i < count; i++)
            {
                var col = HitBuffer[i].collider;
                var block = col.GetComponent<Game.BreakableBlock>();
                if (block != null) return block;
                if (col.GetComponentInParent<ShovelController>() != null) continue; // players (ourselves included) don't block
                return null; // a wall or Stone Garden pillar is in the way
            }
            return null;
        }

        // Where the crosshair points, as a direction from our eyes. In third person the camera
        // sits behind us, so cast from the camera first, then aim the dig from the eyes at that point.
        private Vector3 AimDirection()
        {
            if (IsBot) return LookDirection; // a bot aims with its own head, not the host's camera
            var cam = UnityEngine.Camera.main;
            if (cam == null) return LookDirection;

            Vector3 camPos = cam.transform.position;
            Vector3 camFwd = cam.transform.forward;
            Vector3 aimPoint = camPos + camFwd * 30f;

            int count = Physics.RaycastNonAlloc(camPos, camFwd, HitBuffer, 30f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            float best = float.MaxValue;
            for (int i = 0; i < count; i++)
            {
                var hit = HitBuffer[i];
                if (hit.collider.attachedRigidbody == rb) continue; // our own body
                if (hit.distance < best) { best = hit.distance; aimPoint = hit.point + camFwd * 0.05f; }
            }

            Vector3 dir = aimPoint - EyePosition;
            return dir.sqrMagnitude > 0.0001f ? dir.normalized : LookDirection;
        }

        private Game.GameManager gameManager;

        private bool DiggingAllowed
        {
            get
            {
                if (gameManager == null) gameManager = Game.GameManager.Instance;
                return gameManager == null || gameManager.DiggingAllowed;
            }
        }

        private void UpdateTarget()
        {
            if (IsBot) return; // the highlight is for the person at this machine
            var block = LookActive && DiggingAllowed ? FindBlock(EyePosition, AimDirection(), DigReach) : null;
            if (block == targetBlock) return;

            if (targetBlock != null) targetBlock.SetHighlighted(false);
            targetBlock = block;
            if (targetBlock != null) targetBlock.SetHighlighted(true);
        }

        private void HandleDigInput()
        {
            if (IsBot) { if (botDig) TryDig(); return; } // BotBrain decides when
            // Only while the cursor is captured, so clicking menus never digs
            if (LookActive && GameInput.DigHeld) // left mouse / right trigger
            {
                if (IsGhost) TryBoo(); else TryDig();
            }
        }

        private void TryDig()
        {
            if (shovelType == null || !DiggingAllowed || !CanDig) return;
            if (IsStunned) return;
            if (Time.time - lastDigTime < DigCooldown) return;

            // Shop weapon: swinging at a cat up close hits them instead of digging
            var weapon = Upgrades != null ? Upgrades.GetWeapon(PlayerId) : null;
            if (weapon != null && Time.time - lastWeaponTime >= WeaponCooldown(weapon.type))
            {
                var victim = FindPlayer(EyePosition, AimDirection(), WeaponReach);
                if (victim != null)
                {
                    lastDigTime = lastWeaponTime = Time.time;
                    netIsDigging.Value = true;
                    OnDig?.Invoke();
                    WeaponHitServerRpc(victim.PlayerId);
                    StartCoroutine(ResetDigFlag());
                    return;
                }
            }

            // Bat: swinging at a nearby cat hits them instead of digging
            if (HasEffect(Game.PowerUpType.Bat) && Time.time - lastBatTime >= Game.PowerUps.BatCooldown)
            {
                var victim = FindPlayer(EyePosition, AimDirection(), Game.PowerUps.BatReach);
                if (victim != null)
                {
                    lastDigTime = lastBatTime = Time.time;
                    netIsDigging.Value = true;
                    OnDig?.Invoke();
                    BatHitServerRpc(victim.PlayerId);
                    StartCoroutine(ResetDigFlag());
                    return;
                }
            }

            lastDigTime = Time.time;
            netIsDigging.Value = true;
            OnDig?.Invoke();
            Audio.SoundFx.Play2D(Audio.Sound.DigSwing, 0.5f, Random.Range(0.9f, 1.15f));

            // Clients break the block on their own screen right away; the server confirms (or the
            // block pops back if it disagrees). The host is the server, so it never needs to guess.
            if (!IsServer && targetBlock != null) targetBlock.PredictBreak();

            DigRequestServerRpc(EyePosition, AimDirection());

            StartCoroutine(ResetDigFlag());
        }

        private System.Collections.IEnumerator ResetDigFlag()
        {
            yield return new WaitForSeconds(0.15f);
            netIsDigging.Value = false;
        }

        // Range and radius come from the server's copy of the shovel type, never from the client
        [ServerRpc]
        private void DigRequestServerRpc(Vector3 origin, Vector3 direction)
        {
            // Blocks are unbreakable during the 3-2-1 countdown and between rounds
            if (shovelType == null || !DiggingAllowed || !CanDig) return; // a non-digging boss (Cheetah) never digs

            // Reject digs from somewhere the server doesn't think this player's eyes are
            if ((origin - LatestEyePosition).sqrMagnitude > 9f) return;

            if (!TakeServerDigToken()) return;

            int radius = ServerDigRadius; // includes Big Dig
            direction = direction.sqrMagnitude > 0f ? direction.normalized : Vector3.down;

            // Looks through players (including our own capsule) to the first block
            var block = FindBlock(origin, direction, ReachFor(ServerHasEffect(Game.PowerUpType.LongShovel)));
            if (block == null) return;

            block.BreakBlock(PlayerId);
            if (radius > 1)
                BreakNeighbors(block.transform.position, radius);

            // Dig Radius upgrade (server's synced copy): one extra block per stack, in a line
            // from the dug block in the direction you're facing
            int extra = Upgrades != null ? Upgrades.GetExtraDigBlocks(PlayerId) : 0;
            if (extra > 0) BreakInLine(block.transform.position, direction, extra);
        }

        private void BreakInLine(Vector3 center, Vector3 direction, int count)
        {
            Vector3 flat = new Vector3(direction.x, 0f, direction.z);
            if (flat.sqrMagnitude < 0.0001f) flat = new Vector3(transform.forward.x, 0f, transform.forward.z); // looking straight down
            // Snap to the grid: whichever of x / z you're facing more along
            Vector3 step = Mathf.Abs(flat.x) > Mathf.Abs(flat.z) ? new Vector3(Mathf.Sign(flat.x), 0f, 0f) : new Vector3(0f, 0f, Mathf.Sign(flat.z));
            for (int i = 1; i <= count; i++)
            {
                foreach (var col in Physics.OverlapSphere(center + step * i, 0.3f))
                {
                    var next = col.GetComponent<Game.BreakableBlock>();
                    if (next != null) next.BreakBlock(PlayerId);
                }
            }
        }

        // Server-side dig rate limit, so a modified client can't dig faster than its shovel's
        // cooldown. A small burst is allowed because lag can deliver several digs at once;
        // on average it still can't beat one dig per cooldown.
        const float DigBurst = 3f;
        private float serverDigTokens = DigBurst;
        private float serverDigTokensAt;

        private bool TakeServerDigToken()
        {
            float cooldown = Mathf.Max(0.05f, DigCooldown);
            serverDigTokens = Mathf.Min(DigBurst, serverDigTokens + (Time.time - serverDigTokensAt) / cooldown);
            serverDigTokensAt = Time.time;
            if (serverDigTokens < 1f) return false;
            serverDigTokens -= 1f;
            return true;
        }

        private void BreakNeighbors(Vector3 center, int radius)
        {
            float blockSize = 1f;
            for (int x = -(radius - 1); x <= (radius - 1); x++)
            {
                for (int z = -(radius - 1); z <= (radius - 1); z++)
                {
                    if (x == 0 && z == 0) continue;
                    Vector3 checkPos = center + new Vector3(x * blockSize, 0f, z * blockSize);
                    Collider[] hits = Physics.OverlapSphere(checkPos, 0.3f);
                    foreach (var col in hits)
                    {
                        var block = col.GetComponent<Game.BreakableBlock>();
                        if (block != null) block.BreakBlock(PlayerId);
                    }
                }
            }
        }

        // ===================== Step reports (block decay) =====================

        private Game.BreakableBlock lastStepBlock;

        // Tell the server the moment we step onto a new block, from our exact position
        private void ReportStep()
        {
            if (IsGhost) { lastStepBlock = null; return; } // ghosts don't crumble blocks
            // Outside a live round, forget the last block, so standing still when "GO" hits
            // still counts as stepping on it
            if (!DiggingAllowed) { lastStepBlock = null; return; }

            var block = Game.ArenaManager.BlockUnder(transform.position);
            if (block == lastStepBlock) return;
            lastStepBlock = block;
            if (block == null || block.IsBroken) return;
            var arena = Game.ArenaManager.Instance;
            if (arena == null) return;
            if (IsBot) arena.ServerStep(this, block.NetworkObjectId); // bots run on the host
            else arena.ReportStepServerRpc(block.NetworkObjectId);
        }
    }
}
