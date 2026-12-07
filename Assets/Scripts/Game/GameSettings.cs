using System.Collections.Generic;
using UnityEngine;

namespace Ghastly
{
    /// <summary>
    /// The player's options, kept in PlayerPrefs and applied at startup: master / music / effects volume, screen shake,
    /// flashing (the club strobe and the manor lightning), fullscreen, resolution and vsync. Edited from
    /// <see cref="OptionsPage"/> (the title menu and the pause menu share it). Boot also starts the pause menu and
    /// progress tracking, so no scene needs wiring for any of it.
    /// </summary>
    public static class GameSettings
    {
        /// <summary>Where every volume starts on a first launch (no saved options yet): half way.</summary>
        public const float DefaultVolume = 0.5f;
        public static float Master = DefaultVolume, MusicVolume = DefaultVolume, EffectsVolume = DefaultVolume;
        /// <summary>0 off, 1 reduced, 2 full.</summary>
        public static int Shake = 2, Flashing = 2;
        public static bool VSync = true;

        public static readonly string[] LevelNames = { "OFF", "REDUCED", "FULL" };
        static readonly float[] ShakeScales = { 0f, 0.4f, 1f };
        static readonly float[] StrobeLevels = { 0f, 0.35f, 0.75f };      // ClubAtmosphere.StrobeIntensity's default is 0.75
        static readonly float[] LightningLevels = { 0f, 0.4f, 0.8f };     // ManorAtmosphere.LightningIntensity's default is 0.8
        const float SfxBase = 0.8f;                                       // Sfx.Volume's default

        /// <summary>Multiplier for every camera shake.</summary>
        public static float ShakeScale => ShakeScales[Mathf.Clamp(Shake, 0, 2)];

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Boot()
        {
            Load();
            Apply();
            Progress.Hook();
            PauseMenu.Ensure();
        }

        public static void Load()
        {
            Master = PlayerPrefs.GetFloat("opt.master", DefaultVolume);
            MusicVolume = PlayerPrefs.GetFloat("opt.music", DefaultVolume);
            EffectsVolume = PlayerPrefs.GetFloat("opt.effects", DefaultVolume);
            Shake = PlayerPrefs.GetInt("opt.shake", 2);
            Flashing = PlayerPrefs.GetInt("opt.flashing", 2);
            VSync = PlayerPrefs.GetInt("opt.vsync", 1) == 1;
        }

        public static void Save()
        {
            PlayerPrefs.SetFloat("opt.master", Master);
            PlayerPrefs.SetFloat("opt.music", MusicVolume);
            PlayerPrefs.SetFloat("opt.effects", EffectsVolume);
            PlayerPrefs.SetInt("opt.shake", Shake);
            PlayerPrefs.SetInt("opt.flashing", Flashing);
            PlayerPrefs.SetInt("opt.vsync", VSync ? 1 : 0);
            PlayerPrefs.Save();
        }

        /// <summary>Push the options into the game (cheap; called on every change).</summary>
        public static void Apply()
        {
            AudioListener.volume = Mathf.Clamp01(Master);
            Music.UserVolume = Mathf.Clamp01(MusicVolume);
            Sfx.Volume = SfxBase * Mathf.Clamp01(EffectsVolume);
            ClubAtmosphere.StrobeIntensity = StrobeLevels[Mathf.Clamp(Flashing, 0, 2)];
            ManorAtmosphere.LightningIntensity = LightningLevels[Mathf.Clamp(Flashing, 0, 2)];
            QualitySettings.vSyncCount = VSync ? 1 : 0;
            if (!VSync) Application.targetFrameRate = 120;
            else Application.targetFrameRate = -1;
        }

        // ---------------- Display ----------------
        // The player keeps the window mode and resolution itself between runs, so these only change them on request.

        public static bool Fullscreen => Screen.fullScreenMode != FullScreenMode.Windowed;

        public static void SetFullscreen(bool on)
        {
            var mode = on ? FullScreenMode.FullScreenWindow : FullScreenMode.Windowed;
            if (on)
            {
                var native = Screen.currentResolution;
                Screen.SetResolution(native.width, native.height, mode);
            }
            else Screen.fullScreenMode = mode;
        }

        /// <summary>Distinct resolutions the display offers, smallest first.</summary>
        public static List<Vector2Int> Resolutions()
        {
            var list = new List<Vector2Int>();
            foreach (var r in Screen.resolutions)
            {
                var v = new Vector2Int(r.width, r.height);
                if (v.x >= 960 && !list.Contains(v)) list.Add(v);
            }
            if (list.Count == 0) list.Add(new Vector2Int(Screen.width, Screen.height));
            list.Sort((a, b) => a.x != b.x ? a.x.CompareTo(b.x) : a.y.CompareTo(b.y));
            return list;
        }

        public static int CurrentResolutionIndex(List<Vector2Int> list)
        {
            int best = 0; float bestD = float.MaxValue;
            for (int i = 0; i < list.Count; i++)
            {
                float d = Mathf.Abs(list[i].x - Screen.width) + Mathf.Abs(list[i].y - Screen.height);
                if (d < bestD) { bestD = d; best = i; }
            }
            return best;
        }

        public static void SetResolution(Vector2Int r) => Screen.SetResolution(r.x, r.y, Screen.fullScreenMode);
    }
}
