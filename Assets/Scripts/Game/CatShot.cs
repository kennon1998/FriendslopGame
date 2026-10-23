using System.Collections;
using UnityEngine;

namespace Friendslop.Game
{
    // Dev tool: launch with -catshot to render the player cat from several angles (plain, in a
    // color, and dressed up) to catshot_*.png next to Player.log, then quit. For checking changes to
    // the cat's look and cosmetics without playing a match. Ollie the shopkeeper gets photographed too.
    public class CatShot : MonoBehaviour
    {
        const int Layer = 31; // the preview layer: no other camera draws it
        const int Size = 640;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void LaunchIfAsked()
        {
            if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-catshot") < 0) return;
            var go = new GameObject("CatShot");
            DontDestroyOnLoad(go);
            go.AddComponent<CatShot>();
        }

        private IEnumerator Start()
        {
            yield return null; // after the menu has set itself up
            var stage = new GameObject("CatShotStage").transform;
            stage.position = new Vector3(0f, 9000f, 0f);

            var light = new GameObject("Key").AddComponent<Light>();
            light.transform.SetParent(stage, false);
            light.transform.rotation = Quaternion.Euler(35f, 150f, 0f);
            light.type = LightType.Directional;
            light.intensity = 1.1f;
            light.cullingMask = 1 << Layer;

            var cam = new GameObject("CatShotCamera").AddComponent<UnityEngine.Camera>();
            cam.transform.SetParent(stage, false);
            cam.cullingMask = 1 << Layer;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.55f, 0.62f, 0.7f);
            cam.fieldOfView = 30f;
            cam.nearClipPlane = 0.05f;
            cam.enabled = false;
            var rt = new RenderTexture(Size, Size, 24) { antiAliasing = 4 };
            cam.targetTexture = rt;
            if (UnityEngine.Camera.main != null) UnityEngine.Camera.main.cullingMask &= ~(1 << Layer);

            var types = Resources.LoadAll<Player.ShovelType>("ShovelTypes");
            var shovel = types.Length > 0 ? types[0] : null;
            var dressed = new Cosmetics.Look(Cosmetics.ToNet(Cosmetics.ById("crown")), Cosmetics.ToNet(Cosmetics.ById("golden")), Cosmetics.ToNet(Cosmetics.ById("redcape")));
            var variants = new (string name, Color tint, Cosmetics.Look look)[]
            {
                ("plain", Color.white, default),
                ("navy", PlayerColors.Palette[2].tint, default),
                ("dressed", Color.white, dressed),
            };
            // Name, cat yaw (0 = facing away from the camera), camera height, distance and aim height
            var angles = new (string name, float yaw, float aimY, float distance)[]
            {
                ("front", 180f, 0.85f, 4.4f), ("threequarter", 215f, 0.85f, 4.4f), ("side", 270f, 0.85f, 4.4f),
                ("back", 20f, 0.85f, 4.4f), ("face", 180f, 1.05f, 1.6f),
            };

            string folder = Application.persistentDataPath;
            foreach (var v in variants)
            {
                var go = new GameObject($"Cat_{v.name}");
                go.transform.SetParent(stage, false);
                var gen = go.AddComponent<Player.ShovelModelGenerator>();
                gen.addGooglyEyes = false;
                gen.shovelType = shovel;
                gen.customModelTint = v.tint;
                gen.look = v.look;
                gen.BuildModel();
                foreach (var t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = Layer;
                yield return new WaitForSeconds(0.6f); // the idle pose settles

                foreach (var a in angles)
                {
                    go.transform.localRotation = Quaternion.Euler(0f, a.yaw, 0f);
                    yield return null;
                    var aim = stage.position + Vector3.up * a.aimY;
                    cam.transform.position = aim + new Vector3(0f, 0.15f * a.distance, -a.distance);
                    cam.transform.LookAt(aim);
                    Shoot(cam, rt, System.IO.Path.Combine(folder, $"catshot_{v.name}_{a.name}.png"));
                }
                Destroy(go);
            }

            // Ollie, the shopkeeper (he faces his parent's -Z, toward the camera)
            var shop = UI.ShopAssets.Load();
            if (shop != null && shop.dog != null)
            {
                var holder = new GameObject("Dog").transform;
                holder.SetParent(stage, false);
                var dog = shop.SpawnDog(holder, out _);
                foreach (var t in dog.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = Layer;
                yield return new WaitForSeconds(0.6f);
                foreach (var (name, yaw) in new[] { ("front", 0f), ("threequarter", 35f), ("side", 90f), ("back", 160f) })
                {
                    holder.localRotation = Quaternion.Euler(0f, yaw, 0f);
                    yield return null;
                    var b = UI.ShopAssets.WorldBounds(dog.transform);
                    float d = Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z)) * 2.4f;
                    cam.transform.position = b.center + new Vector3(0f, 0.2f * d, -d);
                    cam.transform.LookAt(b.center);
                    Shoot(cam, rt, System.IO.Path.Combine(folder, $"catshot_dog_{name}.png"));
                }
                Destroy(holder.gameObject);

                // The shop room as the shop camera sees it, then wider and from the side
                var stageShop = UI.ShopStage.Ensure();
                stageShop.Show(null);
                yield return new WaitForSeconds(0.8f); // Ollie is sized and the back of the room built
                cam.cullingMask = ~(1 << Layer);
                stageShop.ApplyCamera(cam.transform, cam);
                Shoot(cam, rt, System.IO.Path.Combine(folder, "catshot_shop.png"));
                cam.transform.position += cam.transform.forward * -2.5f + Vector3.up * 0.8f;
                cam.fieldOfView = 70f;
                Shoot(cam, rt, System.IO.Path.Combine(folder, "catshot_shop_wide.png"));
                stageShop.Hide();
            }

            Debug.Log($"[Friendslop] Cat shots written to {folder}");
            Application.Quit();
        }

        private static void Shoot(UnityEngine.Camera cam, RenderTexture rt, string path)
        {
            cam.Render();
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(Size, Size, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, Size, Size), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            System.IO.File.WriteAllBytes(path, tex.EncodeToPNG());
            Destroy(tex);
        }
    }
}
