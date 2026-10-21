using UnityEngine;
using Unity.Netcode;
using System.Collections.Generic;

namespace Friendslop.Game
{
    // Bought abilities you press a key for: Ghost Step and the three sabotage tools.
    // The owner asks (AbilityInput); the server checks it's owned, unused this round and the round
    // is live, then tells everyone. Ice and ghost timers are kept on every peer so the owner's
    // movement and everyone's block-crumble visuals agree.
    public partial class UpgradeSystem
    {
        [Header("Abilities")]
        [Tooltip("Ice Patch: blocks out from the center (1 = 3x3)")]
        public int icePatchHalfSize = 1;
        [Tooltip("Earthquake: how long the floor visibly shakes")]
        public float earthquakeShakeSeconds = 1f;
        [Tooltip("Blind Toss: dirt ball flight time")]
        public float dirtTossFlightSeconds = 0.45f;

        public static bool IsActivated(UpgradeType type) =>
            type == UpgradeType.GhostStep || type == UpgradeType.Earthquake ||
            type == UpgradeType.BlindToss || type == UpgradeType.IcePatch;

        // Every peer, local Time.time
        private readonly Dictionary<ulong, float> ghostUntil = new();
        // Server: ghosts that still need their standing block to start crumbling once it wears off
        private readonly HashSet<ulong> ghostsToSettle = new();
        private readonly List<ulong> settled = new();

        private class IceZone
        {
            public ulong owner;
            public Vector3 center;
            public float half;
            public float endsAt;
            public readonly List<(BreakableBlock block, Renderer tile)> tiles = new();
        }
        private readonly List<IceZone> icePatches = new();
        private Material iceMaterial;
        private MaterialPropertyBlock iceProps;

        public bool IsGhosting(ulong clientId) => ghostUntil.TryGetValue(clientId, out float until) && Time.time < until;

        // Owner movement: standing on someone else's ice?
        public bool IsOnEnemyIce(ulong clientId, Vector3 feet)
        {
            for (int i = 0; i < icePatches.Count; i++)
            {
                var p = icePatches[i];
                if (p.owner == clientId || Time.time >= p.endsAt) continue;
                float top = p.center.y + 0.5f; // block top face
                if (Mathf.Abs(feet.x - p.center.x) <= p.half && Mathf.Abs(feet.z - p.center.z) <= p.half &&
                    feet.y > top - 0.3f && feet.y < top + 0.6f)
                    return true;
            }
            return false;
        }

        // ===================== Server =====================

        [ServerRpc(RequireOwnership = false)]
        public void UseAbilityServerRpc(int abilityType, ServerRpcParams rpcParams = default)
        {
            ulong sender = rpcParams.Receive.SenderClientId;
            if (!System.Enum.IsDefined(typeof(UpgradeType), abilityType)) return;
            var type = (UpgradeType)abilityType;
            if (!IsActivated(type)) return;
            if (Game == null || !Game.DiggingAllowed || !Game.IsPlayerAlive(sender)) return;

            int row = StackIndex(sender, type);
            if (row < 0 || stacks[row].stacks <= 0 || stacks[row].usedThisRound) return;
            if (!NetworkManager.ConnectedClients.TryGetValue(sender, out var client) || client.PlayerObject == null) return;
            var player = client.PlayerObject.GetComponent<Player.ShovelController>();
            if (player == null) return;

            bool used = type switch
            {
                UpgradeType.GhostStep => StartGhostStep(sender),
                UpgradeType.Earthquake => StartEarthquake(sender, player),
                UpgradeType.BlindToss => StartBlindToss(sender, player),
                UpgradeType.IcePatch => StartIcePatch(sender, player),
                _ => false,
            };
            if (!used) return; // e.g. nobody to throw at: keep the charge

            var s = stacks[row];
            s.usedThisRound = true;
            stacks[row] = s;
            Debug.Log($"[Friendslop] {Game.NameOf(sender)} used {Item(type)?.upgradeName}");
        }

        private bool StartGhostStep(ulong sender)
        {
            float seconds = ValueOf(UpgradeType.GhostStep);
            ghostUntil[sender] = Time.time + seconds;
            ghostsToSettle.Add(sender);
            GhostStepClientRpc(sender, seconds);
            return true;
        }

        private bool StartEarthquake(ulong sender, Player.ShovelController player)
        {
            var arena = ArenaManager.Instance;
            if (arena == null) return false;
            int layer = arena.LayerAt(player.transform.position);
            float progress = ValueOf(UpgradeType.Earthquake);
            arena.ApplyEarthquake(layer, progress, earthquakeShakeSeconds); // the server's decay is the one that counts
            EarthquakeClientRpc(sender, layer, progress);
            return true;
        }

        private bool StartBlindToss(ulong sender, Player.ShovelController thrower)
        {
            // Nearest cat still in the round, using the server's view of everyone's position
            Player.ShovelController target = null;
            float best = float.MaxValue;
            float outY = ArenaManager.Instance != null ? ArenaManager.Instance.SpectateBelowY : -1000f;
            foreach (var other in Player.ShovelController.All)
            {
                if (other == null || other.OwnerClientId == sender || !Game.IsPlayerAlive(other.OwnerClientId)) continue;
                if (other.transform.position.y < outY) continue;
                float d = (other.transform.position - thrower.transform.position).sqrMagnitude;
                if (d < best) { best = d; target = other; }
            }
            if (target == null) return false;
            BlindTossClientRpc(sender, target.OwnerClientId, ValueOf(UpgradeType.BlindToss));
            return true;
        }

        private bool StartIcePatch(ulong sender, Player.ShovelController player)
        {
            var arena = ArenaManager.Instance;
            if (arena == null) return false;
            IcePatchClientRpc(sender, arena.CellCenter(player.transform.position), icePatchHalfSize + 0.5f, ValueOf(UpgradeType.IcePatch));
            return true;
        }

        // A ghost standing still when it wears off would never trigger a step report, so start
        // the block under them now
        private void UpdateAbilitiesOnServer()
        {
            if (ghostsToSettle.Count == 0) return;
            settled.Clear();
            foreach (var clientId in ghostsToSettle)
                if (!IsGhosting(clientId)) settled.Add(clientId);
            foreach (var clientId in settled)
            {
                ghostsToSettle.Remove(clientId);
                ArenaManager.Instance?.StartDecayUnderPlayer(clientId);
            }
        }

        // ===================== Every peer =====================

        private static Player.ShovelController PlayerOf(ulong clientId)
        {
            foreach (var p in Player.ShovelController.All)
                if (p != null && p.OwnerClientId == clientId) return p;
            return null;
        }

        [ClientRpc]
        private void ClearAbilitiesClientRpc() => ClearAbilityState();

        private void ClearAbilityState()
        {
            ghostUntil.Clear();
            ghostsToSettle.Clear();
            foreach (var patch in icePatches)
                foreach (var t in patch.tiles)
                    if (t.tile != null) Destroy(t.tile.gameObject);
            icePatches.Clear();
        }

        [ClientRpc]
        private void GhostStepClientRpc(ulong clientId, float seconds)
        {
            if (!IsServer) ghostUntil[clientId] = Time.time + seconds;
            var p = PlayerOf(clientId);
            if (p != null) Audio.SoundFx.PlayAt(Audio.Sound.GhostStep, p.transform.position + Vector3.up * 0.6f, 0.8f);
        }

        [ClientRpc]
        private void EarthquakeClientRpc(ulong userId, int layer, float progress)
        {
            var arena = ArenaManager.Instance;
            if (arena == null) return;
            if (!IsServer) arena.ApplyEarthquake(layer, progress, earthquakeShakeSeconds);

            // Rumble for everyone; a jolt for the other cats on that floor
            Audio.SoundFx.Play2D(Audio.Sound.Earthquake, 0.8f);
            var me = Player.ShovelController.Local;
            if (me != null && me.OwnerClientId != userId && arena.LayerAt(me.transform.position) == layer)
                me.ApplyEffect(PowerUpType.ScreenShake, earthquakeShakeSeconds);
        }

        [ClientRpc]
        private void BlindTossClientRpc(ulong throwerId, ulong targetId, float blindSeconds)
        {
            var thrower = PlayerOf(throwerId);
            var target = PlayerOf(targetId);
            if (thrower == null || target == null) return;
            Audio.SoundFx.PlayAt(Audio.Sound.DirtToss, thrower.EyePosition, 0.8f);
            StartCoroutine(FlyDirtBall(thrower.EyePosition, target, blindSeconds));
        }

        // Arcs a clod of dirt at the target; it splats and blurs them on arrival (cosmetic travel time)
        private System.Collections.IEnumerator FlyDirtBall(Vector3 from, Player.ShovelController target, float blindSeconds)
        {
            var ball = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            ball.name = "DirtBall";
            DestroyImmediate(ball.GetComponent<Collider>());
            ball.transform.localScale = Vector3.one * 0.32f;
            ball.GetComponent<Renderer>().material = new Material(Shader.Find("Standard")) { color = new Color(0.36f, 0.23f, 0.12f) };

            float t = 0f;
            float flight = Mathf.Max(0.1f, dirtTossFlightSeconds);
            while (t < 1f && target != null)
            {
                t += Time.deltaTime / flight;
                Vector3 to = target.EyePosition;
                ball.transform.position = Vector3.Lerp(from, to, t) + Vector3.up * Mathf.Sin(t * Mathf.PI) * 1.2f;
                ball.transform.Rotate(400f * Time.deltaTime, 250f * Time.deltaTime, 0f);
                yield return null;
            }

            Vector3 splat = ball.transform.position;
            Destroy(ball);
            if (target == null) yield break;

            target.ApplyEffect(PowerUpType.BlurBomb, blindSeconds);
            Audio.SoundFx.PlayAt(Audio.Sound.DirtSplat, splat, 0.9f);
            if (target.IsOwner) Audio.SoundFx.Play2D(Audio.Sound.HitWarning, 0.7f);

            // A few clods fly off (no colliders)
            for (int i = 0; i < 6; i++)
            {
                var chunk = GameObject.CreatePrimitive(PrimitiveType.Cube);
                DestroyImmediate(chunk.GetComponent<Collider>());
                chunk.transform.position = splat;
                chunk.transform.localScale = Vector3.one * Random.Range(0.06f, 0.12f);
                chunk.GetComponent<Renderer>().material = new Material(Shader.Find("Standard")) { color = new Color(0.3f, 0.19f, 0.09f) };
                var body = chunk.AddComponent<Rigidbody>();
                body.linearVelocity = Random.insideUnitSphere * 3f + Vector3.up * 2f;
                Destroy(chunk, 0.7f);
            }
        }

        [ClientRpc]
        private void IcePatchClientRpc(ulong ownerId, Vector3 center, float half, float seconds)
        {
            var patch = new IceZone { owner = ownerId, center = center, half = half, endsAt = Time.time + seconds };
            int cells = Mathf.RoundToInt(half - 0.5f);
            for (int x = -cells; x <= cells; x++)
            for (int z = -cells; z <= cells; z++)
            {
                Vector3 cell = center + new Vector3(x, 0f, z);
                var block = BlockAt(cell);
                if (block == null || block.IsBroken) continue;
                patch.tiles.Add((block, CreateIceTile(cell)));
            }
            icePatches.Add(patch);
            Audio.SoundFx.PlayAt(Audio.Sound.IcePatch, center + Vector3.up, 0.9f);
        }

        private static BreakableBlock BlockAt(Vector3 cellCenter)
        {
            foreach (var col in Physics.OverlapSphere(cellCenter, 0.2f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                var block = col.GetComponent<BreakableBlock>();
                if (block != null) return block;
            }
            return null;
        }

        // A thin sheet of glassy ice on top of a block
        private Renderer CreateIceTile(Vector3 cellCenter)
        {
            if (iceMaterial == null)
            {
                var template = Resources.Load<Material>("Materials/PickupGlass");
                iceMaterial = template != null ? new Material(template) : new Material(Shader.Find("Standard"));
                iceMaterial.color = new Color(0.75f, 0.95f, 1f, 0.55f);
                iceMaterial.SetColor("_EmissionColor", new Color(0.4f, 0.8f, 1f) * 0.6f);
                iceMaterial.SetFloat("_Glossiness", 1f);
            }
            var tile = GameObject.CreatePrimitive(PrimitiveType.Cube);
            tile.name = "IceTile";
            DestroyImmediate(tile.GetComponent<Collider>());
            tile.transform.position = cellCenter + Vector3.up * 0.52f;
            tile.transform.localScale = new Vector3(0.98f, 0.05f, 0.98f);
            var r = tile.GetComponent<Renderer>();
            r.sharedMaterial = iceMaterial;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return r;
        }

        // Tiles vanish with their block and fade out over the last second
        private void AnimateAbilityVisuals()
        {
            if (icePatches.Count == 0) return;
            if (iceProps == null) iceProps = new MaterialPropertyBlock();
            for (int i = icePatches.Count - 1; i >= 0; i--)
            {
                var patch = icePatches[i];
                float left = patch.endsAt - Time.time;
                if (left <= 0f)
                {
                    foreach (var t in patch.tiles) if (t.tile != null) Destroy(t.tile.gameObject);
                    icePatches.RemoveAt(i);
                    continue;
                }
                float alpha = 0.55f * Mathf.Clamp01(left) * (0.9f + 0.1f * Mathf.Sin(Time.time * 6f));
                iceProps.SetColor("_Color", new Color(0.75f, 0.95f, 1f, alpha));
                foreach (var t in patch.tiles)
                {
                    if (t.tile == null) continue;
                    bool show = t.block != null && !t.block.IsBroken;
                    t.tile.enabled = show;
                    if (show) t.tile.SetPropertyBlock(iceProps);
                }
            }
        }
    }
}
