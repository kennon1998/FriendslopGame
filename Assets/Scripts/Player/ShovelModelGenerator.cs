using UnityEngine;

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

        [Tooltip("Model is built around this local offset (capsule center)")]
        public Vector3 modelOffset = new Vector3(0f, 1f, 0f);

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
                renderer.material = new Material(Shader.Find("Standard"));
                renderer.material.color = color;
            }
        }
    }
}
