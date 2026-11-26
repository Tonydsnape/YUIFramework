using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace MathRun.Gameplay
{
    public static class GameSettings
    {
        private const string Prefix = "MathRun.Settings.";
        private static readonly string[] Names = { "Up", "Down", "Left", "Right", "Skill", "Dodge", "Interact" };
        private static readonly string[] Defaults = { "w", "s", "a", "d", "e", "space", "f" };
        private static readonly Vector2Int[] WindowSizes =
        {
            new Vector2Int(800, 600), new Vector2Int(1024, 768), new Vector2Int(1280, 720),
            new Vector2Int(1280, 800), new Vector2Int(1280, 1024), new Vector2Int(1366, 768),
            new Vector2Int(1440, 900), new Vector2Int(1600, 900), new Vector2Int(1680, 1050),
            new Vector2Int(1920, 1080), new Vector2Int(2560, 1440), new Vector2Int(3840, 2160)
        };

        public static event Action Changed;
        public static float MasterVolume => Mathf.Clamp01(PlayerPrefs.GetFloat(Prefix + "Master", 1f));
        public static float MusicVolume => Mathf.Clamp01(PlayerPrefs.GetFloat(Prefix + "Music", 1f));
        public static float EffectsVolume => Mathf.Clamp01(PlayerPrefs.GetFloat(Prefix + "Effects", 1f));
        public static bool MusicMuted => PlayerPrefs.GetInt(Prefix + "MusicMuted", 0) != 0;
        public static bool English => PlayerPrefs.GetInt(Prefix + "English", 0) != 0;
        public static int FrameLimit => PlayerPrefs.GetInt(Prefix + "FrameLimit", 60);
        public static bool VSync => PlayerPrefs.GetInt(Prefix + "VSync", 0) != 0;
        public static int QualityLevel => Mathf.Clamp(PlayerPrefs.GetInt(Prefix + "Quality", QualitySettings.GetQualityLevel()),
            0, QualitySettings.names.Length - 1);
        public static bool Fullscreen => PlayerPrefs.GetInt(Prefix + "Fullscreen", Screen.fullScreen ? 1 : 0) != 0;
        public static int Width => PlayerPrefs.GetInt(Prefix + "Width", Screen.width);
        public static int Height => PlayerPrefs.GetInt(Prefix + "Height", Screen.height);
        public static string Text(string chinese, string english) => English ? english : chinese;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Initialize()
        {
            ApplyAudio();
            if (PlayerPrefs.HasKey(Prefix + "Quality")) QualitySettings.SetQualityLevel(QualityLevel, true);
            ApplyPerformance();
            if (PlayerPrefs.HasKey(Prefix + "Width") && PlayerPrefs.HasKey(Prefix + "Height"))
                ApplyDisplay(Width, Height, Fullscreen);
        }

        public static void SetVolume(string channel, float value)
        {
            if (channel != "Master" && channel != "Music" && channel != "Effects")
                throw new ArgumentException("Unknown audio channel.", nameof(channel));
            PlayerPrefs.SetFloat(Prefix + channel, Mathf.Clamp01(value));
            ApplyAudio();
            SaveAndNotify();
        }
        public static void SetMusicMuted(bool muted)
        {
            PlayerPrefs.SetInt(Prefix + "MusicMuted", muted ? 1 : 0);
            SaveAndNotify();
        }
        public static void SetEnglish(bool english)
        {
            PlayerPrefs.SetInt(Prefix + "English", english ? 1 : 0);
            SaveAndNotify();
        }
        public static void SetPerformance(int frameLimit, bool vsync)
        {
            if (frameLimit != 30 && frameLimit != 60 && frameLimit != 120 && frameLimit != -1)
                throw new ArgumentOutOfRangeException(nameof(frameLimit));
            PlayerPrefs.SetInt(Prefix + "FrameLimit", frameLimit);
            PlayerPrefs.SetInt(Prefix + "VSync", vsync ? 1 : 0);
            ApplyPerformance();
            SaveAndNotify();
        }
        public static void SetQuality(int level)
        {
            if (level < 0 || level >= QualitySettings.names.Length) throw new ArgumentOutOfRangeException(nameof(level));
            PlayerPrefs.SetInt(Prefix + "Quality", level);
            QualitySettings.SetQualityLevel(level, true);
            ApplyPerformance();
            SaveAndNotify();
        }
        public static string Binding(int index)
        {
            ValidateIndex(index);
            return PlayerPrefs.GetString(Prefix + "Key." + Names[index], Defaults[index]);
        }
        public static bool SetBinding(int index, string key)
        {
            ValidateIndex(index);
            var control = Keyboard.current == null ? null : Keyboard.current.TryGetChildControl(key);
            if (!(control is UnityEngine.InputSystem.Controls.KeyControl) || key == "escape" ||
                key == "upArrow" || key == "downArrow" || key == "leftArrow" || key == "rightArrow") return false;
            for (var i = 0; i < Names.Length; i++)
                if (i != index && string.Equals(Binding(i), key, StringComparison.OrdinalIgnoreCase)) return false;
            PlayerPrefs.SetString(Prefix + "Key." + Names[index], key);
            SaveAndNotify();
            return true;
        }
        public static void ResetBindings()
        {
            foreach (var name in Names) PlayerPrefs.DeleteKey(Prefix + "Key." + name);
            SaveAndNotify();
        }
        public static IReadOnlyList<Vector2Int> Resolutions(bool fullscreen)
        {
            if (!fullscreen) return WindowSizes;
            var result = new List<Vector2Int>();
            foreach (var resolution in Screen.resolutions)
            {
                var size = new Vector2Int(resolution.width, resolution.height);
                if (!result.Contains(size)) result.Add(size);
            }
            if (result.Count == 0) result.Add(new Vector2Int(Screen.width, Screen.height));
            return result;
        }
        public static void ApplyDisplay(int width, int height, bool fullscreen)
        {
            if (width <= 0 || height <= 0) throw new ArgumentOutOfRangeException(nameof(width));
#if !UNITY_EDITOR
            Screen.SetResolution(width, height, fullscreen ? FullScreenMode.ExclusiveFullScreen : FullScreenMode.Windowed);
#endif
        }
        public static void ConfirmDisplay(int width, int height, bool fullscreen)
        {
            PlayerPrefs.SetInt(Prefix + "Width", width);
            PlayerPrefs.SetInt(Prefix + "Height", height);
            PlayerPrefs.SetInt(Prefix + "Fullscreen", fullscreen ? 1 : 0);
            SaveAndNotify();
        }
        private static void ValidateIndex(int index)
        {
            if (index < 0 || index >= Names.Length) throw new ArgumentOutOfRangeException(nameof(index));
        }
        private static void ApplyAudio() => AudioListener.volume = MasterVolume;
        private static void ApplyPerformance()
        {
            QualitySettings.vSyncCount = VSync ? 1 : 0;
            Application.targetFrameRate = FrameLimit;
        }
        private static void SaveAndNotify()
        {
            PlayerPrefs.Save();
            Changed?.Invoke();
        }
    }

}
