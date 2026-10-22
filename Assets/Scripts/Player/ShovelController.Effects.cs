using System.Collections.Generic;
using UnityEngine;
using Friendslop.Common;
using UnityEngine.Rendering;
using Unity.Netcode;

namespace Friendslop.Player
{
    // Power-up effects, shop upgrade stats and orb pickups
    public partial class ShovelController
    {
        // ===================== Power-up effects =====================
        // Tracked on every peer: the owner uses them for gameplay (movement, input, camera),
        // everyone uses them for visuals (mud on slowed players, the glowing Big Dig shovel).

        private readonly Dictionary<Game.PowerUpType, float> effectEndsAt = new();
        // Server only: effects whose rules the server enforces (dig radius, reach, bat hits)
        private readonly Dictionary<Game.PowerUpType, float> serverEffectEndsAt = new();
        private bool ServerHasEffect(Game.PowerUpType type) => serverEffectEndsAt.TryGetValue(type, out float end) && Time.time < end;

        public bool HasEffect(Game.PowerUpType type) => effectEndsAt.TryGetValue(type, out float end) && Time.time < end;
        public float EffectTimeLeft(Game.PowerUpType type) => effectEndsAt.TryGetValue(type, out float end) ? Mathf.Max(0f, end - Time.time) : 0f;

        public float CurrentBuffMultiplier =>
            (HasEffect(Game.PowerUpType.SpeedBoost) ? Game.PowerUps.SpeedMultiplier : 1f) *
            (HasEffect(Game.PowerUpType.SlowTrap) ? Game.PowerUps.SlowMultiplier : 1f) *
            (IsBurning ? Game.ArenaManager.BurnSpeedMultiplier : 1f) *
            (Upgrades != null ? Upgrades.GetMoveSpeedMultiplier(PlayerId) : 1f);

        // Start (or extend) an effect on this player from outside a power-up orb (Blind Toss, Earthquake)
        public void ApplyEffect(Game.PowerUpType type, float seconds)
        {
            float end = Time.time + seconds;
            if (!effectEndsAt.TryGetValue(type, out float current) || current < end)
                effectEndsAt[type] = end;
        }

        // ===================== Shop upgrades =====================
        // Stacks are synced by UpgradeSystem. Movement ones apply here on the owner (movement is
        // owner-authoritative); dig speed and radius are enforced by the server in the dig RPC.

        private static Game.UpgradeSystem Upgrades => Game.UpgradeSystem.Instance;

        private float JumpUpgradeMultiplier => Upgrades != null ? Upgrades.GetJumpForceMultiplier(PlayerId) : 1f;

        public float DigCooldown => (shovelType != null ? shovelType.digCooldown : 0.25f) /
            Mathf.Max(0.01f, Upgrades != null ? Upgrades.GetDigSpeedMultiplier(PlayerId) : 1f);

        private bool HasFeatherFall => Upgrades != null && Upgrades.HasFeatherFall(PlayerId);

        private bool OnEnemyIcePatch => Upgrades != null && Upgrades.IsOnEnemyIce(PlayerId, transform.position);

        // Feather Fall: a gentle top speed while falling, so drops to the next floor are soft and steerable
        private void ApplyFeatherFall()
        {
            if (!HasFeatherFall) return;
            float maxFall = Upgrades.FeatherFallMaxSpeed;
            var v = rb.linearVelocity;
            if (v.y < -maxFall) rb.linearVelocity = new Vector3(v.x, -maxFall, v.z);
        }

        // The local player's most recent grab, for the on-screen flash
        public Game.PowerUpType LastGrabbed { get; private set; }
        public float LastGrabbedTime { get; private set; } = -100f;

        // Called on every peer for every shovel when anyone grabs an orb
        public void OnPowerUpGrabbed(ulong grabberId, Game.PowerUpType type)
        {
            var info = Game.PowerUps.Get(type);
            bool isGrabber = PlayerId == grabberId;
            bool affected = info.hitsOthers ? !isGrabber : isGrabber;

            if (affected)
                effectEndsAt[type] = Time.time + info.duration; // grabbing again refreshes

            if (isGrabber && IsMine)
            {
                LastGrabbed = type;
                LastGrabbedTime = Time.time;
                pendingPickupClaim = -1;
            }

            // Sounds only for the player on this machine: what you grabbed, or what hit you
            if (IsMine)
            {
                if (isGrabber) Audio.SoundFx.Play2D(Audio.Sound.Grab);
                else if (affected) Audio.SoundFx.Play2D(Audio.Sound.HitWarning, 0.8f);
                if (affected) Audio.SoundFx.Play2D(Audio.SoundFx.ForPowerUp(type));
            }
        }

        // Server-side part of a self effect (the grabber's own power-ups)
        public void ApplyPowerUpOnServer(Game.PowerUpType type, float duration)
        {
            serverEffectEndsAt[type] = Time.time + duration;
        }

        private int ServerDigRadius => Mathf.Min(Game.PowerUps.MaxDigRadius,
            (shovelType != null ? shovelType.digRadius : 1) + (ServerHasEffect(Game.PowerUpType.BigDig) ? Game.PowerUps.BigDigRadiusBonus : 0));

        private int pendingPickupClaim = -1;
        private float pendingClaimTime;

        // Owner touches an orb -> ask the server for it (once; the server decides)
        private void CheckPickups()
        {
            if (IsGhost) return; // ghosts can't grab orbs
            var arena = Game.ArenaManager.Instance;
            if (arena == null) return;
            if (pendingPickupClaim >= 0 && Time.time - pendingClaimTime < 1f) return;

            int id = arena.FindTouchedPickup(transform.position + Vector3.up * (bodyHeight / 2f));
            if (id < 0) return;
            pendingPickupClaim = id;
            pendingClaimTime = Time.time;
            if (IsBot) arena.ServerClaimPickup(this, id); // bots run on the host
            else arena.ClaimPickupServerRpc(id);
        }
    }
}
