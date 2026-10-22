using System.Collections.Generic;
using UnityEngine;
using Friendslop.Common;
using UnityEngine.Rendering;
using Unity.Netcode;

namespace Friendslop.Player
{
    // Hitting other cats: bat, shop weapons, boss stuns, knockback and burning. The server decides every hit.
    public partial class ShovelController
    {
        // --- Bat ---

        private float lastBatTime = -100f;       // owner: local swing cooldown
        private float serverLastBatTime = -100f; // server: the cooldown that counts
        private float launchedUntil;             // owner: no steering until then

        // First other cat along the aim ray, within range
        private ShovelController FindPlayer(Vector3 origin, Vector3 direction, float range)
        {
            int count = Physics.RaycastNonAlloc(origin, direction, HitBuffer, range, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            System.Array.Sort(HitBuffer, 0, count, ByDistance);
            for (int i = 0; i < count; i++)
            {
                var col = HitBuffer[i].collider;
                if (col.attachedRigidbody == rb) continue; // ourselves
                var other = col.GetComponentInParent<ShovelController>();
                if (other != null) return other;
                if (col.GetComponent<Game.BreakableBlock>() != null) return null; // a block is in the way
            }
            return null;
        }

        // The client only names a target; the server checks the bat, range, cooldown and that
        // the target is alive, then decides the launch velocity itself
        [ServerRpc]
        private void BatHitServerRpc(ulong targetClientId)
        {
            if (!ServerHasEffect(Game.PowerUpType.Bat) || !DiggingAllowed) return;
            if (targetClientId == PlayerId) return;
            if (Time.time - serverLastBatTime < Game.PowerUps.BatCooldown * 0.8f) return; // a little slack for lag
            if (gameManager != null && !gameManager.IsPlayerAlive(targetClientId)) return;

            var target = ById(targetClientId); // a person or a bot
            if (target == null) return;
            Vector3 delta = target.transform.position - transform.position;
            if (delta.magnitude > Game.PowerUps.BatReach + 1.5f) return; // positions lag a bit behind

            serverLastBatTime = Time.time;
            Vector3 flat = new Vector3(delta.x, 0f, delta.z);
            if (flat.sqrMagnitude < 0.01f) flat = transform.forward;
            Vector3 velocity = flat.normalized * Game.PowerUps.BatLaunchSpeed + Vector3.up * Game.PowerUps.BatLaunchUp;
            target.LaunchClientRpc(velocity, (int)Audio.Sound.BatHit);
            Game.GameManager.Instance?.CreditFall(targetClientId, PlayerId, Game.GameManager.FallCause.Whacked);
            Debug.Log($"[Friendslop] {gameManager?.NameOf(PlayerId)} batted {gameManager?.NameOf(targetClientId)}");
        }

        // --- Shop weapons (Golf Club, Sword) ---

        public const float WeaponReach = 3.2f;
        private const float GolfClubCooldown = 2.5f, SwordCooldown = 1.5f;
        private const float GolfClubLift = 14f;   // on top of the club's launch speed (its upgrade value)
        private const float SwordShove = 4f;

        private static float WeaponCooldown(Game.UpgradeType type) => type == Game.UpgradeType.GolfClub ? GolfClubCooldown : SwordCooldown;

        private float lastWeaponTime = -100f;       // owner: local swing cooldown
        private float serverLastWeaponTime = -100f; // server: the cooldown that counts
        private float weaponShownUntil;             // every peer: the weapon is in the cat's mouth until then
        private ShovelMeshBuilder.Held weaponShown;

        // Like the bat: the client names a target; the server checks the weapon is really theirs,
        // the range, the cooldown and that the target is alive, then decides what happens
        [ServerRpc]
        private void WeaponHitServerRpc(ulong targetClientId)
        {
            var weapon = Upgrades != null ? Upgrades.GetWeapon(PlayerId) : null;
            if (weapon == null || !DiggingAllowed || IsStunned) return;
            if (targetClientId == PlayerId) return;
            if (Time.time - serverLastWeaponTime < WeaponCooldown(weapon.type) * 0.8f) return; // a little slack for lag
            if (gameManager != null && !gameManager.IsPlayerAlive(targetClientId)) return;

            var target = ById(targetClientId); // a person or a bot
            if (target == null) return;
            Vector3 delta = target.transform.position - transform.position;
            if (delta.magnitude > WeaponReach + 1.5f) return; // positions lag a bit behind

            serverLastWeaponTime = Time.time;
            Vector3 flat = new Vector3(delta.x, 0f, delta.z);
            if (flat.sqrMagnitude < 0.01f) flat = transform.forward;
            flat.Normalize();

            if (weapon.type == Game.UpgradeType.GolfClub)
            {
                // FORE: clean across the arena
                target.LaunchClientRpc(flat * weapon.value + Vector3.up * GolfClubLift, (int)Audio.Sound.BatHit);
            }
            else
            {
                target.LaunchClientRpc(flat * SwordShove + Vector3.up * 2f, (int)Audio.Sound.BatHit);
                target.StunClientRpc(weapon.value);
            }
            WeaponSwungClientRpc((int)weapon.type);
            Game.GameManager.Instance?.CreditFall(targetClientId, PlayerId, Game.GameManager.FallCause.Whacked);
            Debug.Log($"[Friendslop] {gameManager?.NameOf(PlayerId)} hit {gameManager?.NameOf(targetClientId)} with {weapon.upgradeName}");
        }

        // Everyone sees the weapon come out for the swing
        [ClientRpc]
        private void WeaponSwungClientRpc(int weaponType)
        {
            weaponShown = (Game.UpgradeType)weaponType == Game.UpgradeType.GolfClub ? ShovelMeshBuilder.Held.GolfClub : ShovelMeshBuilder.Held.Sword;
            weaponShownUntil = Time.time + 0.8f;
        }

        // --- Boss stun (Gorilla slam, Cheetah pounce) ---
        // Boss bots run on the host, so their BotBrain calls ServerBossStun directly; no client ever
        // asks for it. The server checks the cooldown, reach and target, then stuns, cracks the
        // floor under the target (Gorilla) and powers the boss up for a few seconds.

        private float serverLastBossStun = -100f;
        private float poweredUntil; // every peer; movement only reads it on the owner (the host)
        public bool IsPoweredUp => Boss != null && Time.time < poweredUntil;
        public bool BossStunReady => IsServer && Boss != null && Boss.stunSeconds > 0f && Time.time - serverLastBossStun >= Boss.stunCooldown;

        public bool ServerBossStun(ShovelController target)
        {
            if (!BossStunReady || target == null || target == this || !DiggingAllowed || IsStunned) return false;
            if (gameManager != null && !gameManager.IsPlayerAlive(target.PlayerId)) return false;
            if (target.IsStunned) return false; // no stun-locking
            if (target.Boss != null) return false; // bosses don't stun each other
            Vector3 delta = target.transform.position - transform.position;
            if (new Vector2(delta.x, delta.z).magnitude > Boss.stunReach || Mathf.Abs(delta.y) > 1.5f) return false;

            serverLastBossStun = Time.time;
            target.StunClientRpc(Boss.stunSeconds);
            if (Boss.stunCrackRadius > 0f)
            {
                // Never the blocks under the boss itself (half a block plus its body, plus a step)
                var arena = Game.ArenaManager.Instance;
                float spare = arena != null ? arena.blockSize * 0.5f + Boss.bodyRadius + 0.5f : 0f;
                arena?.ServerCrackAround(target.transform.position, Boss.stunCrackRadius, Boss.stunCrackProgress, transform.position, spare);
            }
            BossStunClientRpc(target.transform.position);
            Game.GameManager.Instance?.CreditFall(target.PlayerId, PlayerId, Game.GameManager.FallCause.Whacked);
            Debug.Log($"[Friendslop] {gameManager?.NameOf(PlayerId)} stunned {gameManager?.NameOf(target.PlayerId)}");
            return true;
        }

        [ClientRpc]
        private void BossStunClientRpc(Vector3 at)
        {
            if (Boss == null) return;
            poweredUntil = Time.time + Boss.powerUpSeconds;
            if (IsOwner && Boss.powerUpSeconds > 0f) airJumpsLeft++; // the extra air jump is usable right away
            bool gorilla = Boss.body == BossType.Body.Gorilla;
            Audio.SoundFx.PlayAt(Audio.Sound.BatHit, at, 0.9f, gorilla ? 0.7f : 1.1f);
            Audio.SoundFx.PlayAt(gorilla ? Audio.Sound.Earthquake : Audio.Sound.CheetahSnarl, at, gorilla ? 0.7f : 0.8f);
        }

        // --- Stun (Sword) ---

        private float stunnedUntil; // every peer: the owner can't move, jump, dig or use abilities; everyone sees stars
        public bool IsStunned => Time.time < stunnedUntil;
        private Transform stunStars;

        [ClientRpc]
        private void StunClientRpc(float seconds)
        {
            stunnedUntil = Mathf.Max(stunnedUntil, Time.time + Mathf.Clamp(seconds, 0f, 5f));
            if (IsMine) Audio.SoundFx.Play2D(Audio.Sound.HitWarning, 0.7f);
        }

        // Server: shove this player (Hellfire's fire jets, spike balls, eruptions). The server
        // decides the hit and the velocity; the owner's machine applies it.
        public void ServerKnockback(Vector3 velocity, Audio.Sound sound)
        {
            if (!IsServer) return;
            LaunchClientRpc(velocity, (int)sound);
            Game.GameManager.Instance?.CreditFall(PlayerId, ulong.MaxValue, Game.GameManager.FallCause.Hazard); // kill feed: the map did it
        }

        // Everyone hears the hit; only the victim's own machine moves them (movement is owner-authoritative)
        [ClientRpc]
        private void LaunchClientRpc(Vector3 velocity, int sound)
        {
            Audio.SoundFx.PlayAt((Audio.Sound)sound, transform.position + Vector3.up * (bodyHeight / 2f));
            if (!IsOwner) return;
            rb.linearVelocity = velocity;
            launchedUntil = Time.time + Game.PowerUps.BatStunSeconds;
        }

        // --- Burning (Hellfire: too many fire jet hits) ---

        private float burnUntil; // every peer: for the flames; the owner also moves slower
        public bool IsBurning => Time.time < burnUntil;

        public void ServerIgnite(float seconds)
        {
            if (IsServer) IgniteClientRpc(seconds);
        }

        [ClientRpc]
        private void IgniteClientRpc(float seconds)
        {
            burnUntil = Time.time + seconds;
            Audio.SoundFx.PlayAt(Audio.Sound.Ignite, transform.position + Vector3.up * (bodyHeight / 2f), 0.9f);
        }
    }
}
