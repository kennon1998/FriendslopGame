using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using TMPro;
using Friendslop.Game;
using Friendslop.Player;

namespace Friendslop.UI
{
    // The 3D shop: a small cafe built from the Mnostva props, high above the arena, with Barkley
    // (the RSG German Shepherd) behind the counter and your offers spinning on pedestals in front
    // of him. Local scenery on every peer; ShopUI drives it and FirstPersonCamera hands it the
    // camera while it's showing. Purely visual: buying still goes through UpgradeSystem.
    public class ShopStage : MonoBehaviour
    {
        public static ShopStage Current { get; private set; }
        public static bool Active => Current != null && Current.showing;

        [Tooltip("Where the shop room is built (far from the arena, so nothing in it is ever seen)")]
        public Vector3 origin = new Vector3(0f, 400f, 0f);
        // Framed so a 4.2m Barkley's head fits above the counter while the offers stay above the cards
        public float fieldOfView = 55f;
        public Vector3 cameraOffset = new Vector3(0f, 2.5f, -4f);
        public Vector3 lookAtOffset = new Vector3(0f, 2.06f, 1.0f);

        private ShopAssets assets;
        private bool assetsChecked;
        private Transform room;
        private bool showing;

        private Transform dog;
        private Animator dogAnimator;
        private float dogBaseY, happyAt = -100f;
        private Vector3 dogHead = new Vector3(0f, 2f, 1.6f); // room space, measured once he's sized
        private float counterTop = 1f, counterZ = 0.65f, counterHalfWidth = 1f;

        private class Display
        {
            public Transform root, spin, model;
            public int itemIndex;
            public float popAt = -100f;
            public bool available = true;
        }
        private readonly List<Display> displays = new();
        private int hovered = -1;

        public static ShopStage Ensure()
        {
            if (Current == null) Current = new GameObject("ShopStage").AddComponent<ShopStage>();
            return Current;
        }

        private void OnDestroy()
        {
            if (Current == this) Current = null;
            if (room != null) Destroy(room.gameObject);
        }

        public bool Available
        {
            get
            {
                if (!assetsChecked)
                {
                    assetsChecked = true;
                    assets = ShopAssets.Load();
                    if (assets == null || !assets.HasShop)
                        Debug.Log("[Friendslop] 3D shop assets not set up (Friendslop > Rebuild Shop Assets); using the 2D shop");
                }
                return assets != null && assets.HasShop;
            }
        }

        public void Show(int[] offers)
        {
            if (!Available) return;
            if (room == null) Build();
            room.gameObject.SetActive(true);
            showing = true;
            SetOffers(offers);
            if (dogAnimator != null && !string.IsNullOrEmpty(assets.dogIdleState)) dogAnimator.Play(assets.dogIdleState, 0, Random.value);
        }

        public void Hide()
        {
            showing = false;
            if (room != null) room.gameObject.SetActive(false);
        }

        // ===================== Camera =====================

        public void ApplyCamera(Transform cam, UnityEngine.Camera camera)
        {
            float t = Time.unscaledTime;
            Vector3 sway = new Vector3(Mathf.Sin(t * 0.4f) * 0.05f, Mathf.Sin(t * 0.6f) * 0.02f, 0f);
            Vector3 pos = origin + cameraOffset + sway;
            cam.SetPositionAndRotation(pos, Quaternion.LookRotation(origin + lookAtOffset - pos, Vector3.up));
            if (camera != null) camera.fieldOfView = fieldOfView;
        }

        // Where Barkley's speech bubble points, in screen pixels (GUI coordinates), or null
        public Vector2? DogHeadOnScreen()
        {
            var cam = UnityEngine.Camera.main;
            if (dog == null || cam == null) return null;
            var sp = cam.WorldToScreenPoint(origin + dogHead + Vector3.up * (dog.localPosition.y - dogBaseY));
            if (sp.z < 0f) return null;
            return new Vector2(sp.x, Screen.height - sp.y);
        }

        // ===================== Offers on the counter =====================

        public void SetOffers(int[] offers)
        {
            foreach (var d in displays) if (d.root != null) Destroy(d.root.gameObject);
            displays.Clear();
            var upgrades = UpgradeSystem.Instance;
            if (room == null || upgrades == null || offers == null) return;

            float usable = Mathf.Min(1.5f, counterHalfWidth * 2f - 0.6f);
            for (int i = 0; i < offers.Length; i++)
            {
                if (offers[i] < 0 || offers[i] >= upgrades.shopItems.Count) continue;
                var item = upgrades.shopItems[offers[i]];
                float x = offers.Length == 1 ? 0f : Mathf.Lerp(-usable / 2f, usable / 2f, i / (float)(offers.Length - 1));
                displays.Add(MakeDisplay(item, new Vector3(x, counterTop, counterZ - 0.1f)));
                displays[displays.Count - 1].itemIndex = offers[i];
            }
        }

        private Display MakeDisplay(SpleefUpgrade item, Vector3 local)
        {
            var color = UpgradeModels.CategoryColor(item.category);
            var root = new GameObject($"Offer_{item.type}").transform;
            root.SetParent(room, false);
            root.localPosition = local;

            // A little lit pedestal in the item's category color
            UpgradeFx.Part(root, PrimitiveType.Cylinder, new Color(0.25f, 0.18f, 0.12f), UpgradeFx.Look.Plain, new Vector3(0f, 0.03f, 0f), Vector3.zero, new Vector3(0.26f, 0.03f, 0.26f), shadows: true);
            UpgradeFx.Part(root, PrimitiveType.Cylinder, color, UpgradeFx.Look.Glow, new Vector3(0f, 0.065f, 0f), Vector3.zero, new Vector3(0.22f, 0.006f, 0.22f));
            var glow = root.gameObject.AddComponent<Light>();
            glow.type = LightType.Point;
            glow.color = color;
            glow.range = 0.9f;
            glow.intensity = 1.5f;
            glow.shadows = LightShadows.None;

            var spin = new GameObject("Spin").transform;
            spin.SetParent(root, false);
            spin.localPosition = new Vector3(0f, 0.3f, 0f);
            var model = UpgradeModels.Build(item.type).transform;
            model.SetParent(spin, false);
            model.localScale = Vector3.one * 1.1f;
            foreach (var r in model.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = ShadowCastingMode.On;

            return new Display { root = root, spin = spin, model = model };
        }

        public void SetHovered(int slot) => hovered = slot;

        // Greys out what you can't buy right now, so the counter matches the cards
        public void SetAvailable(int slot, bool available)
        {
            if (slot < 0 || slot >= displays.Count) return;
            displays[slot].available = available;
        }

        // A purchase: that item hops in a shower of confetti and Barkley gets excited
        public void Celebrate(int itemIndex)
        {
            happyAt = Time.unscaledTime;
            foreach (var d in displays)
            {
                if (d.itemIndex != itemIndex || d.root == null) continue;
                d.popAt = Time.unscaledTime;
                UpgradeFx.Burst(d.spin.position, new Color(1f, 0.85f, 0.2f), new Color(0.4f, 0.8f, 1f), 40, 2.6f, 0.07f, 0.8f);
                UpgradeFx.Burst(d.spin.position, new Color(1f, 0.4f, 0.6f), new Color(0.5f, 1f, 0.5f), 25, 2f, 0.06f, 0.8f);
            }
            if (dogAnimator != null && !string.IsNullOrEmpty(assets.dogHappyState))
            {
                dogAnimator.CrossFadeInFixedTime(assets.dogHappyState, 0.15f);
                StopCoroutine(nameof(BackToIdle));
                StartCoroutine(nameof(BackToIdle));
            }
        }

        private IEnumerator BackToIdle()
        {
            yield return new WaitForSecondsRealtime(2.2f);
            if (dogAnimator != null && !string.IsNullOrEmpty(assets.dogIdleState))
                dogAnimator.CrossFadeInFixedTime(assets.dogIdleState, 0.3f);
        }

        private void Update()
        {
            if (!showing) return;
            float now = Time.unscaledTime;
            for (int i = 0; i < displays.Count; i++)
            {
                var d = displays[i];
                if (d.spin == null) continue;
                bool hot = i == hovered;
                float pop = now - d.popAt;
                float hop = pop < 0.5f ? Mathf.Sin(pop / 0.5f * Mathf.PI) * 0.25f : 0f;
                d.spin.localPosition = new Vector3(0f, 0.3f + Mathf.Sin(now * 2f + i) * 0.025f + (hot ? 0.06f : 0f) + hop, 0f);
                d.spin.Rotate(0f, (hot ? 160f : 50f) * Time.unscaledDeltaTime + (pop < 0.5f ? 720f * Time.unscaledDeltaTime : 0f), 0f, Space.World);
                float scale = (hot ? 1.25f : 1f) * (d.available ? 1f : 0.75f);
                d.spin.localScale = Vector3.Lerp(d.spin.localScale, Vector3.one * scale, 1f - Mathf.Exp(-12f * Time.unscaledDeltaTime));
            }

            // Barkley bounces when happy
            if (dog != null)
            {
                float happy = now - happyAt;
                float bounce = happy < 0.4f ? Mathf.Sin(happy / 0.4f * Mathf.PI) * 0.12f : 0f;
                var p = dog.localPosition;
                dog.localPosition = new Vector3(p.x, dogBaseY + bounce, p.z);
            }
        }

        // ===================== Building the room =====================

        private void Build()
        {
            room = new GameObject("ShopRoom").transform;
            room.position = origin;

            // Walls, floor and the back of the shop come later (BuildBackOfRoom, from FitDog),
            // once Barkley is sized, so the back wall always sits behind his tail

            // Counter: the two cafe cabinets side by side
            var left = Prop(assets.counterLeft, Vector3.zero, assets.propYaw);
            var right = Prop(assets.counterRight, Vector3.zero, assets.propYaw);
            float wl = left != null ? WorldBounds(left).size.x : 1f;
            float wr = right != null ? WorldBounds(right).size.x : 1f;
            float total = wl + wr;
            if (left != null) MoveBottomTo(left, new Vector3(-total / 2f + wl / 2f, 0f, counterZ));
            if (right != null) MoveBottomTo(right, new Vector3(total / 2f - wr / 2f, 0f, counterZ));
            counterHalfWidth = total / 2f;
            counterTop = Mathf.Max(left != null ? WorldBounds(left).max.y : origin.y + 1f,
                                   right != null ? WorldBounds(right).max.y : origin.y + 1f) - origin.y;

            // On and around the counter
            Prop(assets.register, new Vector3(counterHalfWidth - 0.3f, counterTop, counterZ), assets.propYaw);
            Prop(assets.cookieStand, new Vector3(-counterHalfWidth + 0.25f, counterTop, counterZ), assets.propYaw);

            Prop(assets.plant, new Vector3(-3.6f, 0f, 1.4f), assets.propYaw);
            Prop(assets.plant, new Vector3(3.6f, 0f, 1.4f), assets.propYaw + 90f);
            Prop(assets.carpet, new Vector3(0f, 0f, -1.1f), assets.propYaw);
            Prop(assets.chair, new Vector3(-3.1f, 0f, -0.8f), assets.propYaw + 35f);
            Prop(assets.chair, new Vector3(3.1f, 0f, -0.8f), assets.propYaw - 35f);

            BuildLights();
            BuildDog();
            room.gameObject.SetActive(false);
        }

        // Back wall's z (room space) when Barkley fits in front of it; the room only ever gets deeper
        const float MinBackZ = 3.55f;
        [Tooltip("Gap between Barkley's tail (at its farthest, mid-animation) and the back wall")]
        public float dogClearanceFromWall = 0.7f;

        // Walls, floor, ceiling and everything along the back wall
        private void BuildBackOfRoom(float backZ)
        {
            BuildShell(backZ);

            // Back of the shop: table with the coffee machine, a shelf full of stuff, wall decor
            var table = Prop(assets.table, new Vector3(-2.3f, 0f, backZ - 0.85f), assets.propYaw);
            if (table != null)
            {
                float tableTop = WorldBounds(table).max.y - origin.y;
                Prop(assets.coffeeMachine, new Vector3(-2.3f, tableTop, backZ - 0.8f), assets.propYaw);
                Prop(assets.cupStand, new Vector3(-1.8f, tableTop, backZ - 0.95f), assets.propYaw);
            }
            var shelf = Prop(assets.floorShelf, new Vector3(2.4f, 0f, backZ - 0.35f), assets.propYaw);
            if (shelf != null) DressShelf(shelf);
            Prop(assets.wallShelf, new Vector3(-2.3f, 1.55f, backZ - 0.13f), assets.propYaw);
            Prop(assets.menuBoard, new Vector3(0f, 2.15f, backZ - 0.13f), assets.propYaw);
            Prop(assets.wallSign, new Vector3(1.4f, 2.4f, backZ - 0.13f), assets.propYaw);
            BuildSign(backZ);

            // A deeper room gets a lamp at the back so it isn't a dark cave behind him
            if (backZ > MinBackZ + 0.5f)
            {
                var back = new GameObject("BackLamp").AddComponent<Light>();
                back.transform.SetParent(room, false);
                back.transform.localPosition = new Vector3(0f, RoomHeight - 0.6f, backZ - 1.2f);
                back.type = LightType.Point;
                back.color = new Color(1f, 0.85f, 0.65f);
                back.range = backZ;
                back.intensity = 1.2f;
                back.shadows = LightShadows.None;
            }
        }

        private void BuildShell(float backZ)
        {
            var floorColor = new Color(0.58f, 0.4f, 0.25f);
            var wallColor = new Color(0.93f, 0.82f, 0.66f);
            var trimColor = new Color(0.45f, 0.28f, 0.16f);
            // Front edge stays at z = -3.5; the floor runs a little past the back wall
            float length = backZ + 4.65f, midZ = (backZ - 2.35f) / 2f;
            Block("Floor", new Vector3(0f, -0.05f, midZ), new Vector3(9.2f, 0.1f, length), floorColor);
            // Plank lines across the floor
            for (float x = -4.4f; x <= 4.4f; x += 0.55f)
                Block("Plank", new Vector3(x, 0.002f, midZ), new Vector3(0.02f, 0.002f, length), floorColor * 0.82f);
            float h = RoomHeight;
            Block("BackWall", new Vector3(0f, h / 2f, backZ), new Vector3(9.2f, h, 0.1f), wallColor);
            Block("LeftWall", new Vector3(-4.6f, h / 2f, midZ), new Vector3(0.1f, h, length), wallColor * 0.95f);
            Block("RightWall", new Vector3(4.6f, h / 2f, midZ), new Vector3(0.1f, h, length), wallColor * 0.95f);
            Block("BackWainscot", new Vector3(0f, 0.5f, backZ - 0.06f), new Vector3(9.2f, 1f, 0.04f), trimColor);
            Block("LeftWainscot", new Vector3(-4.54f, 0.5f, midZ), new Vector3(0.04f, 1f, length), trimColor);
            Block("RightWainscot", new Vector3(4.54f, 0.5f, midZ), new Vector3(0.04f, 1f, length), trimColor);
            Block("Ceiling", new Vector3(0f, h + 0.05f, midZ), new Vector3(9.2f, 0.1f, length), new Color(0.85f, 0.75f, 0.6f));
        }

        // Tall enough for Barkley's head with some headroom
        private float RoomHeight => Mathf.Max(4f, assets.dogHeightMeters + 0.8f);

        private void Block(string name, Vector3 local, Vector3 size, Color color)
        {
            var go = UpgradeFx.Part(room, PrimitiveType.Cube, color, UpgradeFx.Look.Plain, local, Vector3.zero, size, shadows: true);
            go.name = name;
            go.GetComponent<Renderer>().receiveShadows = true;
        }

        private void BuildSign(float backZ)
        {
            var go = new GameObject("ShopSign");
            go.transform.SetParent(room, false);
            go.transform.localPosition = new Vector3(0f, RoomHeight - 0.65f, backZ - 0.1f);
            go.transform.localRotation = Quaternion.identity; // text faces -Z, toward the camera
            var text = go.AddComponent<TextMeshPro>();
            var font = Resources.Load<TMP_FontAsset>("Fonts & Materials/Bangers SDF");
            if (font != null) text.font = font;
            text.text = "BARKLEY'S DIG DEPOT";
            text.fontSize = 4.5f;
            text.alignment = TextAlignmentOptions.Center;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.color = new Color(1f, 0.8f, 0.25f);
            text.outlineWidth = 0.25f;
            text.outlineColor = new Color32(70, 35, 15, 255);
            text.rectTransform.sizeDelta = new Vector2(8f, 1.2f);
        }

        private void BuildLights()
        {
            // Warm pendant lamps over the counter and a soft fill from the door
            foreach (float x in new[] { -1.2f, 1.2f })
            {
                // Cord runs from the bulb up to the ceiling, however tall the room is
                float cordLength = RoomHeight - 3.05f;
                var cord = UpgradeFx.Part(room, PrimitiveType.Cylinder, new Color(0.15f, 0.12f, 0.1f), UpgradeFx.Look.Plain, new Vector3(x, 3.05f + cordLength / 2f, 0.9f), Vector3.zero, new Vector3(0.02f, cordLength / 2f, 0.02f));
                cord.name = "LampCord";
                UpgradeFx.Part(room, PrimitiveType.Sphere, new Color(1f, 0.85f, 0.6f), UpgradeFx.Look.Glow, new Vector3(x, 3.05f, 0.9f), Vector3.zero, Vector3.one * 0.28f).name = "LampBulb";
                var lamp = new GameObject("Lamp").AddComponent<Light>();
                lamp.transform.SetParent(room, false);
                lamp.transform.localPosition = new Vector3(x, 2.8f, 0.9f);
                lamp.type = LightType.Point;
                lamp.color = new Color(1f, 0.85f, 0.65f);
                lamp.range = 6f;
                lamp.intensity = 1.8f;
                lamp.shadows = LightShadows.Soft;
            }
            var fill = new GameObject("Fill").AddComponent<Light>();
            fill.transform.SetParent(room, false);
            fill.transform.localPosition = new Vector3(0f, 2.4f, -2.2f);
            fill.type = LightType.Point;
            fill.color = new Color(0.9f, 0.9f, 1f);
            fill.range = 7f;
            fill.intensity = 0.9f;
            fill.shadows = LightShadows.None;
        }

        private void DressShelf(Transform shelf)
        {
            if (assets.clutter == null) return;
            var b = WorldBounds(shelf);
            // Two rows of bits on the shelf's levels, spread across its width
            float[] heights = { 0.35f, 0.7f, 1.05f };
            int n = 0;
            foreach (float h in heights)
            {
                if (origin.y + h > b.max.y - 0.1f) break;
                for (int i = 0; i < 3; i++, n++)
                {
                    var prefab = assets.clutter[n % assets.clutter.Length];
                    float x = Mathf.Lerp(b.min.x + 0.15f, b.max.x - 0.15f, i / 2f) - origin.x;
                    Prop(prefab, new Vector3(x, h, b.center.z - origin.z), assets.propYaw + n * 40f);
                }
            }
        }

        private void BuildDog()
        {
            var go = Instantiate(assets.dog, room);
            go.name = "Barkley";
            foreach (var c in go.GetComponentsInChildren<Collider>()) DestroyImmediate(c);
            dog = go.transform;
            FixDogMaterials(go);

            dogAnimator = go.GetComponentInChildren<Animator>();
            if (dogAnimator == null) dogAnimator = go.AddComponent<Animator>();
            if (dogAnimator.runtimeAnimatorController == null && assets.dogAnimator != null)
                dogAnimator.runtimeAnimatorController = assets.dogAnimator;
            dogAnimator.applyRootMotion = false;
            dogAnimator.cullingMode = AnimatorCullingMode.AlwaysAnimate;

            // Face the camera: the rig's head should point at -Z. Use head/tail bones when the rig has
            // them; otherwise assume the model faces +Z like most Unity models.
            dog.localRotation = Quaternion.identity;
            var head = FindBone(dog, "head");
            var tail = FindBone(dog, "tail") ?? FindBone(dog, "pelvis") ?? FindBone(dog, "hip");
            float yaw = 180f;
            if (head != null && tail != null)
            {
                Vector3 dir = head.position - tail.position;
                dir.y = 0f;
                if (dir.sqrMagnitude > 0.0001f) yaw = Vector3.SignedAngle(dir, Vector3.back, Vector3.up);
            }
            dog.localRotation = Quaternion.Euler(0f, yaw + assets.dogYawOffset, 0f);

            // Size and place it next frame, once the skinned mesh has real bounds
            StartCoroutine(FitDog());
        }

        private IEnumerator FitDog()
        {
            yield return null;
            if (dog == null)
            {
                BuildBackOfRoom(MinBackZ);
                yield break;
            }
            var b = WorldBounds(dog);
            if (b.size.y > 0.01f) dog.localScale *= Mathf.Max(0.3f, assets.dogHeightMeters) / b.size.y;
            b = WorldBounds(dog);
            // Stands on the floor facing us, his nose just behind the counter (his tail can go
            // through the back wall; the wall hides it)
            float z = counterZ + assets.dogDistanceBehindCounter + b.extents.z;
            dog.position += origin + new Vector3(0f, 0f, z) - new Vector3(b.center.x, b.min.y, b.center.z);
            dogBaseY = dog.localPosition.y;
            b = WorldBounds(dog);
            dogHead = new Vector3(0f, b.max.y - origin.y - 0.15f, b.min.z - origin.z + 0.3f); // top front: his head

            // Push the back wall past his tail, with room for the idle animation to sway
            BuildBackOfRoom(Mathf.Max(MinBackZ, b.max.z - origin.z + dogClearanceFromWall));
        }

        // The pack only has HDRP materials (pink here); rebuild Built-in Standard ones from its textures
        private void FixDogMaterials(GameObject go)
        {
            var bodyTemplate = Resources.Load<Material>("Materials/BlockTemplate"); // Standard + normal map variant
            var glassTemplate = Resources.Load<Material>("Materials/PickupGlass");
            foreach (var r in go.GetComponentsInChildren<Renderer>())
            {
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                {
                    bool see = mats[i] != null && mats[i].name.Contains("Transparent");
                    var template = see ? glassTemplate : bodyTemplate;
                    var m = template != null ? new Material(template) : new Material(Shader.Find("Standard"));
                    m.mainTexture = assets.dogAlbedo;
                    m.color = see ? new Color(1f, 1f, 1f, 0.6f) : Color.white;
                    m.SetFloat("_Glossiness", 0.15f);
                    m.SetFloat("_Metallic", 0f);
                    if (see) m.SetColor("_EmissionColor", Color.black);
                    if (assets.dogNormal != null && !see)
                    {
                        m.SetTexture("_BumpMap", assets.dogNormal);
                        m.EnableKeyword("_NORMALMAP");
                    }
                    m.enableInstancing = false;
                    mats[i] = m;
                }
                r.sharedMaterials = mats;
                r.shadowCastingMode = ShadowCastingMode.On;
            }
        }

        // ===================== Prop helpers =====================

        // Places a prefab so the bottom center of its visible bounds sits at `local` (room space)
        private Transform Prop(GameObject prefab, Vector3 local, float yaw)
        {
            if (prefab == null) return null;
            var go = Instantiate(prefab, room);
            foreach (var c in go.GetComponentsInChildren<Collider>()) DestroyImmediate(c);
            foreach (var r in go.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = ShadowCastingMode.On;
            go.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
            go.transform.localPosition = Vector3.zero;
            MoveBottomTo(go.transform, local);
            return go.transform;
        }

        private void MoveBottomTo(Transform t, Vector3 local)
        {
            var b = WorldBounds(t);
            Vector3 target = room.TransformPoint(local);
            t.position += target - new Vector3(b.center.x, b.min.y, b.center.z);
        }

        private static Bounds WorldBounds(Transform t)
        {
            var renderers = t.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0) return new Bounds(t.position, Vector3.zero);
            var b = renderers[0].bounds;
            foreach (var r in renderers) b.Encapsulate(r.bounds);
            return b;
        }

        private static Transform FindBone(Transform root, string contains)
        {
            foreach (var t in root.GetComponentsInChildren<Transform>())
                if (t.name.ToLowerInvariant().Contains(contains)) return t;
            return null;
        }
    }
}
