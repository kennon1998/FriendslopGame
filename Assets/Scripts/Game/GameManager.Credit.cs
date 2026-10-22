using UnityEngine;
using Unity.Netcode;
using System.Collections.Generic;

namespace Friendslop.Game
{
    // Dig credit: who's to blame for each fall. SERVER-AUTHORITATIVE: the server notes the last
    // thing done to each player that could drop them (a block dug out from under them, a bat or
    // weapon hit, a hazard shove) and, when they're eliminated, credits it if it was recent enough.
    // Everyone gets one kill-feed event per fall (KillFeedUI words it).
    public partial class GameManager
    {
        public enum FallCause { DugOut, SelfDug, Whacked, Hazard, Crumbled, Swapped, HotPotato }

        [Header("Dig Credit")]
        [Tooltip("A dig / hit counts for a fall if the player is eliminated within this many seconds")]
        public float fallCreditSeconds = 6f;

        // Every peer: victim, who gets the credit (ulong.MaxValue = nobody), cause, a random seed for the wording
        public System.Action<ulong, ulong, FallCause, int> OnFallFeed;

        private struct Credit { public ulong by; public FallCause cause; public float at; }
        private readonly Dictionary<ulong, Credit> fallCredits = new();

        // Server: `by` just did something that may make `victim` fall. The latest one counts.
        public void CreditFall(ulong victim, ulong by, FallCause cause)
        {
            if (!IsServer || gameState.Value != GameState.Playing) return;
            fallCredits[victim] = new Credit { by = by, cause = cause, at = Time.time };
        }

        private void ClearFallCredits() => fallCredits.Clear();

        private void AnnounceFall(ulong victim)
        {
            ulong by = ulong.MaxValue;
            var cause = FallCause.Crumbled;
            if (fallCredits.TryGetValue(victim, out var c) && Time.time - c.at <= fallCreditSeconds)
            {
                by = c.by;
                cause = c.cause;
            }
            fallCredits.Remove(victim);
            if (cause == FallCause.DugOut && by == victim) cause = FallCause.SelfDug;
            if (cause == FallCause.Hazard) by = ulong.MaxValue;
            FallFeedClientRpc(victim, by, (int)cause, Random.Range(0, 10000));
            Debug.Log($"[Friendslop] Fall: {NameOf(victim)} ({cause}{(by != ulong.MaxValue ? $" by {NameOf(by)}" : "")})");
        }

        [ClientRpc]
        private void FallFeedClientRpc(ulong victim, ulong by, int cause, int seed)
        {
            OnFallFeed?.Invoke(victim, by, (FallCause)cause, seed);
        }
    }
}
