using UnityEngine;
using Friendslop.Common;

namespace Friendslop.Player
{
    public class ShovelModelGenerator : MonoBehaviour
    {
        public ShovelType shovelType;

        public enum ShovelShape
        {
            FlatSpade,
            RoundScoop,
            PointyTrowel,
            SnowPlow,
            Spork
        }

        public ShovelShape shape = ShovelShape.FlatSpade;
        public bool addGooglyEyes = true;
        [System.NonSerialized] public BossType boss; // set for boss bots: builds the boss instead of the cat
        [System.NonSerialized] public Game.Cosmetics.Look look; // the cat's hat, finish and cape (CosmeticModels)

        [Tooltip("Model is built around this local offset (capsule center)")]
        public Vector3 modelOffset = new Vector3(0f, 1f, 0f);

        [Header("Custom Model")]
        [Tooltip("If a model/prefab with this name exists in a Resources folder, it replaces the procedural shovel")]
        public string customModelResource = "PlayerModel";
        [Tooltip("Multiplies the custom model's colors (white = unchanged). Set per player.")]
        public Color customModelTint = Color.white;
        [Tooltip("Extra turn applied after auto-facing, if the model still faces the wrong way")]
        public float customModelYaw = 0f;
        [Tooltip("Custom model height in model units (the body spans 2 units, feet at -1)")]
        public float customModelHeight = 1.6f;
        [Tooltip("Bones used to auto-face the model forward: front (head) and back (tail)")]
        public string facingFrontBone = "head";
        public string facingBackBone = "tail";

        [Header("Held Shovel (custom model)")]
        [Tooltip("Bone the shovel is attached to; the cat carries it in its mouth")]
        public string heldItemBone = "mooth";
        [Tooltip("Offset from that bone, in model space (x right, y up, z forward)")]
        public Vector3 heldItemOffset = new Vector3(0f, -0.03f, 0.06f);
        [Tooltip("Orientation in model space: crosswise, blade hanging to the right")]
        public Vector3 heldItemEuler = new Vector3(25f, 90f, 0f);
        [Tooltip("Shovel size in model units (the body is 2 units tall)")]
        public float heldItemScale = 1.0f;

        private Transform modelRoot;
        public Transform ModelRoot => modelRoot;

        private void Start()
        {
            if (shovelType != null && modelRoot == null) BuildModel();
        }

        public void BuildModel()
        {
            if (modelRoot != null)
                Destroy(modelRoot.gameObject);

            modelRoot = new GameObject("Model").transform;
            modelRoot.SetParent(transform, false);
            modelRoot.localPosition = modelOffset;

            // A boss bot is its boss's body instead of a cat: its downloaded model if that's set
            // up (Friendslop > Setup Boss Models), else the blocky one built in code
            if (boss != null)
            {
                var bossModel = string.IsNullOrEmpty(boss.modelResource) ? null : Resources.Load<GameObject>(boss.modelResource);
                if (bossModel != null) BuildBossModel(bossModel);
                else if (boss.body == BossType.Body.Cheetah) CheetahModel.Build(modelRoot, boss, customModelTint);
                else GorillaModel.Build(modelRoot, boss, shovelType, customModelTint);
                return;
            }

            var custom = string.IsNullOrEmpty(customModelResource) ? null : Resources.Load<GameObject>(customModelResource);
            if (custom != null)
            {
                BuildCustomModel(custom);
                return;
            }

            GameObject handle = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            handle.name = "Handle";
            handle.transform.SetParent(modelRoot);
            handle.transform.localPosition = Vector3.zero;
            handle.transform.localScale = new Vector3(0.2f, 0.7f, 0.2f);
            SetColor(handle, shovelType.handleColor);

            GameObject grip = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            grip.name = "Grip";
            grip.transform.SetParent(modelRoot);
            grip.transform.localPosition = new Vector3(0f, 0.8f, 0f);
            grip.transform.localScale = new Vector3(0.3f, 0.25f, 0.3f);
            SetColor(grip, shovelType.handleColor * 0.8f);

            GameObject blade = CreateBlade();
            blade.name = "Blade";
            blade.transform.SetParent(modelRoot);
            blade.transform.localPosition = new Vector3(0f, -0.7f, 0.1f);
            SetColor(blade, shovelType.primaryColor);

            CreateFoot(new Vector3(-0.12f, -1.0f, 0f), "LeftFoot");
            CreateFoot(new Vector3(0.12f, -1.0f, 0f), "RightFoot");

            if (addGooglyEyes)
            {
                CreateGooglyEye(new Vector3(-0.08f, 0.3f, 0.1f), "LeftEye");
                CreateGooglyEye(new Vector3(0.08f, 0.3f, 0.1f), "RightEye");
            }

            // Primitives come with colliders; the player's capsule is the only collider we want.
            // DestroyImmediate so they never exist for a physics step.
            foreach (var col in modelRoot.GetComponentsInChildren<Collider>())
                DestroyImmediate(col);
        }

        // Fits any imported model into the same space the procedural shovel uses:
        // 2 units tall, feet at y = -1, centered on the root, facing +Z.
        private void BuildCustomModel(GameObject source)
        {
            var model = Instantiate(source, modelRoot);
            model.name = "CustomModel";
            model.transform.localPosition = Vector3.zero;
            model.transform.localRotation = Quaternion.identity;
            model.transform.localScale = Vector3.one;

            foreach (var col in model.GetComponentsInChildren<Collider>())
                DestroyImmediate(col);
            foreach (var body in model.GetComponentsInChildren<Rigidbody>())
                DestroyImmediate(body);

            // Point the head along +Z using the rig, so export axis conventions don't matter
            float yaw = customModelYaw;
            var front = FindBone(model.transform, facingFrontBone);
            var back = FindBone(model.transform, facingBackBone);
            if (front != null && back != null)
            {
                Vector3 dir = modelRoot.InverseTransformDirection(front.position - back.position);
                dir.y = 0f;
                if (dir.sqrMagnitude > 0.0001f)
                    yaw += -Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg;
            }
            model.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
            CatProportions.Apply(model.transform); // our cat's build: big head and paws (before measuring)

            var renderers = model.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0) return;
            if (!FitModel(model.transform, renderers, customModelHeight)) return;

            // Where the head, back and paws are, measured from the sized mesh
            var anatomy = CatAnatomy.Measure(modelRoot, model.transform, model.GetComponentInChildren<SkinnedMeshRenderer>(), customModelHeight);

            // Per-player color: our own fur texture (CatFur) in the player's color, matte like
            // felt. Instanced materials so players don't share. A finish cosmetic (Golden) replaces
            // the color and makes the fur shiny. Without a measurable rig, the source texture is
            // recolored instead (CatSkins).
            var finish = look.Finish;
            Color tint = CosmeticModels.FurTint(finish, customModelTint);
            foreach (var r in renderers)
            {
                var mats = r.materials;
                foreach (var m in mats)
                {
                    var skin = anatomy != null ? CatFur.TextureFor(anatomy, tint)
                        : m.HasProperty("_MainTex") && tint != Color.white ? CatSkins.Recolor(m.mainTexture, tint) : null;
                    if (skin != null) m.mainTexture = skin;
                    else if (tint != Color.white && m.HasProperty("_Color")) m.color *= tint;
                    if (finish != null && m.HasProperty("_Color")) m.color *= CosmeticModels.FinishWash(finish);
                    if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", CosmeticModels.FinishGloss(finish));
                    if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", CosmeticModels.FinishMetallic(finish));
                }
                r.materials = mats;
            }

            foreach (var r in renderers) if (r is SkinnedMeshRenderer) CartoonOutline.Add(r, 0.012f, Color.black); // a black cartoon rim
            AttachHeldShovel(model.transform);
            CatFace.Build(anatomy);
            CosmeticModels.Dress(anatomy, look);
        }

        // Scales and places a model so its feet are at y = -1, `height` units tall, centered.
        // Bounds in modelRoot space from actual vertices. Skinned renderers report
        // unreliable bounds before their first frame, so bake their current pose.
        private bool FitModel(Transform model, Renderer[] renderers, float height)
        {
            bool first = true;
            // A skinned mesh is measured two ways: with the renderer's scale (right for the cat) and
            // without it. When the mesh object itself is scaled (Blender exports at 100x, like the
            // Hugo gorilla) only one is its real size; the wrong one shrank Hugo to a speck, leaving
            // just his shovel. The skeleton's own height picks the right one.
            var bounds = new Bounds();
            var unscaled = new Bounds();
            bool firstUnscaled = true, skinned = false;
            var bones = new Bounds();
            bool firstBone = true;
            var baked = new Mesh();
            foreach (var r in renderers)
            {
                Mesh mesh = null;
                if (r is SkinnedMeshRenderer smr)
                {
                    smr.BakeMesh(baked, false);
                    mesh = baked;
                    skinned = true;
                    foreach (var bone in smr.bones)
                    {
                        if (bone == null) continue;
                        var p = modelRoot.InverseTransformPoint(bone.position);
                        if (firstBone) { bones = new Bounds(p, Vector3.zero); firstBone = false; }
                        else bones.Encapsulate(p);
                    }
                }
                else if (r.TryGetComponent<MeshFilter>(out var mf))
                {
                    mesh = mf.sharedMesh;
                }
                if (mesh == null) continue;

                var noScale = Matrix4x4.TRS(r.transform.position, r.transform.rotation, Vector3.one);
                foreach (var v in mesh.vertices)
                {
                    var local = modelRoot.InverseTransformPoint(r.transform.TransformPoint(v));
                    if (first) { bounds = new Bounds(local, Vector3.zero); first = false; }
                    else bounds.Encapsulate(local);
                    var local2 = modelRoot.InverseTransformPoint(noScale.MultiplyPoint3x4(v));
                    if (firstUnscaled) { unscaled = new Bounds(local2, Vector3.zero); firstUnscaled = false; }
                    else unscaled.Encapsulate(local2);
                }
            }
            Destroy(baked);
            if (first) return false;
            if (skinned && !firstBone && bones.size.y > 0.0001f)
            {
                float Off(Bounds b) => b.size.y > 0.0001f ? Mathf.Abs(Mathf.Log(b.size.y / bones.size.y)) : float.MaxValue;
                if (Off(unscaled) < Off(bounds)) bounds = unscaled;
            }
            if (bounds.size.y < 0.0001f) return false;

            float scale = height / bounds.size.y;
            model.localScale = Vector3.one * scale;
            model.localPosition = new Vector3(-bounds.center.x * scale, -1f - bounds.min.y * scale, -bounds.center.z * scale);
            return true;
        }

        // A boss with a downloaded model (BossType.modelResource): the full body height, its
        // natural colors (BossSkins), and the shovel in its right hand. Diggers only.
        private void BuildBossModel(GameObject source)
        {
            var model = Instantiate(source, modelRoot);
            model.name = "BossModel";
            model.transform.localPosition = Vector3.zero;
            model.transform.localRotation = Quaternion.Euler(0f, boss.modelYaw, 0f);
            model.transform.localScale = Vector3.one;
            foreach (var col in model.GetComponentsInChildren<Collider>())
                DestroyImmediate(col);
            foreach (var body in model.GetComponentsInChildren<Rigidbody>())
                DestroyImmediate(body);

            var renderers = model.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0) return;
            BossSkins.Apply(renderers, boss);
            if (!FitModel(model.transform, renderers, 2f))
            {
                Debug.LogWarning($"[Friendslop] Couldn't size the {boss.bossName} model");
                return;
            }
            Debug.Log($"[Friendslop] {boss.bossName} model fitted at scale {model.transform.localScale.x:0.####}");
            if (!boss.canDig || shovelType == null) return;

            // Right hand: the rig's bones have no useful names, so take the bone furthest out to
            // the model's right in its rest pose (a fingertip's parent, not the tip itself)
            Transform hand = null;
            float best = float.MinValue;
            foreach (var smr in model.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                foreach (var bone in smr.bones)
                {
                    if (bone == null || bone.name.EndsWith("_end")) continue;
                    float x = modelRoot.InverseTransformPoint(bone.position).x;
                    if (x > best) { best = x; hand = bone; }
                }
            }
            if (hand == null) return;

            var holder = new GameObject("HeldShovel").transform;
            holder.SetParent(hand, false);
            holder.SetPositionAndRotation(hand.position, modelRoot.rotation * Quaternion.Euler(70f, 0f, 0f));
            float boneScale = Mathf.Max(0.0001f, hand.lossyScale.x);
            holder.localScale = Vector3.one * 1.3f * modelRoot.lossyScale.x / boneScale;
            ShovelMeshBuilder.Build(holder, shovelType, castShadows: true);
        }

        // Parented to a bone so it follows the animation (head bob while walking, the dig chop)
        private void AttachHeldShovel(Transform model)
        {
            var bone = FindBone(model, heldItemBone);
            if (bone == null || shovelType == null) return;

            var holder = new GameObject("HeldShovel").transform;
            holder.SetParent(bone, false);
            holder.SetPositionAndRotation(
                bone.position + modelRoot.TransformVector(heldItemOffset),
                modelRoot.rotation * Quaternion.Euler(heldItemEuler));

            // Size in model space, independent of the bone's own scale
            float boneScale = Mathf.Max(0.0001f, bone.lossyScale.x);
            holder.localScale = Vector3.one * heldItemScale * modelRoot.lossyScale.x / boneScale;

            var shovel = ShovelMeshBuilder.Build(holder, shovelType, castShadows: true);
            shovel.localPosition = new Vector3(0f, 0f, 0.15f); // grip the handle, not the blade
        }

        // Prefers a deform bone ("DEF_head") over control/mechanism bones with the same word
        internal static Transform FindBone(Transform root, string contains)
        {
            if (string.IsNullOrEmpty(contains)) return null;
            Transform best = null;
            foreach (var t in root.GetComponentsInChildren<Transform>())
            {
                string n = t.name.ToLowerInvariant();
                if (!n.Contains(contains.ToLowerInvariant())) continue;
                if (n.StartsWith("def")) return t;
                if (best == null) best = t;
            }
            return best;
        }

        private GameObject CreateBlade()
        {
            GameObject blade;
            switch (shape)
            {
                case ShovelShape.RoundScoop:
                    blade = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                    blade.transform.localScale = new Vector3(0.5f, 0.15f, 0.6f);
                    break;
                case ShovelShape.PointyTrowel:
                    blade = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    blade.transform.localScale = new Vector3(0.35f, 0.08f, 0.6f);
                    blade.transform.localRotation = Quaternion.Euler(0f, 45f, 0f);
                    break;
                case ShovelShape.SnowPlow:
                    blade = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    blade.transform.localScale = new Vector3(0.8f, 0.12f, 0.4f);
                    break;
                case ShovelShape.Spork:
                    blade = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                    blade.transform.localScale = new Vector3(0.4f, 0.12f, 0.5f);
                    for (int i = -1; i <= 1; i++)
                    {
                        var prong = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                        prong.name = $"Prong_{i + 2}";
                        prong.transform.SetParent(blade.transform);
                        prong.transform.localPosition = new Vector3(i * 0.25f, 0f, 0.45f);
                        prong.transform.localScale = new Vector3(0.15f, 0.8f, 0.15f);
                        prong.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                    }
                    break;
                default:
                    blade = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    blade.transform.localScale = new Vector3(0.45f, 0.08f, 0.55f);
                    break;
            }
            return blade;
        }

        private void CreateFoot(Vector3 localPos, string name)
        {
            GameObject foot = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            foot.name = name;
            foot.transform.SetParent(modelRoot);
            foot.transform.localPosition = localPos;
            foot.transform.localScale = new Vector3(0.15f, 0.1f, 0.2f);
            SetColor(foot, shovelType.handleColor * 0.6f);
        }

        private void CreateGooglyEye(Vector3 localPos, string name)
        {
            GameObject eyeWhite = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            eyeWhite.name = name;
            eyeWhite.transform.SetParent(modelRoot);
            eyeWhite.transform.localPosition = localPos;
            eyeWhite.transform.localScale = new Vector3(0.12f, 0.12f, 0.06f);
            SetColor(eyeWhite, Color.white);

            GameObject pupil = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            pupil.name = "Pupil";
            pupil.transform.SetParent(eyeWhite.transform);
            pupil.transform.localPosition = new Vector3(0f, 0f, 0.3f);
            pupil.transform.localScale = new Vector3(0.5f, 0.5f, 0.5f);
            SetColor(pupil, Color.black);

            eyeWhite.AddComponent<GooglyEyePhysics>();
        }

        private void SetColor(GameObject obj, Color color)
        {
            var renderer = obj.GetComponent<Renderer>();
            if (renderer != null)
            {
                renderer.sharedMaterial = MaterialFactory.Standard(color);
            }
        }
    }
}
