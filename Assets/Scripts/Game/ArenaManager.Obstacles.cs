using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Friendslop.Common;
using Unity.Netcode;
using Friendslop.Player;

namespace Friendslop.Game
{
    // Obstacle maps: Spin Cycle (sweeper bars rotating over every layer), Meteor Shower (warned
    // meteors that smash 3x3 craters) and Pinball (bumpers that launch you). SERVER-AUTHORITATIVE
    // like Hellfire: the host decides every hit and breaks every block; clients draw. Sweepers and
    // bumpers are pure math on the shared server clock / map seed, so every peer draws them in the
    // same place with no per-frame syncing. Meteors are events (incoming, impact). Knockback goes
    // through ShovelController.ServerKnockback, whose owner applies it.
    public partial class ArenaManager
    {
        [Header("Spin Cycle")]
        [Tooltip("Sweeper turn speed in degrees per second (top / bottom layer)")]
        public float sweepTopDegrees = 45f;
        public float sweepBottomDegrees = 95f;
        [Tooltip("Height of the bar's middle above the floor; jump to clear it")]
        public float sweepHeight = 0.45f;
        public float sweepThickness = 0.4f;
        public float sweepKnockback = 10f;
        public float sweepLift = 2f;

        [Header("Meteor Shower")]
        [Tooltip("Seconds between meteors at the start of a round / after meteorRampSeconds")]
        public float meteorFirstSeconds = 3.5f;
        public float meteorLastSeconds = 1.2f;
        public float meteorRampSeconds = 90f;
        public float meteorWarnSeconds = 2f;
        [Tooltip("Share of meteors aimed near a random player instead of a random spot")]
        [Range(0f, 1f)] public float meteorAimedChance = 0.4f;
        public float meteorLaunch = 8f;

        [Header("Pinball")]
        public float bumperRadius = 0.6f;
        public float bumperHeight = 1.2f;
        public float bumperLaunch = 15f;
        public float bumperLift = 5f;

        private bool IsSpinCycle => CurrentMap == MapType.SpinCycle;
        private bool IsMeteorShower => CurrentMap == MapType.MeteorShower;
        private bool IsPinball => CurrentMap == MapType.Pinball;

        // ===================== Server =====================

        private readonly Dictionary<ulong, float> obstacleCooldown = new();
        private float meteorRoundStart, nextMeteorAt;

        private struct PendingMeteor { public Vector3 center; public float at; }
        private readonly List<PendingMeteor> meteors = new();

        // Server, on every round reset
        private void ResetObstacles()
        {
            obstacleCooldown.Clear();
            meteors.Clear();
            meteorRoundStart = Time.time;
            nextMeteorAt = Time.time + 5f; // the countdown runs first
        }

        // Server, every frame while a round on an obstacle map is live
        private void UpdateObstaclesServer()
        {
            if (IsSpinCycle) UpdateSweepersServer();
            else if (IsMeteorShower) UpdateMeteorsServer();
            else if (IsPinball) UpdateBumpersServer();
        }

        private bool OnObstacleCooldown(ulong id, float seconds)
        {
            if (obstacleCooldown.TryGetValue(id, out float until) && Time.time < until) return true;
            obstacleCooldown[id] = Time.time + seconds;
            return false;
        }

        // ----- Spin Cycle -----

        // One full-length bar per layer; layers 3+ get a second one crossing it
        private static int SweepersOn(int layer) => layer >= 2 ? 2 : 1;
        private float SweepHalfLength => ArenaWidth / 2f - 0.6f;

        // Every peer: the bar's angle (degrees around Y) from the shared clock.
        // Layers alternate direction; lower layers spin faster.
        public float SweeperAngle(int layer, int index, float clock)
        {
            float dir = layer % 2 == 0 ? 1f : -1f;
            float speed = Mathf.Lerp(sweepTopDegrees, sweepBottomDegrees, LayerT(layer));
            return dir * speed * clock + layer * 37f + index * 90f;
        }

        private void UpdateSweepersServer()
        {
            float clock = ServerNow;
            for (int layer = 0; layer < floorCount; layer++)
            {
                float barY = FloorTop(layer) + sweepHeight;
                float dir = layer % 2 == 0 ? 1f : -1f;
                foreach (var (id, shovel) in LivePlayersOn(layer))
                {
                    Vector3 p = shovel.transform.position;
                    if (p.y > barY + sweepThickness / 2f) continue; // jumped over it
                    var flat = new Vector3(p.x, 0f, p.z);
                    for (int index = 0; index < SweepersOn(layer); index++)
                    {
                        float angle = SweeperAngle(layer, index, clock);
                        Vector3 along = Quaternion.Euler(0f, angle, 0f) * Vector3.right;
                        float s = Vector3.Dot(flat, along);
                        if (Mathf.Abs(s) > SweepHalfLength) continue;
                        if ((flat - along * s).magnitude > sweepThickness / 2f + 0.45f) continue;
                        if (OnObstacleCooldown(id, 0.8f)) break;

                        // Shoved the way the bar is moving at that point (outward at the hub)
                        Vector3 ahead = Quaternion.Euler(0f, angle + dir * 2f, 0f) * Vector3.right * s - along * s;
                        Vector3 push = Mathf.Abs(s) > 0.5f ? ahead.normalized : (flat.sqrMagnitude > 0.01f ? flat.normalized : Vector3.forward);
                        shovel.ServerKnockback(push * sweepKnockback + Vector3.up * sweepLift, Audio.Sound.BatHit);
                        break;
                    }
                }
            }
        }

        // ----- Meteor Shower -----

        private void UpdateMeteorsServer()
        {
            float now = Time.time;
            if (now >= nextMeteorAt)
            {
                float ramp = Mathf.Clamp01((now - meteorRoundStart) / Mathf.Max(1f, meteorRampSeconds));
                nextMeteorAt = now + Mathf.Lerp(meteorFirstSeconds, meteorLastSeconds, ramp);
                LaunchMeteor(now);
            }

            for (int i = meteors.Count - 1; i >= 0; i--)
            {
                if (now < meteors[i].at) continue;
                var center = meteors[i].center;
                meteors.RemoveAt(i);
                MeteorImpact(center);
            }
        }

        // Picks a spot (often near a player), finds the highest block still standing there and
        // warns everyone. Nothing standing in that column: try somewhere else.
        private void LaunchMeteor(float now)
        {
            var live = new List<Player.ShovelController>();
            foreach (var kvp in NetworkManager.ConnectedClients)
            {
                var obj = kvp.Value.PlayerObject;
                if (obj == null || (gameManager != null && !gameManager.IsPlayerAlive(kvp.Key))) continue;
                var shovel = obj.GetComponent<Player.ShovelController>();
                if (shovel != null) live.Add(shovel);
            }

            float half = ArenaWidth / 2f - 1f;
            for (int attempt = 0; attempt < 12; attempt++)
            {
                Vector3 spot;
                if (live.Count > 0 && Random.value < meteorAimedChance)
                {
                    var target = live[Random.Range(0, live.Count)].transform.position;
                    spot = new Vector3(target.x + Random.Range(-1.5f, 1.5f), 0f, target.z + Random.Range(-1.5f, 1.5f));
                }
                else
                {
                    spot = new Vector3(Random.Range(-half, half), 0f, Random.Range(-half, half));
                }

                for (int layer = 0; layer < floorCount; layer++)
                {
                    Vector3 center = CellCenter(new Vector3(spot.x, -layer * floorGap, spot.z));
                    if (!StandingBlockAt(center)) continue;
                    if (meteors.Exists(m => (m.center - center).sqrMagnitude < 1f)) break;
                    meteors.Add(new PendingMeteor { center = center, at = now + meteorWarnSeconds });
                    MeteorIncomingClientRpc(center, meteorWarnSeconds);
                    return;
                }
            }
        }

        private static bool StandingBlockAt(Vector3 center)
        {
            foreach (var col in Physics.OverlapSphere(center, 0.3f))
            {
                var block = col.GetComponent<BreakableBlock>();
                if (block != null && !block.IsBroken) return true;
            }
            return false;
        }

        // The 3x3 around the impact breaks; anyone close is thrown up and away
        private void MeteorImpact(Vector3 center)
        {
            foreach (var col in Physics.OverlapBox(center, new Vector3(blockSize * 1.4f, blockHeight * 0.4f, blockSize * 1.4f)))
            {
                var block = col.GetComponent<BreakableBlock>();
                if (block != null && !block.IsBroken) block.BreakBlock();
            }

            foreach (var (_, shovel) in LivePlayersOn(LayerAt(center)))
            {
                Vector3 delta = shovel.transform.position - center;
                var flat = new Vector3(delta.x, 0f, delta.z);
                if (flat.magnitude > 2.5f) continue;
                Vector3 away = flat.sqrMagnitude > 0.01f ? flat.normalized : Vector3.forward;
                shovel.ServerKnockback(away * meteorLaunch * 0.7f + Vector3.up * meteorLaunch, Audio.Sound.LavaErupt);
            }
            MeteorImpactClientRpc(center);
        }

        // ----- Pinball -----

        private void UpdateBumpersServer()
        {
            for (int layer = 0; layer < floorCount; layer++)
            {
                var bumpers = BumpersOn(layer);
                float top = FloorTop(layer);
                foreach (var (id, shovel) in LivePlayersOn(layer))
                {
                    Vector3 p = shovel.transform.position;
                    if (p.y > top + bumperHeight + 0.2f) continue;
                    for (int index = 0; index < bumpers.Count; index++)
                    {
                        var flat = new Vector2(p.x, p.z) - bumpers[index];
                        if (flat.magnitude > bumperRadius + 0.45f) continue;
                        if (OnObstacleCooldown(id, 0.35f)) break;
                        var away = flat.sqrMagnitude > 0.001f ? flat.normalized : Vector2.right;
                        shovel.ServerKnockback(new Vector3(away.x, 0f, away.y) * bumperLaunch + Vector3.up * bumperLift, Audio.Sound.BatHit);
                        BumperHitClientRpc(layer, index);
                        break;
                    }
                }
            }
        }

        private int bumperLayout = int.MinValue;
        private readonly List<List<Vector2>> bumperSpots = new();

        // Recomputed from the synced seed whenever the layout changes; identical on every peer
        private List<Vector2> BumpersOn(int layer)
        {
            if (bumperLayout != layout.Value)
            {
                bumperLayout = layout.Value;
                bumperSpots.Clear();
                for (int floor = 0; floor < floorCount; floor++)
                    bumperSpots.Add(IsPinball ? ArenaLayouts.Bumpers(floor, MapSeed, ArenaWidth) : new List<Vector2>());
            }
            return layer < bumperSpots.Count ? bumperSpots[layer] : new List<Vector2>();
        }

        // ===================== Client: scenery and effects =====================

        private class SweeperVisual
        {
            public int layer, index;
            public Transform bar;
        }
        private readonly List<SweeperVisual> sweeperVisuals = new();
        private readonly Dictionary<(int layer, int index), Transform> bumperVisuals = new();
        private readonly Dictionary<Transform, float> bumperHitAt = new();

        private void BuildObstacles()
        {
            sweeperVisuals.Clear();
            bumperVisuals.Clear();
            bumperHitAt.Clear();
            if (wallRoot == null) return;
            if (IsSpinCycle) BuildSweepers();
            else if (IsPinball) BuildBumpers();
        }

        // A striped red and white bar with a hub in the middle, one per layer (two crossing lower down)
        private void BuildSweepers()
        {
            var root = new GameObject("Sweepers").transform;
            root.SetParent(wallRoot, false);
            float half = SweepHalfLength;
            var red = new Color(0.9f, 0.15f, 0.12f);
            var white = new Color(0.95f, 0.95f, 0.92f);
            for (int layer = 0; layer < floorCount; layer++)
            {
                float y = FloorTop(layer) + sweepHeight;
                ProceduralPrimitives.Part(root, PrimitiveType.Cylinder, new Color(0.25f, 0.24f, 0.26f), ProceduralPrimitives.Look.Metal,
                    new Vector3(0f, y, 0f), Vector3.zero, new Vector3(0.9f, 0.45f, 0.9f), shadows: true).name = "SweeperHub";
                for (int index = 0; index < SweepersOn(layer); index++)
                {
                    var bar = new GameObject("Sweeper").transform;
                    bar.SetParent(root, false);
                    bar.position = new Vector3(0f, y, 0f);
                    int stripes = Mathf.CeilToInt(half * 2f);
                    float stripe = half * 2f / stripes;
                    for (int i = 0; i < stripes; i++)
                    {
                        float x = -half + stripe * (i + 0.5f);
                        ProceduralPrimitives.Part(bar, PrimitiveType.Cube, i % 2 == 0 ? red : white, ProceduralPrimitives.Look.Plain,
                            new Vector3(x, 0f, 0f), Vector3.zero, new Vector3(stripe, sweepThickness, sweepThickness), shadows: true);
                    }
                    // Glowing caps so you can see the ends coming
                    foreach (float end in new[] { -half, half })
                        ProceduralPrimitives.Part(bar, PrimitiveType.Cube, new Color(1f, 0.85f, 0.2f), ProceduralPrimitives.Look.Glow,
                            new Vector3(end, 0f, 0f), Vector3.zero, Vector3.one * (sweepThickness + 0.1f));
                    sweeperVisuals.Add(new SweeperVisual { layer = layer, index = index, bar = bar });
                }
            }
        }

        // Fat glowing mushroom posts, each layer a different color
        private void BuildBumpers()
        {
            var root = new GameObject("Bumpers").transform;
            root.SetParent(wallRoot, false);
            var colors = new[] { new Color(1f, 0.3f, 0.7f), new Color(0.3f, 0.9f, 1f), new Color(1f, 0.85f, 0.2f), new Color(0.5f, 1f, 0.35f), new Color(0.75f, 0.45f, 1f) };
            for (int layer = 0; layer < floorCount; layer++)
            {
                var spots = BumpersOn(layer);
                var color = colors[layer % colors.Length];
                for (int index = 0; index < spots.Count; index++)
                {
                    var bumper = new GameObject("Bumper").transform;
                    bumper.SetParent(root, false);
                    bumper.position = new Vector3(spots[index].x, FloorTop(layer) + bumperHeight / 2f, spots[index].y);
                    float d = bumperRadius * 2f;
                    // A cylinder primitive is 2 units tall
                    ProceduralPrimitives.Part(bumper, PrimitiveType.Cylinder, new Color(0.18f, 0.17f, 0.2f), ProceduralPrimitives.Look.Metal,
                        Vector3.zero, Vector3.zero, new Vector3(d * 0.8f, bumperHeight / 2f, d * 0.8f), shadows: true);
                    ProceduralPrimitives.Part(bumper, PrimitiveType.Cylinder, color, ProceduralPrimitives.Look.Glow,
                        new Vector3(0f, bumperHeight * 0.15f, 0f), Vector3.zero, new Vector3(d, 0.08f, d));
                    ProceduralPrimitives.Part(bumper, PrimitiveType.Sphere, Color.Lerp(color, Color.white, 0.6f), ProceduralPrimitives.Look.Glow,
                        new Vector3(0f, bumperHeight / 2f, 0f), Vector3.zero, new Vector3(d, d * 0.45f, d));
                    bumperVisuals[(layer, index)] = bumper;
                }
            }
        }

        // Every peer, every frame on an obstacle map
        private void AnimateObstacles()
        {
            if (IsSpinCycle)
            {
                float clock = ServerNow;
                foreach (var v in sweeperVisuals)
                    if (v.bar != null) v.bar.rotation = Quaternion.Euler(0f, SweeperAngle(v.layer, v.index, clock), 0f);
            }
            else if (IsPinball)
            {
                foreach (var bumper in bumperVisuals.Values)
                {
                    if (bumper == null) continue;
                    float since = bumperHitAt.TryGetValue(bumper, out float at) ? Time.time - at : 10f;
                    float punch = since < 0.3f ? 1f + 0.35f * Mathf.Sin(since / 0.3f * Mathf.PI) : 1f;
                    bumper.localScale = new Vector3(punch, 1f, punch);
                }
            }
        }

        [ClientRpc]
        private void BumperHitClientRpc(int layer, int index)
        {
            if (!bumperVisuals.TryGetValue((layer, index), out var bumper) || bumper == null) return;
            bumperHitAt[bumper] = Time.time;
            ProceduralPrimitives.Burst(bumper.position + Vector3.up * 0.3f, Color.white, new Color(1f, 0.5f, 0.9f), 20, 5f, 0.15f, 0.5f);
        }

        [ClientRpc]
        private void MeteorIncomingClientRpc(Vector3 center, float seconds)
        {
            Audio.SoundFx.PlayAt(Audio.Sound.LavaWarn, center, 0.8f);
            foreach (var col in Physics.OverlapSphere(center, 0.3f))
            {
                var block = col.GetComponent<BreakableBlock>();
                if (block != null) block.Warn(seconds);
            }
            StartCoroutine(MeteorFall(center, seconds));
        }

        // A red target ring on the floor and a flaming rock dropping from the roof, landing on time
        private IEnumerator MeteorFall(Vector3 center, float seconds)
        {
            float floorY = center.y + blockHeight / 2f;
            var ring = ProceduralPrimitives.Part(null, PrimitiveType.Cylinder, new Color(1f, 0.2f, 0.1f), ProceduralPrimitives.Look.Glow,
                new Vector3(center.x, floorY + 0.03f, center.z), Vector3.zero, new Vector3(3f, 0.01f, 3f));
            ring.name = "MeteorTarget";

            var rock = new GameObject("Meteor").transform;
            ProceduralPrimitives.Part(rock, PrimitiveType.Sphere, new Color(0.3f, 0.2f, 0.15f), ProceduralPrimitives.Look.Plain, Vector3.zero, Vector3.zero, Vector3.one * 1.1f, shadows: true);
            ProceduralPrimitives.Part(rock, PrimitiveType.Sphere, new Color(1f, 0.5f, 0.1f), ProceduralPrimitives.Look.Glow, Vector3.up * 0.25f, Vector3.zero, Vector3.one * 0.9f);
            var light = rock.gameObject.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = new Color(1f, 0.5f, 0.15f);
            light.range = 7f;
            light.intensity = 3f;
            light.shadows = LightShadows.None;

            Vector3 from = new Vector3(center.x + 3f, TopSurfaceY + roofHeightAboveTop - 0.5f, center.z + 2f);
            Vector3 to = new Vector3(center.x, floorY + 0.4f, center.z);
            for (float t = 0f; t < seconds; t += Time.deltaTime)
            {
                float k = t / seconds;
                float pulse = 2.6f + Mathf.Sin(t * Mathf.Lerp(6f, 25f, k)) * 0.4f;
                if (ring != null) ring.transform.localScale = new Vector3(pulse, 0.01f, pulse);
                rock.position = Vector3.Lerp(from, to, k * k); // speeds up as it falls
                rock.Rotate(300f * Time.deltaTime, 200f * Time.deltaTime, 0f);
                yield return null;
            }
            if (ring != null) Destroy(ring);
            Destroy(rock.gameObject);
        }

        [ClientRpc]
        private void MeteorImpactClientRpc(Vector3 center)
        {
            Audio.SoundFx.PlayAt(Audio.Sound.LavaErupt, center, 1f);
            ProceduralPrimitives.Burst(center + Vector3.up * 0.5f, new Color(1f, 0.8f, 0.3f), new Color(1f, 0.35f, 0.05f), 90, 12f, 0.45f, 1.6f);
            ProceduralPrimitives.Burst(center + Vector3.up * 0.5f, new Color(0.3f, 0.25f, 0.2f), new Color(0.1f, 0.08f, 0.08f), 40, 5f, 0.7f, -0.2f); // dust
            StartCoroutine(EruptionFlash(center));
            // A jolt for anyone near the impact
            var me = Player.ShovelController.Local;
            if (me != null && (me.transform.position - center).magnitude < 7f)
                me.ApplyEffect(PowerUpType.ScreenShake, 0.4f);
        }
    }
}
