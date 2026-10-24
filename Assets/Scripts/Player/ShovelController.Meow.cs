using System.Collections.Generic;
using UnityEngine;
using Friendslop.Common;
using UnityEngine.Rendering;
using Unity.Netcode;

namespace Friendslop.Player
{
    // Meow and yowl, plus the head pop that shows who it was
    public partial class ShovelController
    {
        // --- Meow (T / Y): tap to meow, hold for a yowl. Works alive, dead, and in the lobby ---

        private const float MeowCooldown = 0.35f, YowlCooldown = 1.5f, YowlHoldSeconds = 0.45f;
        private float meowHeldSince = -1f;
        private bool yowledThisHold;
        private float serverLastMeow = -100f, serverLastYowl = -100f;

        private void CheckMeow()
        {
            if (IsBot) return; // bots meow through BotMeow
            if (Friendslop.UI.PauseMenu.IsOpen) return;
            if (GameInput.MeowPressed)
            {
                meowHeldSince = Time.time;
                yowledThisHold = false;
                MeowServerRpc(false);
            }
            else if (meowHeldSince >= 0f && GameInput.MeowHeld && !yowledThisHold && Time.time - meowHeldSince >= YowlHoldSeconds)
            {
                yowledThisHold = true;
                MeowServerRpc(true);
            }
            if (!GameInput.MeowHeld) meowHeldSince = -1f;
        }

        // Host: a bot meows (BotBrain)
        public void BotMeow(bool yowl) { if (IsBot && IsServer) MeowServerRpc(yowl); }

        // The server rate-limits so nobody can flood everyone's speakers. Yowls have their own
        // timer: every hold starts with a tap's meow, which must not block the yowl right after it.
        [ServerRpc]
        private void MeowServerRpc(bool yowl)
        {
            float now = Time.time;
            if (yowl)
            {
                if (now - serverLastYowl < YowlCooldown * 0.5f) return;
                serverLastYowl = now;
            }
            else if (now - serverLastMeow < MeowCooldown) return;
            serverLastMeow = now;
            MeowClientRpc(yowl);
        }

        [ClientRpc]
        private void MeowClientRpc(bool yowl)
        {
            // On the podium: the winner roars like a lion, everyone else mews like a kitten
            if (Friendslop.UI.PodiumScreen.HandleMeow(PlayerId)) return;

            // Each cat color has its own voice: lighter colors a little higher
            float pitch = 0.85f + 0.035f * Game.PlayerColors.IndexFor(PlayerId) + Random.Range(-0.03f, 0.03f);
            var sound = yowl ? Audio.Sound.Yowl : Audio.Sound.Meow;
            if (Boss != null)
            {
                // Bosses have their own voices; a little pitch spread so two gorillas differ
                sound = Boss.body == BossType.Body.Cheetah
                    ? (yowl ? Audio.Sound.CheetahSnarl : Audio.Sound.CheetahChirp)
                    : (yowl ? Audio.Sound.GorillaRoar : Audio.Sound.GorillaGrunt);
                pitch = 1f + Random.Range(-0.06f, 0.06f);
            }
            Audio.SoundFx.PlayAt(sound, EyePosition, yowl ? 1f : 0.85f, pitch);
            meowPopUntil = Time.time + (yowl ? (Boss != null && Boss.body == BossType.Body.Gorilla ? 2.2f : 1.4f) : 0.5f);
        }

        // The head puffs up a little while meowing, so you can see who it was
        private float meowPopUntil;

        private void UpdateMeowPop()
        {
            if (modelGen == null || modelGen.ModelRoot == null) return;
            float left = meowPopUntil - Time.time;
            if (left < -0.5f) return; // settled back to normal size; leave the scale alone
            float pop = left > 0f ? 1f + 0.06f * Mathf.Sin(Mathf.Clamp01(left * 2f) * Mathf.PI) : 1f;
            modelGen.ModelRoot.localScale = Vector3.one * (bodyHeight / 2f) * pop;
        }
    }
}
