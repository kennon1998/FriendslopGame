using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace Friendslop.UI
{
    // Main menu scenery: a look-only copy of the arena (stacked floors with a few holes dug out,
    // lava underneath) that the camera slowly circles, plus Ollie idling in the bottom-right
    // corner of the screen. Nothing here is networked or has colliders.
    public class MenuBackdrop : MonoBehaviour
    {
        [Header("Arena")]
        public int gridSize = 20;
        public int floors = 3;
        public float floorGap = 5f;
        [Range(0f, 0.5f)] public float topFloorHoles = 0.12f;
        [Range(0f, 0.5f)] public float lowerFloorHoles = 0.05f;
        public string textureFolder = "BlockTextures";
        public Color skyColor = new Color(0.2f, 0.6f, 0.9f); // matches the arena scene

        [Header("Camera orbit")]
        public float orbitRadius = 24f;
        public float orbitHeight = 9f;
        public float orbitDegreesPerSecond = 5f;
        public Vector3 lookAt = new Vector3(0f, -3f, 0f);
        public float fieldOfView = 50f;

        [Header("Ollie (bottom-right corner)")]
        public float dogHeight = 1.1f;
        [Tooltip("How far in front of the camera he stands")]
        public float dogDistance = 3.2f;
        [Tooltip("Extra turn toward the middle of the screen")]
        public float dogTurn = 30f;
        public float happyEverySeconds = 12f;

        private Transform cam;
        private float angle = 20f;
        private Material lavaMaterial;
        private Animator dogAnimator;
        private ShopAssets shopAssets;
        private float nextHappyAt;

        private void Start()
        {
            var camera = UnityEngine.Camera.main;
            if (camera == null)
            {
                camera = new GameObject("Main Camera") { tag = "MainCamera" }.AddComponent<UnityEngine.Camera>();
                camera.gameObject.AddComponent<AudioListener>();
            }
            cam = camera.transform;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = skyColor;
            camera.fieldOfView = fieldOfView;
            camera.nearClipPlane = 0.1f;

            BuildArena();
            BuildLava();
            UpdateOrbit();
            SpawnOllie();
            nextHappyAt = Time.time + happyEverySeconds;
        }

        private void Update()
        {
            angle += orbitDegreesPerSecond * Time.deltaTime;
            UpdateOrbit();
            if (lavaMaterial != null)
            {
                float t = Time.time * 0.04f;
                lavaMaterial.mainTextureOffset = new Vector2(t, t * 0.6f);
            }

            // Now and then Ollie gets excited, then settles back down
            if (dogAnimator != null && shopAssets != null && Time.time >= nextHappyAt && !string.IsNullOrEmpty(shopAssets.dogHappyState))
            {
                nextHappyAt = Time.time + happyEverySeconds * Random.Range(0.8f, 1.3f);
                dogAnimator.CrossFadeInFixedTime(shopAssets.dogHappyState, 0.2f);
                StartCoroutine(BackToIdle());
            }
        }

        private void UpdateOrbit()
        {
            if (cam == null) return;
            float rad = angle * Mathf.Deg2Rad;
            cam.position = new Vector3(Mathf.Sin(rad) * orbitRadius, orbitHeight, Mathf.Cos(rad) * orbitRadius);
            cam.LookAt(lookAt);
        }

        // ===================== Arena =====================

        private void BuildArena()
        {
            var root = new GameObject("MenuArena");
            var materials = LoadBlockMaterials(out var darkMaterials);
            var rng = new System.Random(1234); // same holes every time
            float start = -gridSize / 2f + 0.5f;

            for (int floor = 0; floor < floors; floor++)
            {
                float holes = floor == 0 ? topFloorHoles : lowerFloorHoles;
                for (int x = 0; x < gridSize; x++)
                for (int z = 0; z < gridSize; z++)
                {
                    // A dug trench across the top floor, plus scattered holes
                    bool trench = floor == 0 && z == gridSize / 2 && x > 3 && x < gridSize - 5;
                    if (trench || rng.NextDouble() < holes) continue;

                    var block = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    Destroy(block.GetComponent<Collider>());
                    block.transform.SetParent(root.transform, false);
                    block.transform.localPosition = new Vector3(start + x, -floor * floorGap, start + z);
                    block.transform.localScale = new Vector3(0.98f, 1f, 0.98f);
                    if (materials.Length > 0)
                    {
                        int index = floor % materials.Length;
                        block.GetComponent<Renderer>().sharedMaterial = ((x + z) & 1) == 0 ? materials[index] : darkMaterials[index];
                    }
                }
            }
            StaticBatchingUtility.Combine(root); // ~1100 cubes drawn in a handful of batches
        }

        private Material[] LoadBlockMaterials(out Material[] dark)
        {
            var albedos = new List<Texture2D>();
            foreach (var tex in Resources.LoadAll<Texture2D>(textureFolder))
                if (tex.name.EndsWith("_albedo")) albedos.Add(tex);
            albedos.Sort((a, b) => string.CompareOrdinal(a.name, b.name));

            var template = Resources.Load<Material>("Materials/BlockTemplate");
            var result = new Material[albedos.Count];
            dark = new Material[albedos.Count];
            for (int i = 0; i < albedos.Count; i++)
            {
                var mat = template != null ? new Material(template) : new Material(Shader.Find("Standard"));
                mat.mainTexture = albedos[i];
                mat.color = Color.white;
                mat.SetFloat("_Glossiness", 0.1f);
                string prefix = albedos[i].name.Substring(0, albedos[i].name.Length - "_albedo".Length);
                var normal = Resources.Load<Texture2D>($"{textureFolder}/{prefix}_normal");
                if (normal != null)
                {
                    mat.SetTexture("_BumpMap", normal);
                    mat.EnableKeyword("_NORMALMAP");
                }
                result[i] = mat;
                dark[i] = new Material(mat) { color = new Color(0.88f, 0.88f, 0.88f) };
            }
            return result;
        }

        private void BuildLava()
        {
            float y = -(floors - 1) * floorGap - 3f;
            var lava = GameObject.CreatePrimitive(PrimitiveType.Quad);
            lava.name = "MenuLava";
            Destroy(lava.GetComponent<Collider>());
            lava.transform.position = new Vector3(0f, y, 0f);
            lava.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            lava.transform.localScale = new Vector3(gridSize + 6f, gridSize + 6f, 1f);

            var texture = Game.ArenaManager.CreateLavaTexture(256);
            var glowTemplate = Resources.Load<Material>("Materials/GlowTemplate");
            lavaMaterial = glowTemplate != null ? new Material(glowTemplate) : new Material(Shader.Find("Standard"));
            lavaMaterial.color = Color.white;
            lavaMaterial.mainTexture = texture;
            lavaMaterial.mainTextureScale = new Vector2((gridSize + 6f) / 10f, (gridSize + 6f) / 10f);
            lavaMaterial.EnableKeyword("_EMISSION");
            lavaMaterial.SetTexture("_EmissionMap", texture);
            lavaMaterial.SetColor("_EmissionColor", Color.white * 1.4f);
            var r = lava.GetComponent<Renderer>();
            r.sharedMaterial = lavaMaterial;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            var glow = new GameObject("LavaGlow").AddComponent<Light>();
            glow.transform.position = new Vector3(0f, y + 1.5f, 0f);
            glow.type = LightType.Point;
            glow.color = new Color(1f, 0.4f, 0.1f);
            glow.intensity = 2f;
            glow.range = 16f;
        }

        // ===================== Ollie =====================

        private void SpawnOllie()
        {
            shopAssets = ShopAssets.Load();
            if (shopAssets == null || shopAssets.dog == null || cam == null) return;
            var dog = shopAssets.SpawnDog(cam, out dogAnimator).transform;
            dog.localRotation = Quaternion.Euler(0f, dogTurn, 0f) * dog.localRotation;
            StartCoroutine(FitOllie(dog));
        }

        // Next frame (skinned meshes need a frame for real bounds): size him and tuck him into the corner
        private IEnumerator FitOllie(Transform dog)
        {
            yield return null;
            if (dog == null) yield break;
            var b = ShopAssets.WorldBounds(dog);
            if (b.size.y > 0.01f) dog.localScale *= dogHeight / b.size.y;
            b = ShopAssets.WorldBounds(dog);

            var camera = cam.GetComponent<UnityEngine.Camera>();
            float halfH = dogDistance * Mathf.Tan(camera.fieldOfView * 0.5f * Mathf.Deg2Rad);
            float halfW = halfH * camera.aspect;
            float halfWidth = Mathf.Max(b.extents.x, b.extents.z);
            var target = new Vector3(halfW - halfWidth - 0.15f, -halfH + dogHeight / 2f + 0.06f, dogDistance);
            dog.localPosition += target - cam.InverseTransformPoint(b.center);
        }

        private IEnumerator BackToIdle()
        {
            yield return new WaitForSeconds(2.2f);
            if (dogAnimator != null && !string.IsNullOrEmpty(shopAssets.dogIdleState))
                dogAnimator.CrossFadeInFixedTime(shopAssets.dogIdleState, 0.3f);
        }
    }
}
