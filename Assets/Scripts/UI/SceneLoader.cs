using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Friendslop.UI
{
    // Scene changes with a fade to black and back. Lives across scene loads; ignores time scale,
    // so it works from a paused game. Scenes are in Build Settings in this order (MainMenuSetup).
    public class SceneLoader : MonoBehaviour
    {
        public const string MainMenuScene = "MainMenu";  // build index 0
        public const string ArenaScene = "SpleefArena";  // build index 1

        public float fadeSeconds = 0.4f;

        private static SceneLoader instance;
        private float alpha; // 0 = clear, 1 = black
        private bool busy;

        public static bool IsLoading => instance != null && instance.busy;

        public static void Load(string sceneName)
        {
            if (instance == null)
            {
                var go = new GameObject("SceneLoader");
                DontDestroyOnLoad(go);
                instance = go.AddComponent<SceneLoader>();
            }
            if (!instance.busy) instance.StartCoroutine(instance.LoadRoutine(sceneName));
        }

        private void OnDestroy()
        {
            if (instance == this) instance = null;
        }

        public static void Quit()
        {
            Game.GameSettings.Save();
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        private IEnumerator LoadRoutine(string sceneName)
        {
            busy = true;
            yield return Fade(1f);
            Time.timeScale = 1f; // a pause or the end-of-game slow motion must not carry over
            var op = SceneManager.LoadSceneAsync(sceneName);
            if (op == null)
            {
                Debug.LogError($"[Friendslop] Can't load scene '{sceneName}': is it in Build Settings? (Friendslop > Setup Main Menu Scene)");
            }
            else
            {
                while (!op.isDone) yield return null;
            }
            yield return null; // let the new scene build its UI before revealing it
            yield return Fade(0f);
            busy = false;
        }

        private IEnumerator Fade(float target)
        {
            while (!Mathf.Approximately(alpha, target))
            {
                alpha = Mathf.MoveTowards(alpha, target, Time.unscaledDeltaTime / Mathf.Max(0.01f, fadeSeconds));
                yield return null;
            }
        }

        private void OnGUI()
        {
            if (alpha <= 0f) return;
            GUI.depth = -1000; // over every other menu
            GUI.color = new Color(0f, 0f, 0f, alpha);
            GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);
            GUI.color = Color.white;
        }
    }
}
