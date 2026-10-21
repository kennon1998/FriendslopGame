using UnityEngine;
using Friendslop.Game;

namespace Friendslop.Audio
{
    // Background music and round ambience. Local only: each peer picks the track from the synced
    // game state. Upbeat loop during rounds; calm loop in the menu, lobby, shop and game over.
    // Tracks crossfade instead of cutting.
    public class MusicPlayer : MonoBehaviour
    {
        [Range(0f, 1f)] public float musicLevel = 0.35f;
        [Range(0f, 1f)] public float ambientLevel = 0.3f;
        public float crossfadeSeconds = 1.5f;

        private static MusicPlayer instance;
        private AudioSource[] music;   // two, so one can fade out while the other fades in
        private AudioSource ambient;
        private int current;
        private Sound? playing;
        private GameManager gameManager;

        public static void Ensure()
        {
            if (instance != null) return;
            var go = new GameObject("MusicPlayer");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<MusicPlayer>();
        }

        private void Awake()
        {
            music = new[] { MakeSource("MusicA"), MakeSource("MusicB") };
            ambient = MakeSource("Ambient");
        }

        private void OnDestroy()
        {
            if (instance == this) instance = null;
        }

        private void Start()
        {
            // Compose the round loops now (in the menu) rather than as the countdown starts
            SoundFx.Clip(Sound.BackgroundGameplay);
            SoundFx.Clip(Sound.Ambient);
        }

        private AudioSource MakeSource(string name)
        {
            var child = new GameObject(name);
            child.transform.SetParent(transform, false);
            var src = child.AddComponent<AudioSource>();
            src.playOnAwake = false;
            src.loop = true;
            src.spatialBlend = 0f;
            src.volume = 0f;
            return src;
        }

        private void Update()
        {
            if (gameManager == null) gameManager = GameManager.Instance;
            var state = gameManager != null && gameManager.IsSpawned ? gameManager.CurrentState : GameState.Lobby;
            bool inRound = state == GameState.Starting || state == GameState.Playing || state == GameState.RoundOver;

            var want = inRound ? Sound.BackgroundGameplay : Sound.BackgroundShop;
            if (playing != want)
            {
                current = 1 - current;
                music[current].clip = SoundFx.Clip(want);
                music[current].volume = 0f;
                music[current].Play();
                playing = want;
            }

            // Fade the active track up and the other one out (unscaled: works while paused)
            float step = Time.unscaledDeltaTime / Mathf.Max(0.01f, crossfadeSeconds);
            float musicTarget = musicLevel * GameSettings.MusicVolume;
            for (int i = 0; i < music.Length; i++)
            {
                float target = i == current ? musicTarget : 0f;
                music[i].volume = Mathf.MoveTowards(music[i].volume, target, step * Mathf.Max(musicTarget, 0.05f));
                if (i != current && music[i].isPlaying && music[i].volume <= 0f) music[i].Stop();
            }

            // Wind and hum only while a round is on
            if (inRound && !ambient.isPlaying)
            {
                ambient.clip = SoundFx.Clip(Sound.Ambient);
                ambient.Play();
            }
            float ambientTarget = inRound ? ambientLevel * GameSettings.EffectsVolume : 0f;
            ambient.volume = Mathf.MoveTowards(ambient.volume, ambientTarget, step * Mathf.Max(ambientLevel, 0.05f));
            if (!inRound && ambient.isPlaying && ambient.volume <= 0f) ambient.Stop();
        }
    }
}
