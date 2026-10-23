using UnityEngine;
using Friendslop.Common;

namespace Friendslop.UI
{
    // Which downloaded art the 3D shop uses. Generated and kept up to date by
    // Assets/Editor/ShopAssetsSetup.cs (menu: Friendslop > Rebuild Shop Assets) at
    // Resources/ShopAssets, so builds include the referenced prefabs. If it's missing or empty,
    // the shop falls back to the 2D pixel-art screen.
    public class ShopAssets : ScriptableObject
    {
        public const string ResourceName = "ShopAssets";

        [Header("Shopkeeper (RSG Dogs Pack)")]
        public GameObject dog;
        [Tooltip("The pack only ships HDRP materials; the shop rebuilds Built-in ones from these")]
        public Texture2D dogAlbedo;
        public Texture2D dogNormal;
        public RuntimeAnimatorController dogAnimator;
        [Tooltip("Animator state names in the dog's controller")]
        public string dogIdleState = "1 type_Idle Breathing";
        public string dogHappyState = "1 type_Idle_Playing";
        [Tooltip("Extra turn if the dog doesn't face the counter")]
        public float dogYawOffset = 0f;
        // (Renamed when doubled from dogHeight = 2.1 so the value saved in the asset can't stick)
        [Tooltip("How tall Ollie stands (meters); the counter is about 1m. The room grows to fit him.")]
        public float dogHeightMeters = 4.2f;
        [Tooltip("Gap from the middle of the counter to his nose (meters)")]
        public float dogDistanceBehindCounter = 0.55f;

        [Header("Cafe props (Mnostva FREE Interiors 2)")]
        public GameObject counterLeft;   // Cafe_Cabinet_1
        public GameObject counterRight;  // Cafe_Cabinet_2
        public GameObject register;
        public GameObject coffeeMachine;
        public GameObject table;
        public GameObject chair;
        public GameObject floorShelf;
        public GameObject wallShelf;
        public GameObject menuBoard;
        public GameObject wallSign;
        public GameObject plant;
        public GameObject carpet;
        public GameObject cookieStand;
        public GameObject cupStand;
        [Tooltip("Cups, bags and bottles scattered on the furniture")]
        public GameObject[] clutter;
        [Tooltip("The cafe models face +Z; the shop camera looks along +Z, so they're turned around")]
        public float propYaw = 180f;

        public bool HasShop => dog != null && counterLeft != null;

        public static ShopAssets Load() => Resources.Load<ShopAssets>(ResourceName);

        // ===================== Ollie =====================

        // Ollie's face, cartoonier than the pack's German Shepherd: a rounder, bigger head with a
        // shorter snout (the head bone runs along its y), bigger ears, a smaller jaw.
        public static readonly (string bone, Vector3 scale)[] OllieBuild =
        {
            ("spine.011", new Vector3(1.18f, 0.84f, 1.18f)),
            ("AustralianShepherd_ear01.L", Vector3.one * 1.15f), ("AustralianShepherd_ear01.R", Vector3.one * 1.15f),
            ("Border-collie_ear01.L", Vector3.one * 1.15f), ("Border-collie_ear01.R", Vector3.one * 1.15f),
            ("jaw", Vector3.one * 0.9f),
        };

        // Ollie under `parent`, ready to place: no colliders, Built-in materials, animator on idle,
        // facing the parent's -Z (toward a camera looking down +Z). Size him a frame later with
        // WorldBounds: skinned meshes only report real bounds once they've been drawn.
        public GameObject SpawnDog(Transform parent, out Animator animator)
        {
            var go = Instantiate(dog, parent);
            go.name = "Ollie";
            foreach (var c in go.GetComponentsInChildren<Collider>()) DestroyImmediate(c);
            FixDogMaterials(go);
            Player.CatProportions.Apply(go.transform, OllieBuild);

            animator = go.GetComponentInChildren<Animator>();
            if (animator == null) animator = go.AddComponent<Animator>();
            if (animator.runtimeAnimatorController == null && dogAnimator != null)
                animator.runtimeAnimatorController = dogAnimator;
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            if (!string.IsNullOrEmpty(dogIdleState)) animator.Play(dogIdleState, 0, Random.value);

            // Use head/tail bones when the rig has them; otherwise assume the model faces +Z
            var t = go.transform;
            t.localRotation = Quaternion.identity;
            var head = FindBone(t, "head");
            var tail = FindBone(t, "tail") ?? FindBone(t, "pelvis") ?? FindBone(t, "hip");
            float yaw = 180f;
            if (head != null && tail != null)
            {
                Vector3 dir = parent != null ? parent.InverseTransformDirection(head.position - tail.position) : head.position - tail.position;
                dir.y = 0f;
                if (dir.sqrMagnitude > 0.0001f) yaw = Vector3.SignedAngle(dir, Vector3.back, Vector3.up);
            }
            t.localRotation = Quaternion.Euler(0f, yaw + dogYawOffset, 0f);
            return go;
        }

        // The pack only has HDRP materials (pink here); rebuild Built-in Standard ones from its textures
        private void FixDogMaterials(GameObject go)
        {
            var bodyTemplate = Resources.Load<Material>("Materials/BlockTemplate"); // Standard + normal map variant
            var glassTemplate = Resources.Load<Material>("Materials/PickupGlass");
            foreach (var r in go.GetComponentsInChildren<Renderer>())
            {
                // White with black spots (DogSkin), the see-through fur tufts too
                var coat = r is SkinnedMeshRenderer smr ? DogSkin.TextureFor(smr, dogAlbedo) : null;
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                {
                    bool see = mats[i] != null && mats[i].name.Contains("Transparent");
                    var template = see ? glassTemplate : bodyTemplate;
                    var m = MaterialFactory.FromTemplate(template);
                    m.mainTexture = coat != null ? coat : dogAlbedo;
                    m.color = see ? new Color(1f, 1f, 1f, 0.6f) : Color.white;
                    m.SetFloat("_Glossiness", 0.15f);
                    m.SetFloat("_Metallic", 0f);
                    if (see) m.SetColor("_EmissionColor", Color.black);
                    if (dogNormal != null && !see)
                    {
                        m.SetTexture("_BumpMap", dogNormal);
                        m.EnableKeyword("_NORMALMAP");
                    }
                    m.enableInstancing = false;
                    mats[i] = m;
                }
                r.sharedMaterials = mats;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                if (r is SkinnedMeshRenderer) Player.CartoonOutline.Add(r, 0.02f); // the same dark rim as the cats
            }
        }

        // Combined bounds of everything visible under t
        public static Bounds WorldBounds(Transform t)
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
