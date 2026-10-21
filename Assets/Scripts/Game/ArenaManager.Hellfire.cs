using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Friendslop.Common;
using Unity.Netcode;
using Friendslop.Player;

namespace Friendslop.Game
{
    // Hellfire Arena's hazards: fire jets along the walls, lava cracks that erupt, and swinging
    // spike balls, all more frequent on lower layers. SERVER-AUTHORITATIVE: the host times every
    // hazard, decides who is hit and breaks erupting blocks. Clients receive events (jets firing,
    // a block about to erupt, an eruption) and draw them. Knockback and burning go to the hit
    // player's ShovelController, whose owner applies them (movement is owner-authoritative).
    // Spike balls follow a formula of the shared server clock, so every peer draws them in the
    // same place with no per-frame syncing.
    public partial class ArenaManager
    {
        public const float BurnSpeedMultiplier = 0.7f; // on fire: 30% slower

        [Header("Hellfire: fire jets")]
        public float fireTopSeconds = 5f;
        public float fireBottomSeconds = 3f;
        public float fireWarnSeconds = 1f;
        public float fireBurnSeconds = 0.7f;
        [Tooltip("How many rows in from a firing wall the flames reach")]
        public int fireRows = 3;
        public float fireKnockback = 9f;
        public float fireLift = 4f;
        [Tooltip("This many fire hits within burnWindowSeconds sets you on fire")]
        public int burnHits = 3;
        public float burnWindowSeconds = 10f;
        public float burnSeconds = 4f;

        [Header("Hellfire: lava cracks")]
        public float lavaTopSeconds = 15f;
        public float lavaBottomSeconds = 8f;
        public float lavaWarnSeconds = 2f;
        public float eruptionLaunch = 7f;

        [Header("Hellfire: spike balls")]
        [Tooltip("Seconds for a spike ball's carriage to cross the arena (top / bottom layer)")]
        public float railTopSeconds = 12f;
        public float railBottomSeconds = 7f;
        public float swingSeconds = 2.6f;
        public float swingDegrees = 55f;
        public float spikeBallRadius = 0.45f;
        public float spikeKnockback = 11f;

        private bool IsHellfire => CurrentMap == MapType.Hellfire;
        private float LayerT(int layer) => floorCount <= 1 ? 0f : Mathf.Clamp01(layer / (float)(floorCount - 1));
        private static int SpikeBallsOn(int layer) => layer >= 2 ? 2 : 1;
        private float FloorTop(int layer) => -layer * floorGap + blockHeight / 2f;

        // ===================== Server =====================

        private float[] nextFireAt, nextLavaAt;
        private int[] firePattern; // 0 = north + south walls, 1 = east + west; alternates per layer

        private class FireBurst
        {
            public int layer, pattern;
            public float hitStart, hitEnd;
            public readonly HashSet<ulong> hit = new();
        }
        private readonly List<FireBurst> bursts = new();

        private struct PendingEruption { public BreakableBlock block; public float at; }
        private readonly List<PendingEruption> eruptions = new();

        private readonly Dictionary<ulong, List<float>> fireHits = new();
        private readonly Dictionary<ulong, float> spikeCooldown = new();
        private readonly List<(ulong id, Player.ShovelController shovel)> hazardTargets = new();

        // Server, on every round reset: hazards start fresh, a few seconds into the round
        private void ResetHazards()
        {
            bursts.Clear();
            eruptions.Clear();
            fireHits.Clear();
            spikeCooldown.Clear();
            nextFireAt = new float[floorCount];
            nextLavaAt = new float[floorCount];
            firePattern = new int[floorCount];
            for (int layer = 0; layer < floorCount; layer++)
            {
                nextFireAt[layer] = Time.time + 5f + layer * 0.5f; // the countdown runs first
                nextLavaAt[layer] = Time.time + 8f + layer * 1.3f;
                firePattern[layer] = layer % 2;
            }
        }

        // Server, every frame while a Hellfire round is live
        private void UpdateHellfireServer()
        {
            if (nextFireAt == null || nextFireAt.Length != floorCount) ResetHazards();
            float now = Time.time;

            for (int layer = 0; layer < floorCount; layer++)
            {
                float t = LayerT(layer);
                if (now >= nextFireAt[layer])
                {
                    nextFireAt[layer] = now + Mathf.Lerp(fireTopSeconds, fireBottomSeconds, t);
                    int pattern = firePattern[layer];
                    firePattern[layer] = 1 - pattern;
                    bursts.Add(new FireBurst { layer = layer, pattern = pattern, hitStart = now + fireWarnSeconds, hitEnd = now + fireWarnSeconds + fireBurnSeconds });
                    FireJetsClientRpc(layer, pattern, fireWarnSeconds, fireBurnSeconds);
                }
                if (now >= nextLavaAt[layer])
                {
                    nextLavaAt[layer] = now + Mathf.Lerp(lavaTopSeconds, lavaBottomSeconds, t);
                    StartLavaCrack(layer, now);
                }
            }

            // Fire: anyone in the outer rows of a firing wall is shoved toward the middle (once per burst)
            for (int i = bursts.Count - 1; i >= 0; i--)
            {
                var burst = bursts[i];
                if (now > burst.hitEnd) { bursts.RemoveAt(i); continue; }
                if (now < burst.hitStart) continue;
                foreach (var (id, shovel) in LivePlayersOn(burst.layer))
                {
                    if (burst.hit.Contains(id) || !InFireZone(shovel.transform.position, burst.pattern, out Vector3 inward)) continue;
                    burst.hit.Add(id);
                    shovel.ServerKnockback(inward * fireKnockback + Vector3.up * fireLift, Audio.Sound.Ignite);
                    RegisterFireHit(id, shovel, now);
                }
            }

            // Lava cracks whose warning is up: erupt
            for (int i = eruptions.Count - 1; i >= 0; i--)
            {
                if (now < eruptions[i].at) continue;
                var block = eruptions[i].block;
                eruptions.RemoveAt(i);
                if (block != null && !block.IsBroken) Erupt(block);
            }

            // Spike balls: touch one and you're batted away from it
            float clock = ServerNow;
            for (int layer = 0; layer < floorCount; layer++)
            for (int index = 0; index < SpikeBallsOn(layer); index++)
            {
                Vector3 ball = SpikeBallPosition(layer, index, clock, out _);
                foreach (var (id, shovel) in LivePlayersOn(layer))
                {
                    Vector3 delta = shovel.transform.position + Vector3.up * 0.6f - ball;
                    if (delta.magnitude > spikeBallRadius + 0.55f) continue;
                    if (spikeCooldown.TryGetValue(id, out float until) && now < until) continue;
                    spikeCooldown[id] = now + 1f;
                    Vector3 flat = new Vector3(delta.x, 0f, delta.z);
                    if (flat.sqrMagnitude < 0.01f) flat = Vector3.forward;
                    shovel.ServerKnockback(flat.normalized * spikeKnockback + Vector3.up * 5f, Audio.Sound.BatHit);
                }
            }
        }

        // Alive players standing on (or just above) this layer
        private List<(ulong id, Player.ShovelController shovel)> LivePlayersOn(int layer)
        {
            hazardTargets.Clear();
            foreach (var kvp in NetworkManager.ConnectedClients)
            {
                var obj = kvp.Value.PlayerObject;
                if (obj == null || (gameManager != null && !gameManager.IsPlayerAlive(kvp.Key))) continue;
                var shovel = obj.GetComponent<Player.ShovelController>();
                if (shovel == null) continue;
                float feet = shovel.transform.position.y;
                if (feet < FloorTop(layer) - 0.5f || feet > FloorTop(layer) + floorGap - 1.5f) continue;
                hazardTargets.Add((kvp.Key, shovel));
            }
            return hazardTargets;
        }

        private bool InFireZone(Vector3 p, int pattern, out Vector3 inward)
        {
            float half = ArenaWidth / 2f, edge = half - fireRows;
            inward = Vector3.zero;
            if (pattern == 0)
            {
                if (p.z > edge) inward = Vector3.back;
                else if (p.z < -edge) inward = Vector3.forward;
            }
            else
            {
                if (p.x > edge) inward = Vector3.left;
                else if (p.x < -edge) inward = Vector3.right;
            }
            return inward != Vector3.zero;
        }

        private void RegisterFireHit(ulong id, Player.ShovelController shovel, float now)
        {
            if (!fireHits.TryGetValue(id, out var times)) fireHits[id] = times = new List<float>();
            times.RemoveAll(t => now - t > burnWindowSeconds);
            times.Add(now);
            if (times.Count < burnHits) return;
            times.Clear();
            shovel.ServerIgnite(burnSeconds);
            Debug.Log($"[Friendslop] {gameManager?.NameOf(id)} caught fire");
        }

        private void StartLavaCrack(int layer, float now)
        {
            if (layer >= floorBlocks.Count || floorBlocks[layer].Count == 0) return;
            var candidates = floorBlocks[layer];
            for (int attempt = 0; attempt < 25; attempt++)
            {
                var block = candidates[Random.Range(0, candidates.Count)];
                if (block == null || block.IsBroken || eruptions.Exists(e => e.block == block)) continue;
                eruptions.Add(new PendingEruption { block = block, at = now + lavaWarnSeconds });
                LavaWarnClientRpc(block.NetworkObjectId, lavaWarnSeconds);
                return;
            }
        }

        // The block and its four neighbors are destroyed; anyone standing right there is thrown up
        private void Erupt(BreakableBlock block)
        {
            Vector3 center = block.RestPosition;
            block.BreakBlock();
            foreach (var offset in new[] { Vector3.right, Vector3.left, Vector3.forward, Vector3.back })
                foreach (var col in Physics.OverlapSphere(center + offset * blockSize, 0.3f))
                {
                    var neighbor = col.GetComponent<BreakableBlock>();
                    if (neighbor != null) neighbor.BreakBlock();
                }

            foreach (var (_, shovel) in LivePlayersOn(LayerAt(center)))
            {
                Vector3 delta = shovel.transform.position - center;
                if (new Vector2(delta.x, delta.z).magnitude > 1.6f) continue;
                shovel.ServerKnockback(Vector3.up * eruptionLaunch + new Vector3(delta.x, 0f, delta.z) * 1.5f, Audio.Sound.LavaErupt);
            }
            LavaEruptClientRpc(center);
        }

        // ===================== Spike ball path (every peer) =====================

        // A carriage runs back and forth along a rail across the arena near the ceiling and the
        // ball swings under it, side to side. Pure math on the shared clock: the host checks hits
        // against exactly the spot everyone sees.
        public Vector3 SpikeBallPosition(int layer, int index, float clock, out Vector3 pivot)
        {
            bool alongX = (layer + index) % 2 == 0;
            Vector3 railDir = alongX ? Vector3.right : Vector3.forward;
            Vector3 swingDir = alongX ? Vector3.forward : Vector3.right;
            float half = ArenaWidth / 2f - 1.5f;
            float phase = index * 0.5f + layer * 0.17f;
            float railSeconds = Mathf.Lerp(railTopSeconds, railBottomSeconds, LayerT(layer));
            float along = Mathf.Sin((clock / railSeconds + phase) * Mathf.PI);              // -1..1, eases at the ends
            float offset = index == 0 ? 2.5f : -2.5f;                                         // two rails don't share a line
            float pivotY = FloorTop(layer) + floorGap - 1.1f;
            pivot = railDir * (along * half) + swingDir * offset + Vector3.up * pivotY;

            float swingTime = swingSeconds * Mathf.Lerp(1f, 0.8f, LayerT(layer));
            float angle = swingDegrees * Mathf.Deg2Rad * Mathf.Sin((clock / swingTime + phase * 3f) * Mathf.PI * 2f);
            float rope = pivotY - (FloorTop(layer) + 1f); // lowest point: 1m above the floor
            return pivot + swingDir * (Mathf.Sin(angle) * rope) - Vector3.up * (Mathf.Cos(angle) * rope);
        }

        // ===================== Client: scenery and effects =====================

        private readonly Dictionary<(int layer, int side), List<Transform>> nozzles = new();

        private class SpikeVisual
        {
            public int layer, index;
            public Transform carriage, chain, ball;
        }
        private readonly List<SpikeVisual> spikeVisuals = new();

        // Fire jet nozzles on every wall of every layer, and the spike balls on their rails
        private void BuildHellfire()
        {
            nozzles.Clear();
            spikeVisuals.Clear();
            if (!IsHellfire || wallRoot == null) return;
            var root = new GameObject("Hellfire").transform;
            root.SetParent(wallRoot, false);
            float half = ArenaWidth / 2f;
            var sideInward = new[] { Vector3.back, Vector3.left, Vector3.forward, Vector3.right }; // N, E, S, W walls

            for (int layer = 0; layer < floorCount; layer++)
            {
                for (int side = 0; side < 4; side++)
                {
                    var list = new List<Transform>();
                    Vector3 inward = sideInward[side];
                    Vector3 along = new Vector3(-inward.z, 0f, inward.x);
                    for (float a = -half + 1.25f; a < half; a += 2.5f)
                    {
                        var nozzle = new GameObject("FireNozzle").transform;
                        nozzle.SetParent(root, false);
                        nozzle.position = -inward * (half - 0.2f) + along * a + Vector3.up * (FloorTop(layer) + 0.9f);
                        nozzle.rotation = Quaternion.LookRotation(inward);
                        ProceduralPrimitives.Part(nozzle, PrimitiveType.Cube, new Color(0.16f, 0.13f, 0.12f), ProceduralPrimitives.Look.Metal, Vector3.zero, Vector3.zero, new Vector3(0.55f, 0.35f, 0.4f));
                        ProceduralPrimitives.Part(nozzle, PrimitiveType.Cube, new Color(1f, 0.45f, 0.1f), ProceduralPrimitives.Look.Glow, new Vector3(0f, 0f, 0.21f), Vector3.zero, new Vector3(0.38f, 0.1f, 0.02f));
                        list.Add(nozzle);
                    }
                    nozzles[(layer, side)] = list;
                }

                for (int index = 0; index < SpikeBallsOn(layer); index++)
                {
                    SpikeBallPosition(layer, index, 0f, out Vector3 pivot);
                    bool alongX = (layer + index) % 2 == 0;
                    var rail = ProceduralPrimitives.Part(root, PrimitiveType.Cube, new Color(0.22f, 0.2f, 0.2f), ProceduralPrimitives.Look.Metal,
                        new Vector3(alongX ? 0f : pivot.x, pivot.y + 0.2f, alongX ? pivot.z : 0f), Vector3.zero,
                        alongX ? new Vector3(ArenaWidth - 1f, 0.15f, 0.25f) : new Vector3(0.25f, 0.15f, ArenaWidth - 1f), shadows: true);
                    rail.name = "SpikeRail";

                    var visual = new SpikeVisual { layer = layer, index = index };
                    visual.carriage = ProceduralPrimitives.Part(root, PrimitiveType.Cube, new Color(0.3f, 0.26f, 0.24f), ProceduralPrimitives.Look.Metal, pivot, Vector3.zero, new Vector3(0.5f, 0.3f, 0.5f)).transform;
                    visual.chain = ProceduralPrimitives.Part(root, PrimitiveType.Cylinder, new Color(0.35f, 0.33f, 0.33f), ProceduralPrimitives.Look.Metal, pivot, Vector3.zero, new Vector3(0.07f, 1f, 0.07f)).transform;
                    var ball = new GameObject("SpikeBall").transform;
                    ball.SetParent(root, false);
                    float d = spikeBallRadius * 2f;
                    ProceduralPrimitives.Part(ball, PrimitiveType.Sphere, new Color(0.2f, 0.18f, 0.18f), ProceduralPrimitives.Look.Metal, Vector3.zero, Vector3.zero, Vector3.one * d, shadows: true);
                    // Spikes: stretched cubes poking out along each axis and the diagonals
                    var spikeColor = new Color(0.75f, 0.72f, 0.7f);
                    foreach (var dir in new[] { Vector3.up, Vector3.down, Vector3.left, Vector3.right, Vector3.forward, Vector3.back,
                                                 new Vector3(1, 1, 1), new Vector3(-1, 1, -1), new Vector3(1, -1, -1), new Vector3(-1, -1, 1) })
                    {
                        var spike = ProceduralPrimitives.Part(ball, PrimitiveType.Cube, spikeColor, ProceduralPrimitives.Look.Metal, dir.normalized * (d * 0.55f), Vector3.zero, new Vector3(0.1f, 0.1f, d * 0.5f));
                        spike.transform.localRotation = Quaternion.LookRotation(dir.normalized);
                    }
                    visual.ball = ball;
                    spikeVisuals.Add(visual);
                }
            }
        }

        // Every peer, every frame on Hellfire: move the spike balls along their shared-clock paths
        private void AnimateSpikeBalls()
        {
            float clock = ServerNow;
            foreach (var v in spikeVisuals)
            {
                if (v.ball == null) continue;
                Vector3 ball = SpikeBallPosition(v.layer, v.index, clock, out Vector3 pivot);
                v.carriage.position = pivot;
                v.ball.position = ball;
                v.ball.Rotate(0f, 120f * Time.deltaTime, 0f, Space.Self);
                Vector3 rope = pivot - ball;
                v.chain.position = (pivot + ball) / 2f;
                v.chain.rotation = Quaternion.FromToRotation(Vector3.up, rope);
                v.chain.localScale = new Vector3(0.07f, rope.magnitude / 2f, 0.07f); // a cylinder is 2 units tall
            }
        }

        [ClientRpc]
        private void FireJetsClientRpc(int layer, int pattern, float warn, float burn)
        {
            StartCoroutine(FireJetsFx(layer, pattern, warn, burn));
        }

        // Nozzles on the two firing walls glow and hiss, then roar out flame toward the middle
        private IEnumerator FireJetsFx(int layer, int pattern, float warn, float burn)
        {
            var sides = pattern == 0 ? new[] { 0, 2 } : new[] { 1, 3 };
            var lit = new List<Transform>();
            var sideCenters = new List<Vector3>();
            foreach (int side in sides)
            {
                if (!nozzles.TryGetValue((layer, side), out var list) || list.Count == 0) continue;
                lit.AddRange(list);
                Vector3 c = Vector3.zero;
                foreach (var n in list) c += n.position / list.Count;
                sideCenters.Add(c);
            }
            if (lit.Count == 0) yield break;
            foreach (var c in sideCenters) Audio.SoundFx.PlayAt(Audio.Sound.FireWarn, c, 0.6f);

            float t = 0f;
            while (t < warn)
            {
                t += Time.deltaTime;
                float pulse = 1f + 0.8f * Mathf.Abs(Mathf.Sin(t * Mathf.Lerp(8f, 30f, t / warn)));
                foreach (var n in lit) if (n != null && n.childCount > 1) n.GetChild(1).localScale = new Vector3(0.38f * pulse, 0.1f * pulse, 0.02f);
                yield return null;
            }
            foreach (var n in lit) if (n != null && n.childCount > 1) n.GetChild(1).localScale = new Vector3(0.38f, 0.1f, 0.02f);

            var jets = new List<ParticleSystem>();
            foreach (var n in lit) if (n != null) jets.Add(FlameJet(n));
            var lights = new List<Light>();
            foreach (var c in sideCenters)
            {
                Audio.SoundFx.PlayAt(Audio.Sound.FireJet, c, 0.9f);
                var light = new GameObject("FireLight").AddComponent<Light>();
                light.transform.position = c - c.normalized * 1.5f;
                light.type = LightType.Point;
                light.color = new Color(1f, 0.5f, 0.15f);
                light.intensity = 3.5f;
                light.range = 8f;
                light.shadows = LightShadows.None;
                lights.Add(light);
            }
            yield return new WaitForSeconds(burn);
            foreach (var j in jets) if (j != null) { j.Stop(true, ParticleSystemStopBehavior.StopEmitting); Destroy(j.gameObject, 0.6f); }
            foreach (var l in lights) if (l != null) Destroy(l.gameObject);
        }

        // A cone of flame pointing out of the nozzle (its forward is toward the middle)
        private static ParticleSystem FlameJet(Transform nozzle)
        {
            var go = new GameObject("FlameJet");
            go.transform.SetParent(nozzle, false);
            go.transform.localPosition = new Vector3(0f, 0f, 0.25f);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.28f, 0.36f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(8f, 10.5f); // ~3m: the outer three rows
            main.startSize = new ParticleSystem.MinMaxCurve(0.35f, 0.7f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.9f, 0.4f), new Color(1f, 0.5f, 0.1f));
            main.gravityModifier = -0.3f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 120;
            var emission = ps.emission;
            emission.rateOverTime = 90f;
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 9f;
            shape.radius = 0.08f;
            var color = ps.colorOverLifetime;
            color.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(new Color(1f, 0.95f, 0.6f), 0f), new GradientColorKey(new Color(1f, 0.45f, 0.08f), 0.5f), new GradientColorKey(new Color(0.5f, 0.08f, 0.02f), 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.8f, 0.6f), new GradientAlphaKey(0f, 1f) });
            color.color = gradient;
            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.6f, 1f, 1.8f));
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = ProceduralPrimitives.ParticleMaterial;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            ps.Play();
            return ps;
        }

        [ClientRpc]
        private void LavaWarnClientRpc(ulong blockId, float seconds)
        {
            if (!NetworkManager.SpawnManager.SpawnedObjects.TryGetValue(blockId, out var obj)) return;
            var block = obj.GetComponent<BreakableBlock>();
            if (block == null) return;
            block.Warn(seconds);
            Audio.SoundFx.PlayAt(Audio.Sound.LavaWarn, block.RestPosition, 0.7f);
        }

        [ClientRpc]
        private void LavaEruptClientRpc(Vector3 center)
        {
            Audio.SoundFx.PlayAt(Audio.Sound.LavaErupt, center, 1f);
            ProceduralPrimitives.Burst(center + Vector3.up * 0.5f, new Color(1f, 0.85f, 0.25f), new Color(1f, 0.3f, 0.05f), 80, 10f, 0.4f, 1.6f);
            ProceduralPrimitives.Burst(center + Vector3.up * 0.5f, new Color(0.25f, 0.2f, 0.18f), new Color(0.1f, 0.08f, 0.08f), 30, 4f, 0.6f, -0.2f); // smoke
            StartCoroutine(EruptionFlash(center));
        }

        private IEnumerator EruptionFlash(Vector3 center)
        {
            var light = new GameObject("EruptionFlash").AddComponent<Light>();
            light.transform.position = center + Vector3.up;
            light.type = LightType.Point;
            light.color = new Color(1f, 0.45f, 0.1f);
            light.range = 9f;
            light.shadows = LightShadows.None;
            for (float t = 0f; t < 0.6f; t += Time.deltaTime)
            {
                light.intensity = Mathf.Lerp(6f, 0f, t / 0.6f);
                yield return null;
            }
            Destroy(light.gameObject);
        }

        // ===================== Look =====================

        private Material[] hellMaterials, hellMaterialsDark;

        // Hellfire blocks: the round's textures, scorched red
        private Material HellfireMaterial(int index, bool even)
        {
            var baseMats = GetMaterials();
            if (hellMaterials == null || hellMaterials.Length != baseMats.Length)
            {
                hellMaterials = new Material[baseMats.Length];
                hellMaterialsDark = new Material[baseMats.Length];
                for (int i = 0; i < baseMats.Length; i++)
                {
                    hellMaterials[i] = new Material(baseMats[i]) { name = baseMats[i].name + "_hell", color = new Color(1f, 0.52f, 0.4f) };
                    hellMaterialsDark[i] = new Material(baseMats[i]) { name = baseMats[i].name + "_hell_dark", color = new Color(0.85f, 0.42f, 0.33f) };
                }
            }
            return even ? hellMaterials[index] : hellMaterialsDark[index];
        }
    }
}
