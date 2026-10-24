using UnityEngine;
using TMPro;
using Friendslop.Common;

namespace Friendslop.UI
{
    // The podium's set, all primitives built in code: metal gold / silver / bronze steps with their
    // place on the front, a round stage with a red carpet, a pleated red curtain under a gold-trimmed
    // valance, a marquee of chasing bulbs, bunting, two pillars, spotlights on the steps, confetti
    // falling the whole time and gold sparkles around the winner. Everything is on the preview layer,
    // so only the podium camera sees it; animations run on unscaled time (they keep going while paused).
    public partial class PodiumScreen
    {
        static readonly Color CurtainRed = new Color(0.55f, 0.06f, 0.1f);
        static readonly Color Gold = new Color(1f, 0.78f, 0.25f);
        static readonly Color[] Festive =
        {
            new Color(1f, 0.3f, 0.35f), new Color(1f, 0.8f, 0.2f), new Color(0.3f, 0.75f, 1f),
            new Color(0.45f, 0.9f, 0.4f), new Color(0.85f, 0.45f, 1f), new Color(1f, 0.55f, 0.2f),
        };

        private Renderer[] bulbs;
        private Material bulbOn, bulbOff;
        private int bulbPhase = -1;

        private void BuildScenery(int layer)
        {
            var root = new GameObject("Scenery").transform;
            root.SetParent(transform, false);

            BuildSteps(root);
            BuildStageFloor(root);
            BuildCurtain(root);
            BuildMarquee(root);
            BuildBunting(root, -1);
            BuildBunting(root, 1);
            foreach (float side in new[] { -1f, 1f }) BuildPillar(root, side * 5.4f);
            BuildSpotlights(layer);
            BuildConfetti(root);
            BuildWinnerSparkles(root);

            foreach (var t in root.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = layer;
        }

        private static GameObject Part(Transform parent, PrimitiveType type, Color color, Vector3 pos, Vector3 scale,
            ProceduralPrimitives.Look look = ProceduralPrimitives.Look.Plain, Vector3 euler = default) =>
            ProceduralPrimitives.Part(parent, type, color, look, pos, euler, scale);

        // Each step: a dark plinth, the metal body, a lighter cap, and a dark plate with its place
        private void BuildSteps(Transform root)
        {
            for (int place = 0; place < Places; place++)
            {
                float x = StepX[place], h = StepHeight[place];
                Color metal = StepColor[place];
                Part(root, PrimitiveType.Cube, Color.Lerp(metal, Color.black, 0.6f), new Vector3(x, 0.06f, 0f), new Vector3(2.15f, 0.12f, 2.15f));
                Part(root, PrimitiveType.Cube, metal, new Vector3(x, h / 2f, 0f), new Vector3(2f, h, 2f), ProceduralPrimitives.Look.Metal);
                Part(root, PrimitiveType.Cube, Color.Lerp(metal, Color.white, 0.35f), new Vector3(x, h - 0.04f, 0f), new Vector3(2.1f, 0.08f, 2.1f), ProceduralPrimitives.Look.Metal);

                float plateH = Mathf.Min(0.55f, h * 0.55f);
                float plateY = 0.12f + (h - 0.12f) * 0.5f;
                Part(root, PrimitiveType.Cube, new Color(0.08f, 0.06f, 0.1f), new Vector3(x, plateY, -1.005f), new Vector3(1.3f, plateH, 0.02f));
                Part(root, PrimitiveType.Cube, Color.Lerp(metal, Color.white, 0.2f), new Vector3(x, plateY, -1.0f), new Vector3(1.38f, plateH + 0.08f, 0.01f), ProceduralPrimitives.Look.Metal);

                var label = new GameObject($"Place{place + 1}").AddComponent<TextMeshPro>();
                label.transform.SetParent(root, false);
                label.transform.localPosition = new Vector3(x, plateY, -1.03f);
                var font = Resources.Load<TMP_FontAsset>("Fonts & Materials/Bangers SDF");
                if (font != null) label.font = font;
                label.text = PlaceName[place];
                label.fontSize = place == 0 ? 5f : 4f;
                label.alignment = TextAlignmentOptions.Center;
                label.textWrappingMode = TextWrappingModes.NoWrap;
                label.color = Color.Lerp(metal, Color.white, 0.3f);
                label.rectTransform.sizeDelta = new Vector2(1.3f, plateH);
            }
        }

        // A round stage with a gold rim, and a red carpet running from the winner's step to the camera
        private void BuildStageFloor(Transform root)
        {
            Part(root, PrimitiveType.Cube, new Color(0.08f, 0.06f, 0.12f), new Vector3(0f, -0.3f, 2f), new Vector3(40f, 0.1f, 30f));
            Part(root, PrimitiveType.Cylinder, Gold, new Vector3(0f, -0.13f, 0.5f), new Vector3(11.4f, 0.1f, 8.4f), ProceduralPrimitives.Look.Metal);
            Part(root, PrimitiveType.Cylinder, new Color(0.2f, 0.12f, 0.3f), new Vector3(0f, -0.1f, 0.5f), new Vector3(11f, 0.1f, 8f));
            Part(root, PrimitiveType.Cube, new Color(0.7f, 0.08f, 0.12f), new Vector3(0f, 0.005f, -3.4f), new Vector3(1.6f, 0.02f, 4.8f));
            foreach (float side in new[] { -0.82f, 0.82f })
                Part(root, PrimitiveType.Cube, Gold, new Vector3(side, 0.01f, -3.4f), new Vector3(0.06f, 0.025f, 4.8f), ProceduralPrimitives.Look.Metal);
        }

        // Pleated red curtain (a row of tall cylinders in two shades) under a valance with gold trim and tassels
        private void BuildCurtain(Transform root)
        {
            const float z = 4f, height = 10f;
            int folds = 34;
            for (int i = 0; i < folds; i++)
            {
                float x = Mathf.Lerp(-9f, 9f, i / (float)(folds - 1));
                Color shade = i % 2 == 0 ? CurtainRed : Color.Lerp(CurtainRed, Color.black, 0.3f);
                Part(root, PrimitiveType.Cylinder, shade, new Vector3(x, height / 2f - 0.3f, z + (i % 2) * 0.15f), new Vector3(0.62f, height / 2f, 0.4f));
            }
            Part(root, PrimitiveType.Cube, Color.Lerp(CurtainRed, Color.black, 0.15f), new Vector3(0f, 5.2f, z - 0.4f), new Vector3(19f, 1.2f, 0.3f));
            Part(root, PrimitiveType.Cube, Gold, new Vector3(0f, 4.6f, z - 0.56f), new Vector3(19f, 0.08f, 0.04f), ProceduralPrimitives.Look.Metal);
            for (int i = 0; i < 25; i++)
            {
                float x = Mathf.Lerp(-9f, 9f, i / 24f);
                Part(root, PrimitiveType.Sphere, Gold, new Vector3(x, 4.48f, z - 0.58f), Vector3.one * 0.14f, ProceduralPrimitives.Look.Metal);
            }
        }

        // An arch of bulbs behind the podium; AnimateScenery makes them chase
        private void BuildMarquee(Transform root)
        {
            bulbOn = ProceduralPrimitives.Mat(new Color(1f, 0.9f, 0.55f), ProceduralPrimitives.Look.Glow);
            bulbOff = ProceduralPrimitives.Mat(new Color(0.35f, 0.28f, 0.15f));
            const int count = 29;
            bulbs = new Renderer[count];
            var center = new Vector3(0f, 0.4f, 3.3f);
            for (int i = 0; i < count; i++)
            {
                float a = Mathf.Lerp(Mathf.PI * 0.95f, Mathf.PI * 0.05f, i / (float)(count - 1));
                var pos = center + new Vector3(Mathf.Cos(a) * 4.6f, Mathf.Sin(a) * 3.6f, 0f);
                bulbs[i] = Part(root, PrimitiveType.Sphere, Color.white, pos, Vector3.one * 0.2f).GetComponent<Renderer>();
            }
            // A gold band the bulbs sit on
            for (int i = 0; i < 40; i++)
            {
                float a0 = Mathf.Lerp(Mathf.PI * 0.95f, Mathf.PI * 0.05f, i / 40f), a1 = Mathf.Lerp(Mathf.PI * 0.95f, Mathf.PI * 0.05f, (i + 1) / 40f);
                var p0 = center + new Vector3(Mathf.Cos(a0) * 4.6f, Mathf.Sin(a0) * 3.6f, 0.12f);
                var p1 = center + new Vector3(Mathf.Cos(a1) * 4.6f, Mathf.Sin(a1) * 3.6f, 0.12f);
                var seg = Part(root, PrimitiveType.Cube, Gold, (p0 + p1) / 2f, new Vector3(Vector3.Distance(p0, p1) + 0.02f, 0.16f, 0.06f), ProceduralPrimitives.Look.Metal);
                seg.transform.localRotation = Quaternion.FromToRotation(Vector3.right, p1 - p0);
            }
        }

        // A string of little diamond flags sagging from the top corner toward the middle
        private void BuildBunting(Transform root, int side)
        {
            var from = new Vector3(side * 6.5f, 4.6f, 2.4f);
            var to = new Vector3(side * 0.3f, 4.2f, 2.4f);
            const int flags = 11;
            for (int i = 0; i < flags; i++)
            {
                float t = (i + 0.5f) / flags;
                var pos = Vector3.Lerp(from, to, t) + Vector3.down * Mathf.Sin(t * Mathf.PI) * 0.6f;
                Part(root, PrimitiveType.Cube, Festive[(i + (side > 0 ? 3 : 0)) % Festive.Length], pos + Vector3.down * 0.17f,
                    new Vector3(0.3f, 0.3f, 0.02f), euler: new Vector3(0f, 0f, 45f));
            }
            for (int i = 0; i < 12; i++)
            {
                float t0 = i / 12f, t1 = (i + 1) / 12f;
                var p0 = Vector3.Lerp(from, to, t0) + Vector3.down * Mathf.Sin(t0 * Mathf.PI) * 0.6f;
                var p1 = Vector3.Lerp(from, to, t1) + Vector3.down * Mathf.Sin(t1 * Mathf.PI) * 0.6f;
                var cord = Part(root, PrimitiveType.Cube, new Color(0.9f, 0.88f, 0.8f), (p0 + p1) / 2f, new Vector3(Vector3.Distance(p0, p1), 0.02f, 0.02f));
                cord.transform.localRotation = Quaternion.FromToRotation(Vector3.right, p1 - p0);
            }
        }

        private void BuildPillar(Transform root, float x)
        {
            Part(root, PrimitiveType.Cube, new Color(0.85f, 0.82f, 0.75f), new Vector3(x, 0.15f, 2f), new Vector3(1f, 0.3f, 1f));
            Part(root, PrimitiveType.Cylinder, new Color(0.92f, 0.9f, 0.84f), new Vector3(x, 2.4f, 2f), new Vector3(0.65f, 2.1f, 0.65f));
            Part(root, PrimitiveType.Cube, Gold, new Vector3(x, 4.6f, 2f), new Vector3(1f, 0.25f, 1f), ProceduralPrimitives.Look.Metal);
            Part(root, PrimitiveType.Sphere, Gold, new Vector3(x, 5.0f, 2f), Vector3.one * 0.5f, ProceduralPrimitives.Look.Metal);
        }

        // A warm spotlight on each step (the winner's brightest), plus a cool rim light from behind
        private void BuildSpotlights(int layer)
        {
            for (int place = 0; place < Places; place++)
            {
                var spot = new GameObject($"Spot{place + 1}").AddComponent<Light>();
                spot.transform.SetParent(transform, false);
                spot.transform.localPosition = new Vector3(StepX[place] * 0.6f, 6.5f, -3f);
                spot.transform.LookAt(transform.position + new Vector3(StepX[place], StepHeight[place] + 0.6f, 0f));
                spot.type = LightType.Spot;
                spot.spotAngle = 28f;
                spot.range = 14f;
                spot.intensity = place == 0 ? 3.2f : 2.2f;
                spot.color = place == 0 ? new Color(1f, 0.92f, 0.7f) : new Color(1f, 0.95f, 0.88f);
                spot.cullingMask = 1 << layer;
                spot.shadows = LightShadows.None;
                spot.renderMode = LightRenderMode.ForcePixel;
            }
            var rim = new GameObject("RimLight").AddComponent<Light>();
            rim.transform.SetParent(transform, false);
            rim.transform.localRotation = Quaternion.Euler(25f, 180f, 0f);
            rim.type = LightType.Directional;
            rim.intensity = 0.35f;
            rim.color = new Color(0.55f, 0.65f, 1f);
            rim.cullingMask = 1 << layer;
            rim.shadows = LightShadows.None;
        }

        // Paper confetti drifting down over the whole stage, tumbling as it falls
        private void BuildConfetti(Transform root)
        {
            var go = new GameObject("Confetti");
            go.transform.SetParent(root, false);
            go.transform.localPosition = new Vector3(0f, 6.5f, 0f);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = ps.main;
            main.loop = true;
            main.useUnscaledTime = true;
            main.prewarm = true; // already falling when the podium appears
            main.startLifetime = 7f;
            main.startSpeed = 0f;
            main.startSize3D = true;
            main.startSizeX = new ParticleSystem.MinMaxCurve(0.07f, 0.12f);
            main.startSizeY = new ParticleSystem.MinMaxCurve(0.04f, 0.07f);
            main.startSizeZ = 1f;
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.gravityModifier = 0.06f;
            main.maxParticles = 600;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            var colors = new Gradient();
            var keys = new GradientColorKey[Festive.Length]; // (a gradient holds up to 8 keys)
            for (int i = 0; i < keys.Length; i++) keys[i] = new GradientColorKey(Festive[i], i / (float)(keys.Length - 1));
            colors.SetKeys(keys, new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 1f) });
            main.startColor = new ParticleSystem.MinMaxGradient(colors) { mode = ParticleSystemGradientMode.RandomColor };

            var emission = ps.emission;
            emission.rateOverTime = 70f;
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(12f, 0.1f, 5f);

            // Side-to-side flutter and a spin
            var velocity = ps.velocityOverLifetime;
            velocity.enabled = true;
            velocity.space = ParticleSystemSimulationSpace.Local;
            velocity.x = new ParticleSystem.MinMaxCurve(-0.35f, 0.35f);
            velocity.y = new ParticleSystem.MinMaxCurve(-0.25f, -0.1f);
            velocity.z = new ParticleSystem.MinMaxCurve(-0.1f, 0.1f);
            var spin = ps.rotationOverLifetime;
            spin.enabled = true;
            spin.z = new ParticleSystem.MinMaxCurve(-4f, 4f);

            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = new Material(Shader.Find("Sprites/Default")) { mainTexture = Texture2D.whiteTexture };
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            ps.Play();
        }

        // Gold glitter rising around the top step
        private void BuildWinnerSparkles(Transform root)
        {
            var ps = ProceduralPrimitives.Particles(root, new Vector3(StepX[0], StepHeight[0] + 0.8f, 0f), new ProceduralPrimitives.ParticleSettings
            {
                colorA = new Color(1f, 0.95f, 0.6f), colorB = new Color(1f, 0.75f, 0.2f),
                rate = 18f, lifetime = 1.4f, speed = 0.4f, size = 0.09f, radius = 0.9f, gravity = -0.05f,
            });
            var main = ps.main;
            main.useUnscaledTime = true;
        }

#if UNITY_EDITOR
        // Editor only (PodiumPortrait): the set with three sample cats posed on it, particles run
        // forward a few seconds; returns the podium camera to render with
        public UnityEngine.Camera BuildForPreview(Game.PlayerEntry[] sample)
        {
            BuildStage();
            ranking.Clear();
            ranking.AddRange(sample);
            for (int place = 0; place < Places && place < sample.Length; place++)
            {
                SetCat(place, sample[place], place == 0 && HasWinner);
                cats[place].transform.localPosition = new Vector3(StepX[place], StepHeight[place], 0f);
                cats[place].transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            }
            AnimateScenery();
            foreach (var ps in GetComponentsInChildren<ParticleSystem>()) ps.Simulate(4f, true, true);
            return cam;
        }
#endif

        // The marquee bulbs chase: every third one lit, stepping along a few times a second
        private void AnimateScenery()
        {
            if (bulbs == null) return;
            int phase = Mathf.FloorToInt(Time.unscaledTime * 6f) % 3;
            if (phase == bulbPhase) return;
            bulbPhase = phase;
            for (int i = 0; i < bulbs.Length; i++)
                if (bulbs[i] != null) bulbs[i].sharedMaterial = i % 3 == phase ? bulbOn : bulbOff;
        }
    }
}
