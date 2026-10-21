using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Friendslop.Game;

namespace Friendslop.Player
{
    // What a cat bought, readable at a glance on every peer: wider shovel blade (Dig Radius),
    // motion lines (Move Speed), springy legs (Jump Height), a floating badge for the sabotage
    // tool they carry, and a pale aura while Ghost Step is on. Purely cosmetic and local.
    public class UpgradeVisuals : MonoBehaviour
    {
        [Header("Blade")]
        [Tooltip("Extra blade width per Dig Radius stack (0.35 = 35% wider)")]
        public float bladeWidthPerStack = 0.35f;

        [Header("Speed Lines")]
        public float linesPerSecond = 10f;
        public float extraLinesPerStack = 6f;
        public float lineLifetime = 0.3f;
        [Tooltip("Only while moving at least this fast (m/s)")]
        public float minSpeedForLines = 2f;

        [Header("Springs")]
        public float springHeight = 0.32f;
        public float springRadius = 0.07f;

        [Header("Sabotage Badge")]
        public float badgeHeightAboveHead = 1.15f;

        private ShovelController shovel;
        private ShovelModelGenerator modelGen;
        private float nextPoll;

        private int digRadiusStacks, moveSpeedStacks, jumpStacks;
        private UpgradeType? sabotage;
        private bool sabotageUsed;

        private void Awake()
        {
            shovel = GetComponent<ShovelController>();
            modelGen = GetComponent<ShovelModelGenerator>();
            lastPosition = transform.position;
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

        private void OnDestroy()
        {
            foreach (var line in lines) if (line.renderer != null) Destroy(line.renderer.gameObject);
            if (badge != null) Destroy(badge.gameObject);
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

            UpdateSpeedLines();
            UpdateSprings();
            UpdateBadge();
            UpdateGhostAura();
        }

        private Vector3 lastPosition;
        private Vector3 velocity; // from movement, so it works for other players' kinematic bodies too

        private void Poll()
        {
            var upgrades = UpgradeSystem.Instance;
            ulong id = shovel.OwnerClientId;
            int newRadius = upgrades != null ? upgrades.GetUpgradeLevel(id, UpgradeType.DigRadius) : 0;
            moveSpeedStacks = upgrades != null ? upgrades.GetUpgradeLevel(id, UpgradeType.MoveSpeed) : 0;
            jumpStacks = upgrades != null ? upgrades.GetUpgradeLevel(id, UpgradeType.JumpHeight) : 0;

            var tool = upgrades != null ? upgrades.GetSabotage(id) : null;
            UpgradeType? newSabotage = tool != null ? tool.type : (UpgradeType?)null;
            sabotageUsed = tool != null && upgrades.IsAbilityUsed(id, tool.type);
            if (newSabotage != sabotage)
            {
                sabotage = newSabotage;
                RebuildBadge();
            }

            // The first-person shovel is rebuilt when the shovel type changes, so look it up every poll
            if (newRadius != digRadiusStacks || BladesChanged())
            {
                digRadiusStacks = newRadius;
                ApplyBladeWidth();
            }
        }

        // ===================== Wider blade (Dig Radius) =====================

        private readonly Dictionary<Transform, Vector3> bladeBaseScale = new();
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
            float widen = 1f + bladeWidthPerStack * digRadiusStacks;
            foreach (var blade in blades)
            {
                if (!bladeBaseScale.TryGetValue(blade, out var baseScale))
                {
                    baseScale = blade.localScale;
                    bladeBaseScale[blade] = baseScale;
                }
                blade.localScale = new Vector3(baseScale.x * widen, baseScale.y, baseScale.z);
            }
        }

        // ===================== Motion lines (Move Speed) =====================

        private class Line
        {
            public LineRenderer renderer;
            public float bornAt;
            public Vector3 start;
            public Vector3 dir;
        }
        private readonly List<Line> lines = new();
        private float lineBudget;
        private static Material lineMaterial;

        private static Material LineMaterial
        {
            get
            {
                // Sprites/Default is always included in builds and blends vertex color + alpha
                if (lineMaterial == null) lineMaterial = new Material(Shader.Find("Sprites/Default"));
                return lineMaterial;
            }
        }

        private void UpdateSpeedLines()
        {
            float dt = Mathf.Max(Time.deltaTime, 0.0001f);
            Vector3 moved = transform.position - lastPosition;
            lastPosition = transform.position;
            if (moved.sqrMagnitude > 9f) velocity = Vector3.zero; // a respawn teleport, not real movement
            else velocity = Vector3.Lerp(velocity, moved / dt, 0.5f);

            Vector3 flat = new Vector3(velocity.x, 0f, velocity.z);
            bool emit = moveSpeedStacks > 0 && flat.magnitude > minSpeedForLines && !FirstPersonSelf;

            if (emit)
            {
                lineBudget += (linesPerSecond + extraLinesPerStack * moveSpeedStacks) * Time.deltaTime;
                while (lineBudget >= 1f)
                {
                    lineBudget -= 1f;
                    SpawnLine(flat.normalized);
                }
            }
            else lineBudget = 0f;

            for (int i = lines.Count - 1; i >= 0; i--)
            {
                var line = lines[i];
                float age = (Time.time - line.bornAt) / lineLifetime;
                if (age >= 1f || line.renderer == null)
                {
                    if (line.renderer != null) line.renderer.gameObject.SetActive(false);
                    continue;
                }
                // Streams backwards and thins out
                Vector3 head = line.start - line.dir * (age * 0.6f);
                float length = Mathf.Lerp(0.55f, 0.15f, age);
                line.renderer.SetPosition(0, head);
                line.renderer.SetPosition(1, head - line.dir * length);
                var c = new Color(1f, 1f, 1f, 0.75f * (1f - age));
                line.renderer.startColor = c;
                line.renderer.endColor = new Color(1f, 1f, 1f, 0f);
            }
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
                r.sharedMaterial = LineMaterial;
                r.positionCount = 2;
                r.useWorldSpace = true;
                r.widthMultiplier = 0.025f;
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.receiveShadows = false;
                line = new Line { renderer = r };
                lines.Add(line);
            }

            // Somewhere around the body, behind the direction of travel
            Vector3 side = Vector3.Cross(Vector3.up, dir);
            Vector3 offset = side * Random.Range(-0.4f, 0.4f) + Vector3.up * Random.Range(0.15f, 1.1f) - dir * 0.2f;
            line.start = transform.position + offset;
            line.dir = dir;
            line.bornAt = Time.time;
            line.renderer.gameObject.SetActive(true);
            line.renderer.SetPosition(0, line.start);
            line.renderer.SetPosition(1, line.start - dir * 0.55f);
        }

        // ===================== Spring legs (Jump Height) =====================

        private readonly List<LineRenderer> springs = new();
        private float springSquash = 1f;
        private float springSquashVelocity;
        private bool wasAirborne;

        private void UpdateSprings()
        {
            bool want = jumpStacks > 0;
            if (want && springs.Count == 0)
            {
                // Two coils under the hips, front and back
                springs.Add(CreateSpring(new Vector3(0f, 0f, 0.18f)));
                springs.Add(CreateSpring(new Vector3(0f, 0f, -0.18f)));
            }
            foreach (var s in springs) s.gameObject.SetActive(want);
            if (!want) return;

            // Stretch going up, squash on landing, settle with a boing
            bool rising = velocity.y > 1f;
            float target = rising ? 1.35f : velocity.y < -1f ? 1.15f : 1f;
            if (wasAirborne && Mathf.Abs(velocity.y) < 0.5f) springSquash = 0.55f; // just landed
            wasAirborne = Mathf.Abs(velocity.y) > 1f;
            springSquash = Mathf.SmoothDamp(springSquash, target, ref springSquashVelocity, 0.08f);
            bool walking = new Vector3(velocity.x, 0f, velocity.z).sqrMagnitude > 0.25f;
            if (walking && Mathf.Abs(velocity.y) < 0.3f)
                springSquash += Mathf.Sin(Time.time * 18f) * 0.02f; // bouncy walk

            int coils = 3 + jumpStacks; // more stacks, more coils
            float height = springHeight * (1f + 0.08f * jumpStacks) * springSquash;
            foreach (var s in springs) SetHelix(s, coils, height);
        }

        private LineRenderer CreateSpring(Vector3 localPos)
        {
            var go = new GameObject("SpringLeg");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = localPos;
            var r = go.AddComponent<LineRenderer>();
            r.sharedMaterial = LineMaterial;
            r.useWorldSpace = false;
            r.widthMultiplier = 0.022f;
            r.startColor = r.endColor = new Color(0.78f, 0.8f, 0.85f);
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.numCapVertices = 2;
            return r;
        }

        private void SetHelix(LineRenderer r, int coils, float height)
        {
            const int pointsPerCoil = 10;
            int count = coils * pointsPerCoil + 1;
            if (r.positionCount != count) r.positionCount = count;
            for (int i = 0; i < count; i++)
            {
                float t = i / (float)(count - 1);
                float angle = t * coils * Mathf.PI * 2f;
                r.SetPosition(i, new Vector3(Mathf.Cos(angle) * springRadius, t * height, Mathf.Sin(angle) * springRadius));
            }
        }

        // ===================== Sabotage badge =====================

        private Transform badge;
        private Renderer[] badgeRenderers;

        private void RebuildBadge()
        {
            if (badge != null) Destroy(badge.gameObject);
            badge = null;
            if (sabotage == null) return;

            badge = new GameObject("SabotageBadge").transform;
            switch (sabotage.Value)
            {
                case UpgradeType.Earthquake: // orange lightning-bolt crack
                    BadgePart(PrimitiveType.Cube, new Color(1f, 0.55f, 0.15f), new Vector3(-0.04f, 0.1f, 0f), new Vector3(0f, 0f, -25f), new Vector3(0.07f, 0.2f, 0.07f));
                    BadgePart(PrimitiveType.Cube, new Color(1f, 0.55f, 0.15f), new Vector3(0.02f, 0f, 0f), new Vector3(0f, 0f, 60f), new Vector3(0.07f, 0.14f, 0.07f));
                    BadgePart(PrimitiveType.Cube, new Color(1f, 0.55f, 0.15f), new Vector3(0.06f, -0.1f, 0f), new Vector3(0f, 0f, -25f), new Vector3(0.07f, 0.2f, 0.07f));
                    break;
                case UpgradeType.BlindToss: // lumpy dirt ball
                    BadgePart(PrimitiveType.Sphere, new Color(0.45f, 0.29f, 0.14f), Vector3.zero, Vector3.zero, Vector3.one * 0.24f);
                    BadgePart(PrimitiveType.Sphere, new Color(0.38f, 0.24f, 0.11f), new Vector3(0.08f, 0.07f, 0.03f), Vector3.zero, Vector3.one * 0.12f);
                    BadgePart(PrimitiveType.Sphere, new Color(0.38f, 0.24f, 0.11f), new Vector3(-0.07f, -0.06f, 0.05f), Vector3.zero, Vector3.one * 0.1f);
                    break;
                case UpgradeType.IcePatch: // glassy ice cube
                    BadgePart(PrimitiveType.Cube, new Color(0.7f, 0.93f, 1f), Vector3.zero, new Vector3(20f, 0f, 20f), Vector3.one * 0.2f, glass: true);
                    BadgePart(PrimitiveType.Cube, Color.white, Vector3.zero, new Vector3(20f, 0f, 20f), Vector3.one * 0.1f);
                    break;
            }
            badgeRenderers = badge.GetComponentsInChildren<Renderer>();
        }

        private void BadgePart(PrimitiveType primitive, Color color, Vector3 pos, Vector3 euler, Vector3 scale, bool glass = false)
        {
            var go = GameObject.CreatePrimitive(primitive);
            DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(badge, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = Quaternion.Euler(euler);
            go.transform.localScale = scale;

            var template = Resources.Load<Material>(glass ? "Materials/PickupGlass" : "Materials/GlowTemplate");
            var mat = template != null ? new Material(template) : new Material(Shader.Find("Standard"));
            mat.color = glass ? new Color(color.r, color.g, color.b, 0.6f) : color;
            mat.SetColor("_EmissionColor", color * 0.6f); // readable on the dim lower floors
            var r = go.GetComponent<Renderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.Off;
        }

        private void UpdateBadge()
        {
            if (badge == null) return;
            badge.gameObject.SetActive(!FirstPersonSelf);

            float bob = Mathf.Sin(Time.time * 2f + shovel.OwnerClientId) * 0.06f;
            badge.position = transform.position + Vector3.up * (shovel.bodyHeight + badgeHeightAboveHead + bob);
            badge.rotation = Quaternion.Euler(0f, Time.time * 90f, 0f);
            // Used this round: smaller and see-through so others know it's spent
            badge.localScale = Vector3.one * (sabotageUsed ? 0.6f : 1f);
            foreach (var r in badgeRenderers) if (r != null) r.enabled = !sabotageUsed || Mathf.Repeat(Time.time, 1f) < 0.85f;
        }

        // ===================== Ghost Step aura =====================

        private Renderer ghostAura;

        private void UpdateGhostAura()
        {
            var upgrades = UpgradeSystem.Instance;
            bool ghosting = upgrades != null && upgrades.IsGhosting(shovel.OwnerClientId);
            if (ghosting && ghostAura == null)
            {
                var go = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                go.name = "GhostAura";
                DestroyImmediate(go.GetComponent<Collider>());
                go.transform.SetParent(transform, false);
                go.transform.localPosition = new Vector3(0f, shovel.bodyHeight / 2f, 0f);
                go.transform.localScale = new Vector3(0.9f, shovel.bodyHeight / 2f + 0.1f, 0.9f);
                var template = Resources.Load<Material>("Materials/PickupGlass");
                var mat = template != null ? new Material(template) : new Material(Shader.Find("Standard"));
                mat.color = new Color(0.85f, 0.9f, 1f, 0.22f);
                mat.SetColor("_EmissionColor", new Color(0.7f, 0.8f, 1f) * 0.8f);
                ghostAura = go.GetComponent<Renderer>();
                ghostAura.sharedMaterial = mat;
                ghostAura.shadowCastingMode = ShadowCastingMode.Off;
            }
            if (ghostAura == null) return;
            ghostAura.enabled = ghosting && !FirstPersonSelf;
            if (ghosting)
                ghostAura.transform.localScale = new Vector3(0.9f, shovel.bodyHeight / 2f + 0.1f, 0.9f) * (1f + Mathf.Sin(Time.time * 7f) * 0.04f);
        }
    }
}
