using System.Collections.Generic;
using UnityEngine;
using Friendslop.Common;
using UnityEngine.Rendering;
using Unity.Netcode;

namespace Friendslop.Player
{
    // Ghost cats: knocked-out players fly around the arena and boo blocks
    public partial class ShovelController
    {
        // --- Ghost cats: knocked out mid-round, you float around the arena and can boo blocks ---
        // Every peer works out who's a ghost from the synced player list. Ghosts have no collider
        // (nothing hits them, they hit nothing), no gravity, and a see-through look. The owner flies
        // its ghost (movement stays owner-authoritative); boos are checked by the server.

        private const float GhostSpeed = 7f, BooCooldown = 8f, BooReach = 7f;
        private bool ghostApplied;
        private float lastBooTime = -100f, serverLastBooTime = -100f;

        public bool IsGhost
        {
            get
            {
                if (IsBot) return false; // a knocked-out bot just waits for the next round
                var gm = Game.GameManager.Instance;
                if (gm == null || !gm.IsSpawned) return false;
                var state = gm.CurrentState;
                return (state == Game.GameState.Playing || state == Game.GameState.RoundOver) && !gm.IsPlayerAlive(PlayerId);
            }
        }

        public float BooSecondsLeft => Mathf.Max(0f, BooCooldown - (Time.time - lastBooTime));

        // Every peer, every frame: switch in or out of ghost form
        private void UpdateGhost()
        {
            bool ghost = IsGhost;
            if (ghost == ghostApplied) return;
            ghostApplied = ghost;

            var capsule = GetComponent<CapsuleCollider>();
            if (capsule != null) capsule.enabled = !ghost;
            if (IsOwner)
            {
                rb.useGravity = !ghost;
                rb.linearVelocity = Vector3.zero;
                var arena = Game.ArenaManager.Instance;
                if (ghost && arena != null)
                {
                    // Back up into the arena, just under the roof, to haunt
                    var spot = new Vector3(0f, arena.RoofY - 2.5f, 0f);
                    rb.position = spot;
                    transform.position = spot;
                    SendSnapshot(now: true);
                }
            }

            if (ghost) ApplyGhostLook();
            else RebuildModel(); // solid again for the next round
        }

        // Pale and see-through, no shadow
        private void ApplyGhostLook()
        {
            if (modelGen == null || modelGen.ModelRoot == null) return;
            var mat = ProceduralPrimitives.Mat(new Color(0.85f, 0.92f, 1f, 0.4f), ProceduralPrimitives.Look.Glass);
            foreach (var r in modelGen.ModelRoot.GetComponentsInChildren<Renderer>(true))
            {
                var mats = new Material[r.sharedMaterials.Length];
                for (int i = 0; i < mats.Length; i++) mats[i] = mat;
                r.sharedMaterials = mats;
                r.shadowCastingMode = ShadowCastingMode.Off;
            }
        }

        // Owner, FixedUpdate: free flight. Space rises, C / LB sinks; stays inside the arena.
        private void GhostMove()
        {
            float up = 0f;
            if (!UI.PauseMenu.IsOpen && !Friendslop.Camera.FirstPersonCamera.Following)
                up = (GameInput.JumpHeld ? 1f : 0f) - (GameInput.GhostDownHeld ? 1f : 0f);
            rb.linearVelocity = (moveInput + Vector3.up * up) * GhostSpeed;

            var arena = Game.ArenaManager.Instance;
            if (arena == null) return;
            float half = arena.ArenaWidth / 2f - 0.5f;
            var p = rb.position;
            var clamped = new Vector3(Mathf.Clamp(p.x, -half, half), Mathf.Clamp(p.y, arena.KillPlaneY + 3f, arena.RoofY - 0.8f), Mathf.Clamp(p.z, -half, half));
            if (clamped != p) rb.position = clamped;
        }

        // Owner: dig input while a ghost = boo the block you're looking at
        private void TryBoo()
        {
            if (BooSecondsLeft > 0f || Friendslop.Camera.FirstPersonCamera.Following) return;
            if (FindBlock(EyePosition, AimDirection(), BooReach) == null) return;
            lastBooTime = Time.time;
            BooServerRpc(EyePosition, AimDirection());
        }

        // Checked like a dig: really a ghost, cooldown, eyes where the server thinks they are
        [ServerRpc]
        private void BooServerRpc(Vector3 origin, Vector3 direction)
        {
            if (!IsGhost) return;
            if (Time.time - serverLastBooTime < BooCooldown * 0.9f) return;
            if ((origin - LatestEyePosition).sqrMagnitude > 9f) return;
            direction = direction.sqrMagnitude > 0f ? direction.normalized : Vector3.down;
            var block = FindBlock(origin, direction, BooReach);
            if (block == null) return;
            serverLastBooTime = Time.time;
            Game.ArenaManager.Instance?.ServerBoo(block);
        }
    }
}
