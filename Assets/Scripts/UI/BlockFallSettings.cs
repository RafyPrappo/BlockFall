using UnityEngine;

namespace BlockFall.UI
{

    /// <summary>PlayerPrefs-backed settings shared by menu + game.</summary>
    public static class BlockFallSettings
    {
        public static float MusicVolume
        {
            get { return PlayerPrefs.GetFloat("bf_music", 0.8f); }
            set { PlayerPrefs.SetFloat("bf_music", Mathf.Clamp01(value)); PlayerPrefs.Save(); ApplyAudio(); }
        }
        public static float SfxVolume
        {
            get { return PlayerPrefs.GetFloat("bf_sfx", 0.9f); }
            set { PlayerPrefs.SetFloat("bf_sfx", Mathf.Clamp01(value)); PlayerPrefs.Save(); ApplyAudio(); }
        }
        public static int QualityIndex
        {
            get { return PlayerPrefs.GetInt("bf_quality", QualitySettings.GetQualityLevel()); }
            set
            {
                int v = Mathf.Clamp(value, 0, QualitySettings.names.Length - 1);
                PlayerPrefs.SetInt("bf_quality", v); PlayerPrefs.Save();
                QualitySettings.SetQualityLevel(v, true);
            }
        }
        public static bool Fullscreen
        {
            get { return PlayerPrefs.GetInt("bf_fullscreen", Screen.fullScreen ? 1 : 0) == 1; }
            set { PlayerPrefs.SetInt("bf_fullscreen", value ? 1 : 0); PlayerPrefs.Save(); Screen.fullScreen = value; }
        }
        public static bool Vibration
        {
            get { return PlayerPrefs.GetInt("bf_vibration", 1) == 1; }
            set { PlayerPrefs.SetInt("bf_vibration", value ? 1 : 0); PlayerPrefs.Save(); }
        }

        public static void ApplyAudio()
        {
            // Buses live in AudioManager (Music slider -> music/ambience,
            // SFX slider -> sfx/ui); it also re-reads these every frame, so
            // slider drags are audible immediately. Without a manager yet
            // (very early menu), keep the listener at full so the first
            // click is not swallowed by a stale listener volume.
            BlockFall.Audio.AudioManager audio = BlockFall.Audio.AudioManager.Instance;
            if (audio != null) audio.ApplySettings();
            else AudioListener.volume = 1f;
        }

        public static void ApplyAll()
        {
            ApplyAudio();
            QualitySettings.SetQualityLevel(
                Mathf.Clamp(QualityIndex, 0, QualitySettings.names.Length - 1), true);
            Screen.fullScreen = Fullscreen;
        }
    }
}
