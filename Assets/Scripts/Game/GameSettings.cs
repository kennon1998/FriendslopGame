using UnityEngine;

namespace Friendslop.Game
{
    // Player options from the pause menu, saved between launches
    public static class GameSettings
    {
        const string Prefix = "Friendslop.Settings.";

        public static float MasterVolume
        {
            get => PlayerPrefs.GetFloat(Prefix + "MasterVolume", 0.8f);
            set { PlayerPrefs.SetFloat(Prefix + "MasterVolume", Mathf.Clamp01(value)); AudioListener.volume = MasterVolume; }
        }

        public static float EffectsVolume
        {
            get => PlayerPrefs.GetFloat(Prefix + "EffectsVolume", 0.5f);
            set => PlayerPrefs.SetFloat(Prefix + "EffectsVolume", Mathf.Clamp01(value));
        }

        public static float MusicVolume
        {
            get => PlayerPrefs.GetFloat(Prefix + "MusicVolume", 0.4f);
            set => PlayerPrefs.SetFloat(Prefix + "MusicVolume", Mathf.Clamp01(value));
        }

        // Multiplies ShovelController.mouseSensitivity
        public static float MouseSensitivity
        {
            get => PlayerPrefs.GetFloat(Prefix + "MouseSensitivity", 1f);
            set => PlayerPrefs.SetFloat(Prefix + "MouseSensitivity", Mathf.Clamp(value, 0.1f, 3f));
        }

        public static float FieldOfView
        {
            get => PlayerPrefs.GetFloat(Prefix + "FieldOfView", 75f);
            set => PlayerPrefs.SetFloat(Prefix + "FieldOfView", Mathf.Clamp(value, 55f, 110f));
        }

        public static int QualityLevel
        {
            get => Mathf.Clamp(PlayerPrefs.GetInt(Prefix + "Quality", QualitySettings.GetQualityLevel()), 0, QualitySettings.names.Length - 1);
            set
            {
                PlayerPrefs.SetInt(Prefix + "Quality", value);
                QualitySettings.SetQualityLevel(QualityLevel, true);
                QualitySettings.vSyncCount = VSync ? 1 : 0; // quality presets carry their own vsync
                ApplyShadows();                             // ...and their own shadow settings
            }
        }

        // Low / Medium / High, mapped onto the project's quality levels (lowest, middle, highest)
        public static readonly string[] QualityTierNames = { "Low", "Medium", "High" };

        public static int QualityTier
        {
            get
            {
                int last = Mathf.Max(0, QualitySettings.names.Length - 1);
                return last == 0 ? 2 : Mathf.Clamp(Mathf.RoundToInt(QualityLevel / (float)last * 2f), 0, 2);
            }
            set
            {
                int last = Mathf.Max(0, QualitySettings.names.Length - 1);
                QualityLevel = Mathf.RoundToInt(Mathf.Clamp(value, 0, 2) / 2f * last);
            }
        }

        // Every distinct screen size the monitor supports, smallest first (refresh rates merged)
        public static Resolution[] Resolutions
        {
            get
            {
                var list = new System.Collections.Generic.List<Resolution>();
                foreach (var r in Screen.resolutions)
                    if (!list.Exists(x => x.width == r.width && x.height == r.height)) list.Add(r);
                if (list.Count == 0) list.Add(new Resolution { width = Screen.width, height = Screen.height });
                return list.ToArray();
            }
        }

        // Index into Resolutions of the saved size (or the current one)
        public static int ResolutionIndex
        {
            get
            {
                var all = Resolutions;
                int w = PlayerPrefs.GetInt(Prefix + "ResolutionWidth", Screen.width);
                int h = PlayerPrefs.GetInt(Prefix + "ResolutionHeight", Screen.height);
                int best = all.Length - 1;
                for (int i = 0; i < all.Length; i++)
                    if (all[i].width == w && all[i].height == h) return i;
                return best;
            }
            set
            {
                var all = Resolutions;
                var r = all[Mathf.Clamp(value, 0, all.Length - 1)];
                PlayerPrefs.SetInt(Prefix + "ResolutionWidth", r.width);
                PlayerPrefs.SetInt(Prefix + "ResolutionHeight", r.height);
                Screen.SetResolution(r.width, r.height, Screen.fullScreenMode);
            }
        }

        public static bool VSync
        {
            get => PlayerPrefs.GetInt(Prefix + "VSync", 0) == 1; // off unless the player turns it on
            set { PlayerPrefs.SetInt(Prefix + "VSync", value ? 1 : 0); QualitySettings.vSyncCount = value ? 1 : 0; }
        }

        // 0 = unlimited. Ignored by Unity while V-Sync is on (the monitor sets the pace then).
        public static readonly int[] FrameLimitOptions = { 0, 30, 60, 120, 144, 165, 240 };

        public static int FrameLimit
        {
            get => PlayerPrefs.GetInt(Prefix + "FrameLimit", 0);
            set { PlayerPrefs.SetInt(Prefix + "FrameLimit", Mathf.Max(0, value)); Application.targetFrameRate = value > 0 ? value : -1; }
        }

        public static bool ShowFps
        {
            get => PlayerPrefs.GetInt(Prefix + "ShowFps", 0) == 1;
            set => PlayerPrefs.SetInt(Prefix + "ShowFps", value ? 1 : 0);
        }

        // Real-time shadows are the biggest graphics cost with 2000 blocks
        public static bool Shadows
        {
            get => PlayerPrefs.GetInt(Prefix + "Shadows", 1) == 1;
            set { PlayerPrefs.SetInt(Prefix + "Shadows", value ? 1 : 0); ApplyShadows(); }
        }

        private static void ApplyShadows()
        {
            QualitySettings.shadows = Shadows ? ShadowQuality.All : ShadowQuality.Disable;
            if (Shadows) QualitySettings.shadowDistance = 45f; // the arena fits; no need to shadow further
        }

        public static bool Fullscreen
        {
            get => Screen.fullScreen;
            set => Screen.fullScreenMode = value ? FullScreenMode.FullScreenWindow : FullScreenMode.Windowed;
        }

        private static bool applied;

        // Called once at startup so saved settings take effect before anything plays
        public static void ApplyAll()
        {
            if (applied) return;
            applied = true;
            AudioListener.volume = MasterVolume;
            QualitySettings.SetQualityLevel(QualityLevel, true);
            QualitySettings.vSyncCount = VSync ? 1 : 0;
            ApplyShadows();
            Application.targetFrameRate = FrameLimit > 0 ? FrameLimit : -1;
            if (PlayerPrefs.HasKey(Prefix + "ResolutionWidth"))
                Screen.SetResolution(PlayerPrefs.GetInt(Prefix + "ResolutionWidth"), PlayerPrefs.GetInt(Prefix + "ResolutionHeight"), Screen.fullScreenMode);
        }

        public static void Save() => PlayerPrefs.Save();

        // Back to the defaults above (fullscreen is left as it is)
        public static void ResetToDefaults()
        {
            foreach (var key in new[] { "MasterVolume", "EffectsVolume", "MusicVolume", "MouseSensitivity", "FieldOfView", "Quality", "VSync", "FrameLimit", "ShowFps", "Shadows", "ResolutionWidth", "ResolutionHeight" })
                PlayerPrefs.DeleteKey(Prefix + key);
            AudioListener.volume = MasterVolume;
            QualitySettings.SetQualityLevel(QualityLevel, true);
            QualitySettings.vSyncCount = VSync ? 1 : 0;
            ApplyShadows();
            Application.targetFrameRate = -1;
            PlayerPrefs.Save();
        }
    }
}
