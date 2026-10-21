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
            get => PlayerPrefs.GetFloat(Prefix + "EffectsVolume", 0.8f);
            set => PlayerPrefs.SetFloat(Prefix + "EffectsVolume", Mathf.Clamp01(value));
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
            }
        }

        public static bool VSync
        {
            get => PlayerPrefs.GetInt(Prefix + "VSync", 1) == 1;
            set { PlayerPrefs.SetInt(Prefix + "VSync", value ? 1 : 0); QualitySettings.vSyncCount = value ? 1 : 0; }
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
        }

        public static void Save() => PlayerPrefs.Save();

        // Back to the defaults above (fullscreen is left as it is)
        public static void ResetToDefaults()
        {
            foreach (var key in new[] { "MasterVolume", "EffectsVolume", "MouseSensitivity", "FieldOfView", "Quality", "VSync" })
                PlayerPrefs.DeleteKey(Prefix + key);
            AudioListener.volume = MasterVolume;
            QualitySettings.SetQualityLevel(QualityLevel, true);
            QualitySettings.vSyncCount = VSync ? 1 : 0;
            PlayerPrefs.Save();
        }
    }
}
