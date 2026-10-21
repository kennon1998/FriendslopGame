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

        // ----- Battle music (Resources/MusicAssets) -----

        private MusicAssets battleAssets;
        private bool battleLoaded, playingBattle;
        private int lastBattleTrack = -1;
        private GameState lastState;

        private MusicAssets Battle
        {
            get
            {
                if (!battleLoaded)
                {
                    battleLoaded = true;
                    battleAssets = Resources.Load<MusicAssets>(MusicAssets.AssetName);
                    if (battleAssets != null && !battleAssets.HasBattle) battleAssets = null;
                }
                return battleAssets;
            }
        }

        // Random, but never the same track twice in a row
        private AudioClip NextBattleTrack()
        {
            var tracks = Battle.battleTracks;
            var options = new System.Collections.Generic.List<int>();
            for (int i = 0; i < tracks.Length; i++)
                if (tracks[i] != null && (i != lastBattleTrack || tracks.Length == 1)) options.Add(i);
            if (options.Count == 0) options.Add(lastBattleTrack);
            lastBattleTrack = options[Random.Range(0, options.Count)];
            return tracks[lastBattleTrack];
        }

        // Crossfade: the new clip starts silent on the other source and fades up (below)
        private void StartTrack(AudioClip clip, bool loop)
        {
            current = 1 - current;
            music[current].clip = clip;
            music[current].loop = loop;
            music[current].volume = 0f;
            music[current].Play();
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

            // Rounds: the battle pack if it's there (a new random track each round, the next one
            // when a track ends), else the chiptune. Everywhere else: the calm loop.
            bool battle = inRound && Battle != null;
            var want = inRound ? Sound.BackgroundGameplay : Sound.BackgroundShop;
            bool newRound = state == GameState.Starting && lastState != GameState.Starting;
            bool trackEnded = playingBattle && !music[current].isPlaying && AudioListener.pause == false;
            lastState = state;
            if (battle && (!playingBattle || newRound || trackEnded))
            {
                StartTrack(NextBattleTrack(), loop: false);
                playingBattle = true;
                playing = null;
            }
            else if (!battle && (playing != want || playingBattle))
            {
                StartTrack(SoundFx.Clip(want), loop: true);
                playingBattle = false;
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
