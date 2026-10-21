using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Friendslop.Game;
using static Friendslop.Common.ProceduralPrimitives;

namespace Friendslop.Player
{
    // What a cat bought, readable at a glance on every peer. Purely cosmetic and local.
    //   Dig Radius: wider blade with a glowing gold edge      Dig Speed: embers off the shovel
    //   Move Speed: glowing foot trails and streaks           Jump Height: metal coil-spring legs
    //   Feather Fall: feather wings that flap when falling    Coin Magnet: a magnet orbiting the head
    //   Decay Immunity: a blue shield ring under the feet     Sabotage: a lit badge over the head
    //   Ghost Step (active): pale aura and drifting wisps
    public class UpgradeVisuals : MonoBehaviour
    {
        [Header("Blade")]
        [Tooltip("Extra blade width per Dig Radius stack (0.35 = 35% wider)")]
        public float bladeWidthPerStack = 0.35f;

        [Header("Speed")]
        public float minSpeedForTrails = 2f;

        [Header("Springs")]
        public float springHeight = 0.32f;

        [Header("Sabotage Badge")]
        public float badgeHeightAboveHead = 1.15f;

        private ShovelController shovel;
        private ShovelModelGenerator modelGen;
        private float nextPoll;
        private readonly Dictionary<UpgradeType, int> levels = new();
        private UpgradeType? sabotage;
        private bool sabotageUsed;

        private Vector3 lastPosition;
        private Vector3 velocity; // from movement, so it works for other players' kinematic bodies too

        private int Level(UpgradeType type) => levels.TryGetValue(type, out int l) ? l : 0;

        private void Awake()
        {
            shovel = GetComponent<ShovelController>();
            modelGen = GetComponent<ShovelModelGenerator>();
            lastPosition = transform.position;
        }

        private void OnDestroy()
        {
            // These live in world space, not under the player
            foreach (var line in lines) if (line.renderer != null) Destroy(line.renderer.gameObject);
            if (badge != null) Destroy(badge.gameObject);
        }

        // Your own cat seen from inside (first person): skip things that would float in your face
        private bool FirstPersonSelf
        {
            get
            {
                if (!shovel.IsOwner) return false;
                var cam = UnityEngine.Camera.main;
                var view = cam != null ? cam.GetComponent<Friendslop.Camera.FirstPersonCamera>() : null;
                return view != null && view.IsFirstPerson;
            }
        }

        private void LateUpdate()
        {
            if (shovel == null || !shovel.IsSpawned) return;

            // Stacks only change in the shop; a few checks a second is plenty
            if (Time.unscaledTime >= nextPoll)
            {
                nextPoll = Time.unscaledTime + 0.25f;
                Poll();
            }

            Vector3 moved = transform.position - lastPosition;
            lastPosition = transform.position;
            if (moved.sqrMagnitude > 9f) velocity = Vector3.zero; // a respawn teleport, not real movement
            else velocity = Vector3.Lerp(velocity, moved / Mathf.Max(Time.deltaTime, 0.0001f), 0.5f);

            bool fpSelf = FirstPersonSelf;
            UpdateSpeed(fpSelf);
            UpdateSprings();
            UpdateWings(fpSelf);
            UpdateMagnet(fpSelf);
            UpdateEmbers(fpSelf);
            UpdateShieldRing();
            UpdateBadge(fpSelf);
            UpdateGhost(fpSelf);
            UpdateBladeEdges();
        }

        private void Poll()
        {
            var upgrades = UpgradeSystem.Instance;
            ulong id = shovel.OwnerClientId;
            int oldRadius = Level(UpgradeType.DigRadius), oldJump = Level(UpgradeType.JumpHeight);
            levels.Clear();
            if (upgrades != null)
                foreach (UpgradeType type in System.Enum.GetValues(typeof(UpgradeType)))
                {
                    int l = upgrades.GetUpgradeLevel(id, type);
                    if (l > 0) levels[type] = l;
                }

            var tool = upgrades != null ? upgrades.GetSabotage(id) : null;
            UpgradeType? newSabotage = tool != null ? tool.type : (UpgradeType?)null;
            sabotageUsed = tool != null && upgrades.IsAbilityUsed(id, tool.type);
            if (newSabotage != sabotage)
            {
                sabotage = newSabotage;
                RebuildBadge();
            }

            if (Level(UpgradeType.JumpHeight) != oldJump) RebuildSprings();

            // The first-person shovel is rebuilt when the shovel type changes, so look it up every poll
            if (Level(UpgradeType.DigRadius) != oldRadius || BladesChanged()) ApplyBladeWidth();
            ApplyToolTier();
        }

        // ===================== Tool tier (all Mining upgrades) =====================
        // Minecraft-style: the blade goes wood, stone, iron, gold, diamond, netherite as you buy
        // Dig Speed and Dig Radius. Only on the tool pack's shovel (it has a separate blade mesh).

        private readonly Dictionary<Renderer, int> tierApplied = new();

        private void ApplyToolTier()
        {
            int tier = ToolModels.TierFor(Level(UpgradeType.DigSpeed) + Level(UpgradeType.DigRadius));
            foreach (var blade in FindBlades())
                foreach (var r in blade.GetComponentsInChildren<Renderer>(true))
                {
                    if (r.name != ShovelMeshBuilder.BladeTipName) continue;
                    if (tierApplied.TryGetValue(r, out int applied) && applied == tier) continue;
                    r.sharedMaterial = ToolModels.TierMaterial(tier);
                    tierApplied[r] = tier;
                }
            if (tierApplied.Count > 32) // rebuilt shovels leave destroyed renderers behind
            {
                var dead = new List<Renderer>();
                foreach (var r in tierApplied.Keys) if (r == null) dead.Add(r);
                foreach (var r in dead) tierApplied.Remove(r);
            }
        }

        // ===================== Wider blade with a glowing edge (Dig Radius) =====================

        private readonly Dictionary<Transform, Vector3> bladeBaseScale = new();
        private readonly List<Renderer> bladeEdges = new();
        private int lastBladeCount = -1;

        private List<Transform> FindBlades()
        {
            var found = new List<Transform>();
            if (modelGen != null && modelGen.ModelRoot != null)
                foreach (var t in modelGen.ModelRoot.GetComponentsInChildren<Transform>(true))
                    if (t.name == "Blade") found.Add(t);
            if (shovel.IsOwner && UnityEngine.Camera.main != null)
            {
                var view = UnityEngine.Camera.main.transform.Find("ViewModel");
                if (view != null)
                    foreach (var t in view.GetComponentsInChildren<Transform>(true))
                        if (t.name == "Blade") found.Add(t);
            }
            return found;
        }

        private bool BladesChanged()
        {
            var blades = FindBlades();
            if (blades.Count != lastBladeCount) return true;
            foreach (var b in blades) if (!bladeBaseScale.ContainsKey(b)) return true;
            return false;
        }

        private void ApplyBladeWidth()
        {
            var blades = FindBlades();
            lastBladeCount = blades.Count;
            int stacks = Level(UpgradeType.DigRadius);
            float widen = 1f + bladeWidthPerStack * stacks;
            bladeEdges.RemoveAll(r => r == null);
            foreach (var blade in blades)
            {
                if (!bladeBaseScale.TryGetValue(blade, out var baseScale))
                {
                    baseScale = blade.localScale;
                    bladeBaseScale[blade] = baseScale;
                    AddBladeEdge(blade);
                }
                blade.localScale = new Vector3(baseScale.x * widen, baseScale.y, baseScale.z);
            }
        }

        // A thin gold strip along the cutting edge, sized from the blade's own parts
        private void AddBladeEdge(Transform blade)
        {
            var parts = blade.GetComponentsInChildren<Renderer>();
            if (parts.Length == 0) return;
            var b = new Bounds(blade.InverseTransformPoint(parts[0].bounds.center), Vector3.zero);
            foreach (var r in parts)
            {
                b.Encapsulate(blade.InverseTransformPoint(r.bounds.min));
                b.Encapsulate(blade.InverseTransformPoint(r.bounds.max));
            }
            var edge = Part(blade, PrimitiveType.Cube, new Color(1f, 0.8f, 0.25f), Look.Glow,
                new Vector3(b.center.x, b.center.y, b.max.z), Vector3.zero,
                new Vector3(Mathf.Max(0.02f, b.size.x * 1.02f), Mathf.Max(0.01f, b.size.y * 1.3f), 0.025f));
            edge.name = "BladeEdge";
            bladeEdges.Add(edge.GetComponent<Renderer>());
        }

        private void UpdateBladeEdges()
        {
            bool show = Level(UpgradeType.DigRadius) > 0;
            foreach (var r in bladeEdges) if (r != null) r.enabled = show;
        }

        // ===================== Foot trails and streaks (Move Speed) =====================

        private readonly List<TrailRenderer> trails = new();

        private class Line
        {
            public LineRenderer renderer;
            public float bornAt;
            public Vector3 start, dir;
        }
        private readonly List<Line> lines = new();
        private float lineBudget;
        private const float LineLifetime = 0.3f;

        private void UpdateSpeed(bool fpSelf)
        {
            int stacks = Level(UpgradeType.MoveSpeed);
            Vector3 flat = new Vector3(velocity.x, 0f, velocity.z);
            bool moving = stacks > 0 && flat.magnitude > minSpeedForTrails;

            if (stacks > 0 && trails.Count == 0)
            {
                trails.Add(CreateTrail(new Vector3(-0.15f, 0.08f, -0.1f)));
                trails.Add(CreateTrail(new Vector3(0.15f, 0.08f, -0.1f)));
            }
            foreach (var t in trails)
            {
                t.emitting = moving;
                t.time = 0.2f + 0.05f * stacks;
                t.widthMultiplier = 0.08f + 0.02f * stacks;
            }

            // Streaks rushing past (not in your own first-person view)
            if (moving && !fpSelf)
            {
                lineBudget += (8f + 5f * stacks) * Time.deltaTime;
                while (lineBudget >= 1f) { lineBudget -= 1f; SpawnLine(flat.normalized); }
            }
            else lineBudget = 0f;

            foreach (var line in lines)
            {
                if (line.renderer == null || !line.renderer.gameObject.activeSelf) continue;
                float age = (Time.time - line.bornAt) / LineLifetime;
                if (age >= 1f) { line.renderer.gameObject.SetActive(false); continue; }
                Vector3 head = line.start - line.dir * (age * 0.6f);
                line.renderer.SetPosition(0, head);
                line.renderer.SetPosition(1, head - line.dir * Mathf.Lerp(0.55f, 0.15f, age));
                line.renderer.startColor = new Color(0.75f, 0.95f, 1f, 0.8f * (1f - age));
                line.renderer.endColor = new Color(0.4f, 0.8f, 1f, 0f);
            }
        }

        private TrailRenderer CreateTrail(Vector3 localPos)
        {
            var go = new GameObject("SpeedTrail");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = localPos;
            var t = go.AddComponent<TrailRenderer>();
            t.sharedMaterial = ParticleMaterial;
            t.minVertexDistance = 0.05f;
            t.shadowCastingMode = ShadowCastingMode.Off;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(new Color(0.6f, 0.95f, 1f), 0f), new GradientColorKey(new Color(0.2f, 0.5f, 1f), 1f) },
                      new[] { new GradientAlphaKey(0.85f, 0f), new GradientAlphaKey(0f, 1f) });
            t.colorGradient = g;
            t.widthCurve = AnimationCurve.Linear(0f, 1f, 1f, 0f);
            t.emitting = false;
            return t;
        }

        private void SpawnLine(Vector3 dir)
        {
            Line line = null;
            foreach (var l in lines)
                if (l.renderer != null && !l.renderer.gameObject.activeSelf) { line = l; break; }
            if (line == null)
            {
                var go = new GameObject("SpeedLine");
                var r = go.AddComponent<LineRenderer>();
                r.sharedMaterial = ParticleMaterial;
                r.positionCount = 2;
                r.useWorldSpace = true;
                r.widthMultiplier = 0.03f;
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.receiveShadows = false;
                line = new Line { renderer = r };
                lines.Add(line);
            }

            Vector3 side = Vector3.Cross(Vector3.up, dir);
            line.start = transform.position + side * Random.Range(-0.4f, 0.4f) + Vector3.up * Random.Range(0.15f, 1.1f) - dir * 0.2f;
            line.dir = dir;
            line.bornAt = Time.time;
            line.renderer.gameObject.SetActive(true);
            line.renderer.SetPosition(0, line.start);
            line.renderer.SetPosition(1, line.start - dir * 0.55f);
        }

        // ===================== Coil-spring legs (Jump Height) =====================

        private readonly List<Transform> springs = new();
        private float springSquash = 1f, springSquashVelocity;
        private bool wasAirborne;

        private void RebuildSprings()
        {
            foreach (var s in springs) if (s != null) Destroy(s.gameObject);
            springs.Clear();
            int stacks = Level(UpgradeType.JumpHeight);
            if (stacks <= 0) return;

            int coils = 3 + stacks; // more stacks, more coils
            float wire = 0.012f + 0.002f * stacks;
            var color = Color.Lerp(new Color(0.8f, 0.82f, 0.88f), new Color(1f, 0.8f, 0.3f), (stacks - 1) / 4f); // steel to gold
            foreach (var pos in new[] { new Vector3(-0.1f, 0f, 0.16f), new Vector3(0.1f, 0f, 0.16f), new Vector3(-0.1f, 0f, -0.16f), new Vector3(0.1f, 0f, -0.16f) })
                springs.Add(CoilObject(transform, pos, coils, springHeight, 0.05f, wire, color).transform);
        }

        private void UpdateSprings()
        {
            if (springs.Count == 0) return;
            // Stretch going up, squash on landing, settle with a boing
            float target = velocity.y > 1f ? 1.35f : velocity.y < -1f ? 1.15f : 1f;
            if (wasAirborne && Mathf.Abs(velocity.y) < 0.5f) springSquash = 0.55f; // just landed
            wasAirborne = Mathf.Abs(velocity.y) > 1f;
            springSquash = Mathf.SmoothDamp(springSquash, target, ref springSquashVelocity, 0.08f);
            float walk = new Vector3(velocity.x, 0f, velocity.z).sqrMagnitude > 0.25f && Mathf.Abs(velocity.y) < 0.3f
                ? Mathf.Sin(Time.time * 18f) * 0.06f : 0f; // bouncy walk
            foreach (var s in springs)
                if (s != null) s.localScale = new Vector3(1f, springSquash + walk, 1f);
        }

        // ===================== Feather wings (Feather Fall) =====================

        private Transform wingLeft, wingRight;

        private void UpdateWings(bool fpSelf)
        {
            bool want = Level(UpgradeType.FeatherFall) > 0 && !fpSelf;
            if (want && wingLeft == null)
            {
                wingLeft = MakeWing(-1f);
                wingRight = MakeWing(1f);
            }
            if (wingLeft == null) return;
            wingLeft.gameObject.SetActive(want);
            wingRight.gameObject.SetActive(want);
            if (!want) return;

            // Spread and flap while falling, folded with a gentle sway otherwise
            bool falling = velocity.y < -1f;
            float flap = falling ? 35f + Mathf.Sin(Time.time * 16f) * 25f : 10f + Mathf.Sin(Time.time * 2f) * 4f;
            wingLeft.localRotation = Quaternion.Euler(0f, -20f, flap + 60f);
            wingRight.localRotation = Quaternion.Euler(0f, 20f, -flap - 60f);
        }

        private Transform MakeWing(float side)
        {
            var pivot = new GameObject("FeatherWing").transform;
            pivot.SetParent(transform, false);
            pivot.localPosition = new Vector3(0.12f * side, shovel.bodyHeight * 0.72f, -0.12f);
            var feather = UpgradeModels.Build(UpgradeType.FeatherFall).transform;
            feather.SetParent(pivot, false);
            feather.localPosition = new Vector3(0f, 0.15f, 0f);
            feather.localScale = Vector3.one * 1.6f;
            return pivot;
        }

        // ===================== Orbiting magnet (Coin Magnet) =====================

        private Transform magnet;
        private ParticleSystem magnetSparkles;

        private void UpdateMagnet(bool fpSelf)
        {
            bool want = Level(UpgradeType.CoinMagnet) > 0 && !fpSelf;
            if (want && magnet == null)
            {
                magnet = UpgradeModels.Build(UpgradeType.CoinMagnet).transform;
                magnet.SetParent(transform, false);
                magnet.localScale = Vector3.one * 0.85f;
                magnetSparkles = Particles(magnet, Vector3.down * 0.15f, new ParticleSettings
                {
                    colorA = new Color(1f, 0.85f, 0.3f, 0.9f), colorB = new Color(1f, 0.95f, 0.6f, 0.6f),
                    rate = 10f, lifetime = 0.6f, speed = 0.15f, size = 0.06f, radius = 0.08f, gravity = -0.05f,
                });
            }
            if (magnet == null) return;
            magnet.gameObject.SetActive(want);
            if (!want) return;

            float a = Time.time * 1.6f;
            magnet.localPosition = new Vector3(Mathf.Cos(a) * 0.5f, shovel.bodyHeight * 0.95f + Mathf.Sin(Time.time * 3f) * 0.05f, Mathf.Sin(a) * 0.5f);
            magnet.localRotation = Quaternion.Euler(0f, -a * Mathf.Rad2Deg, Mathf.Sin(Time.time * 4f) * 12f);
        }

        // ===================== Embers off the shovel (Dig Speed) =====================

        private ParticleSystem embers;

        private void UpdateEmbers(bool fpSelf)
        {
            int stacks = Level(UpgradeType.DigSpeed);
            if (stacks > 0 && embers == null)
            {
                Transform held = null;
                if (modelGen != null && modelGen.ModelRoot != null)
                    foreach (var t in modelGen.ModelRoot.GetComponentsInChildren<Transform>(true))
                        if (t.name == "Shovel" || t.name == "Blade") { held = t; if (t.name == "Blade") break; }
                if (held == null) held = transform;
                embers = Particles(held, Vector3.zero, new ParticleSettings
                {
                    colorA = new Color(1f, 0.55f, 0.1f, 1f), colorB = new Color(1f, 0.9f, 0.3f, 1f),
                    rate = 6f, lifetime = 0.5f, speed = 0.6f, size = 0.05f, radius = 0.06f, gravity = -0.3f, worldSpace = true,
                });
            }
            if (embers == null) return;
            var emission = embers.emission;
            emission.rateOverTime = stacks > 0 && !fpSelf ? 5f + 5f * stacks : 0f;
        }

        // ===================== Shield ring under the feet (Decay Immunity) =====================

        private Renderer shieldRing;
        private MaterialPropertyBlock ringProps;

        private void UpdateShieldRing()
        {
            int stacks = Level(UpgradeType.DecayResist);
            if (stacks > 0 && shieldRing == null)
            {
                var ring = Part(transform, PrimitiveType.Cylinder, new Color(0.35f, 0.65f, 1f, 0.3f), Look.Glass,
                    new Vector3(0f, 0.03f, 0f), Vector3.zero, new Vector3(0.95f, 0.01f, 0.95f));
                ring.name = "ShieldRing";
                Part(ring.transform, PrimitiveType.Cylinder, new Color(0.6f, 0.85f, 1f, 0.5f), Look.Glass,
                    new Vector3(0f, 0.5f, 0f), Vector3.zero, new Vector3(0.75f, 1f, 0.75f)); // brighter inner disc
                shieldRing = ring.GetComponent<Renderer>();
                ringProps = new MaterialPropertyBlock();
            }
            if (shieldRing == null) return;
            shieldRing.gameObject.SetActive(stacks > 0);
            if (stacks <= 0) return;
            float pulse = 0.18f + 0.07f * stacks + Mathf.Sin(Time.time * 3f) * 0.05f;
            ringProps.SetColor("_Color", new Color(0.35f, 0.65f, 1f, pulse));
            shieldRing.SetPropertyBlock(ringProps);
            shieldRing.transform.localRotation = Quaternion.Euler(0f, Time.time * 40f, 0f);
        }

        // ===================== Sabotage badge =====================

        private Transform badge, badgeModel;
        private Light badgeLight;

        private void RebuildBadge()
        {
            if (badge != null) Destroy(badge.gameObject);
            badge = null;
            if (sabotage == null) return;

            var color = new Color(1f, 0.35f, 0.3f);
            badge = new GameObject("SabotageBadge").transform;
            badgeModel = UpgradeModels.Build(sabotage.Value).transform;
            badgeModel.SetParent(badge, false);
            badgeModel.localScale = Vector3.one * 1.3f;
            // Glowing red halo ring under the icon, and a little light so it reads from across the arena
            Part(badge, PrimitiveType.Cylinder, color, Look.Glow, new Vector3(0f, -0.22f, 0f), Vector3.zero, new Vector3(0.42f, 0.008f, 0.42f));
            Part(badge, PrimitiveType.Cylinder, new Color(0.15f, 0.05f, 0.05f), Look.Plain, new Vector3(0f, -0.215f, 0f), Vector3.zero, new Vector3(0.34f, 0.009f, 0.34f));
            badgeLight = badge.gameObject.AddComponent<Light>();
            badgeLight.type = LightType.Point;
            badgeLight.color = color;
            badgeLight.range = 2.5f;
            badgeLight.intensity = 1.2f;
            badgeLight.shadows = LightShadows.None;
        }

        private void UpdateBadge(bool fpSelf)
        {
            if (badge == null) return;
            badge.gameObject.SetActive(!fpSelf);

            float bob = Mathf.Sin(Time.time * 2f + shovel.OwnerClientId) * 0.06f;
            badge.position = transform.position + Vector3.up * (shovel.bodyHeight + badgeHeightAboveHead + bob);
            badge.rotation = Quaternion.identity;
            badgeModel.localRotation = Quaternion.Euler(0f, Time.time * 90f, 0f);
            // Used this round: smaller and unlit so others know it's spent
            badge.localScale = Vector3.one * (sabotageUsed ? 0.6f : 1f);
            badgeLight.enabled = !sabotageUsed;
        }

        // ===================== Ghost Step (while active) =====================

        private Renderer ghostAura;
        private ParticleSystem ghostWisps;

        private void UpdateGhost(bool fpSelf)
        {
            var upgrades = UpgradeSystem.Instance;
            bool ghosting = upgrades != null && upgrades.IsGhosting(shovel.OwnerClientId);
            if (ghosting && ghostAura == null)
            {
                var aura = Part(transform, PrimitiveType.Capsule, new Color(0.85f, 0.9f, 1f, 0.22f), Look.Glass,
                    new Vector3(0f, shovel.bodyHeight / 2f, 0f), Vector3.zero, new Vector3(0.9f, shovel.bodyHeight / 2f + 0.1f, 0.9f));
                aura.name = "GhostAura";
                ghostAura = aura.GetComponent<Renderer>();
                ghostWisps = Particles(transform, new Vector3(0f, shovel.bodyHeight / 2f, 0f), new ParticleSettings
                {
                    colorA = new Color(0.9f, 0.95f, 1f, 0.7f), colorB = new Color(0.7f, 0.8f, 1f, 0.4f),
                    rate = 25f, lifetime = 0.9f, speed = 0.2f, size = 0.18f, radius = 0.35f, gravity = -0.15f, worldSpace = true,
                });
            }
            if (ghostAura == null) return;
            ghostAura.enabled = ghosting && !fpSelf;
            var emission = ghostWisps.emission;
            emission.rateOverTime = ghosting ? 25f : 0f;
            if (ghosting)
                ghostAura.transform.localScale = new Vector3(0.9f, shovel.bodyHeight / 2f + 0.1f, 0.9f) * (1f + Mathf.Sin(Time.time * 7f) * 0.04f);
        }
    }
}
