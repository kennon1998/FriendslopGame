using System.Collections.Generic;
using UnityEngine;
using Unity.Netcode;
using static Friendslop.Common.ProceduralPrimitives;

namespace Friendslop.Game
{
    // Orbs that do more than start a timed effect:
    //   Swap: the grabber trades places with a random living cat, instantly.
    //   Hot Potato: an 8 second bomb over the grabber's head. Touch another cat to pass it (no
    //   instant pass-backs). When it blows, a 3x3 hole goes through the holder's floor and every
    //   floor below it, and the holder is thrown up; the last one to pass it gets the credit.
    // SERVER-AUTHORITATIVE: the host picks swap targets, tracks who holds the bomb, detects passes
    // from player positions, and breaks the blocks. The holder and fuse end are synced; every peer
    // draws the bomb from them. Movement stays owner-authoritative: the host asks each owner to
    // teleport itself (ShovelController.TeleportTo).
    public partial class ArenaManager
    {
        [Header("Hot Potato")]
        public float potatoFuseSeconds = 8f;
        [Tooltip("Touching within this distance (feet to feet) passes the bomb")]
        public float potatoPassDistance = 1.3f;
        [Tooltip("The one who just passed it can't get it straight back for this long")]
        public float potatoNoPassBackSeconds = 1f;
        public float potatoLaunch = 9f;

        private NetworkVariable<ulong> potatoHolder = new(ulong.MaxValue,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        private NetworkVariable<double> potatoBoomAt = new(0,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        private ulong potatoPasser = ulong.MaxValue; // server: who handed it to the current holder
        private float potatoNoPassBackUntil;

        public bool PotatoActive => potatoHolder.Value != ulong.MaxValue;
        public float PotatoSecondsLeft => PotatoActive ? Mathf.Max(0f, (float)(potatoBoomAt.Value - ServerNow)) : 0f;

        // Server, from ClaimPickupServerRpc once the grab is accepted
        private void OnSpecialOrbGrabbed(ulong grabber, PowerUpType type)
        {
            if (type == PowerUpType.Swap) DoSwap(grabber);
            else if (type == PowerUpType.HotPotato) GivePotato(grabber, ulong.MaxValue, freshFuse: true);
        }

        // Server, on every round reset
        private void ResetSpecialOrbs()
        {
            potatoHolder.Value = ulong.MaxValue;
            potatoBoomAt.Value = 0;
            potatoPasser = ulong.MaxValue;
        }

        // ===================== Swap =====================

        private void DoSwap(ulong grabberId)
        {
            var me = ShovelOf(grabberId);
            if (me == null) return;
            var others = new List<Player.ShovelController>();
            foreach (var kvp in NetworkManager.ConnectedClients)
            {
                if (kvp.Key == grabberId || (gameManager != null && !gameManager.IsPlayerAlive(kvp.Key))) continue;
                var shovel = ShovelOf(kvp.Key);
                if (shovel != null) others.Add(shovel);
            }
            if (others.Count == 0) return; // alone: nothing to swap with
            var them = others[Random.Range(0, others.Count)];

            Vector3 mine = me.transform.position + Vector3.up * 0.1f, theirs = them.transform.position + Vector3.up * 0.1f;
            me.TeleportTo(theirs);
            them.TeleportTo(mine);
            gameManager?.CreditFall(them.OwnerClientId, grabberId, GameManager.FallCause.Swapped);
            SwapFxClientRpc(mine, theirs);
            Debug.Log($"[Friendslop] {gameManager?.NameOf(grabberId)} swapped with {gameManager?.NameOf(them.OwnerClientId)}");
        }

        [ClientRpc]
        private void SwapFxClientRpc(Vector3 a, Vector3 b)
        {
            foreach (var p in new[] { a, b })
            {
                Audio.SoundFx.PlayAt(Audio.Sound.Swap, p, 0.9f);
                Burst(p + Vector3.up * 0.6f, Color.white, new Color(0.75f, 0.8f, 1f), 40, 4f, 0.35f, -0.2f);
            }
        }

        // ===================== Hot Potato =====================

        private void GivePotato(ulong holder, ulong passer, bool freshFuse)
        {
            potatoHolder.Value = holder;
            potatoPasser = passer;
            potatoNoPassBackUntil = Time.time + potatoNoPassBackSeconds;
            if (freshFuse) potatoBoomAt.Value = ServerNow + potatoFuseSeconds;
        }

        // Server, every frame while digging is allowed
        private void UpdatePotatoServer()
        {
            if (!PotatoActive) return;
            ulong holder = potatoHolder.Value;
            var holderShovel = ShovelOf(holder);
            if (holderShovel == null || (gameManager != null && !gameManager.IsPlayerAlive(holder)))
            {
                ResetSpecialOrbs(); // the holder fell or left: the bomb fizzles with them
                return;
            }

            if (ServerNow >= potatoBoomAt.Value)
            {
                Explode(holderShovel);
                return;
            }

            // Pass: the first other living cat touching the holder (not straight back to the passer)
            Vector3 hp = holderShovel.transform.position;
            foreach (var kvp in NetworkManager.ConnectedClients)
            {
                if (kvp.Key == holder || (gameManager != null && !gameManager.IsPlayerAlive(kvp.Key))) continue;
                if (kvp.Key == potatoPasser && Time.time < potatoNoPassBackUntil) continue;
                var other = ShovelOf(kvp.Key);
                if (other == null) continue;
                Vector3 d = other.transform.position - hp;
                if (new Vector2(d.x, d.z).magnitude > potatoPassDistance || Mathf.Abs(d.y) > 1.5f) continue;
                GivePotato(kvp.Key, holder, freshFuse: false);
                PotatoPassedClientRpc(kvp.Key);
                return;
            }
        }

        private void Explode(Player.ShovelController holder)
        {
            Vector3 at = holder.transform.position;
            ulong victim = holder.OwnerClientId, blame = potatoPasser;
            ResetSpecialOrbs();

            // Straight down through the holder's floor and every one below it
            for (int layer = LayerAt(at); layer < floorCount; layer++)
            {
                Vector3 center = CellCenter(new Vector3(at.x, -layer * floorGap, at.z));
                foreach (var col in Physics.OverlapBox(center, new Vector3(blockSize * 1.4f, blockHeight * 0.4f, blockSize * 1.4f)))
                {
                    var block = col.GetComponent<BreakableBlock>();
                    if (block != null && !block.IsBroken) block.BreakBlock();
                }
            }
            holder.ServerKnockback(Vector3.up * potatoLaunch, Audio.Sound.PotatoBoom);
            if (blame != ulong.MaxValue) gameManager?.CreditFall(victim, blame, GameManager.FallCause.HotPotato);
            PotatoBoomClientRpc(at);
        }

        [ClientRpc]
        private void PotatoPassedClientRpc(ulong newHolder)
        {
            var shovel = ShovelOf(newHolder);
            if (shovel != null) Audio.SoundFx.PlayAt(Audio.Sound.BatHit, shovel.EyePosition, 0.6f, 1.4f);
            if (Player.ShovelController.Local != null && Player.ShovelController.Local.OwnerClientId == newHolder)
                Audio.SoundFx.Play2D(Audio.Sound.HitWarning, 0.9f);
        }

        [ClientRpc]
        private void PotatoBoomClientRpc(Vector3 at)
        {
            Audio.SoundFx.PlayAt(Audio.Sound.PotatoBoom, at, 1f);
            Burst(at + Vector3.up * 0.5f, new Color(1f, 0.85f, 0.3f), new Color(1f, 0.3f, 0.05f), 120, 12f, 0.5f, 1.4f);
            Burst(at + Vector3.up * 0.5f, new Color(0.3f, 0.28f, 0.26f), new Color(0.1f, 0.1f, 0.1f), 50, 5f, 0.8f, -0.2f);
            StartCoroutine(EruptionFlash(at));
            var me = Player.ShovelController.Local;
            if (me != null && (me.transform.position - at).magnitude < 8f) me.ApplyEffect(PowerUpType.ScreenShake, 0.5f);
        }

        // ===================== The bomb (every peer) =====================

        private Transform potatoVisual;
        private float lastFuseHiss;

        private void AnimatePotato()
        {
            var holder = PotatoActive ? ShovelOf(potatoHolder.Value) : null;
            if (holder == null)
            {
                if (potatoVisual != null) potatoVisual.gameObject.SetActive(false);
                return;
            }
            if (potatoVisual == null) potatoVisual = BuildPotato();
            potatoVisual.gameObject.SetActive(true);

            float left = PotatoSecondsLeft;
            float beat = Mathf.Lerp(14f, 3f, left / Mathf.Max(0.01f, potatoFuseSeconds)); // pulses faster as it runs out
            float pulse = 1f + 0.12f * Mathf.Abs(Mathf.Sin(Time.time * beat));
            potatoVisual.position = holder.EyePosition + Vector3.up * 0.75f;
            potatoVisual.localScale = Vector3.one * pulse;
            potatoVisual.Rotate(0f, 90f * Time.deltaTime, 0f);

            if (Time.time - lastFuseHiss > 1f)
            {
                lastFuseHiss = Time.time;
                Audio.SoundFx.PlayAt(Audio.Sound.FuseHiss, potatoVisual.position, 0.5f);
            }
        }

        // A cartoon bomb: black ball, grey cap, a short fuse with a glowing spark
        private Transform BuildPotato()
        {
            var root = new GameObject("HotPotato").transform;
            Part(root, PrimitiveType.Sphere, new Color(0.12f, 0.12f, 0.14f), Look.Metal, Vector3.zero, Vector3.zero, Vector3.one * 0.5f, shadows: true);
            Part(root, PrimitiveType.Cylinder, new Color(0.45f, 0.45f, 0.48f), Look.Metal, new Vector3(0f, 0.25f, 0f), Vector3.zero, new Vector3(0.16f, 0.05f, 0.16f));
            Part(root, PrimitiveType.Cylinder, new Color(0.75f, 0.65f, 0.45f), Look.Plain, new Vector3(0.04f, 0.36f, 0f), new Vector3(0f, 0f, -20f), new Vector3(0.035f, 0.08f, 0.035f));
            Part(root, PrimitiveType.Sphere, new Color(1f, 0.75f, 0.2f), Look.Glow, new Vector3(0.08f, 0.45f, 0f), Vector3.zero, Vector3.one * 0.08f);
            return root;
        }

        // Seconds left, big and red over the bomb, for everyone
        private GUIStyle potatoStyle;

        private void OnGUI()
        {
            if (potatoVisual == null || !potatoVisual.gameObject.activeSelf) return;
            var cam = UnityEngine.Camera.main;
            if (cam == null) return;
            Vector3 screen = cam.WorldToScreenPoint(potatoVisual.position + Vector3.up * 0.45f);
            if (screen.z <= 0f) return;
            float s = Screen.height / 1080f;
            potatoStyle ??= new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            potatoStyle.fontSize = Mathf.RoundToInt(34 * s);
            var r = new Rect(screen.x - 60f * s, Screen.height - screen.y - 24f * s, 120f * s, 48f * s);
            GUI.color = Color.black;
            GUI.Label(new Rect(r.x + 2f, r.y + 2f, r.width, r.height), Mathf.CeilToInt(PotatoSecondsLeft).ToString(), potatoStyle);
            GUI.color = new Color(1f, 0.3f, 0.15f);
            GUI.Label(r, Mathf.CeilToInt(PotatoSecondsLeft).ToString(), potatoStyle);
            GUI.color = Color.white;
        }

        private static Player.ShovelController ShovelOf(ulong clientId)
        {
            foreach (var shovel in Player.ShovelController.All)
                if (shovel != null && shovel.OwnerClientId == clientId) return shovel;
            return null;
        }
    }
}
