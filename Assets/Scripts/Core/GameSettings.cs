using System;
using UnityEngine;

namespace RogueProtocol.Core
{
    /// <summary>
    /// Player options, saved between sessions (PlayerPrefs). Volumes are 0..1.
    /// Master drives the AudioListener; Music and Effects are read by MenuMusic, AmbientLoop and UiAudio.
    /// Display mode (fullscreen / windowed) is applied when set; Unity itself remembers them on the next launch.
    /// </summary>
    public static class GameSettings
    {
        private const string MasterKey = "settings.masterVolume";
        private const string MusicKey = "settings.musicVolume";
        private const string EffectsKey = "settings.effectsVolume";

        public const float DefaultMaster = 1f, DefaultMusic = 0.8f, DefaultEffects = 0.9f;

        /// <summary>Raised whenever a setting changes (audio sources re-read their volume).</summary>
        public static event Action Changed;

        private static float _master = DefaultMaster, _music = DefaultMusic, _effects = DefaultEffects;

        public static float MasterVolume
        {
            get => _master;
            set { _master = Mathf.Clamp01(value); AudioListener.volume = _master; Save(MasterKey, _master); }
        }

        public static float MusicVolume
        {
            get => _music;
            set { _music = Mathf.Clamp01(value); Save(MusicKey, _music); }
        }

        public static float EffectsVolume
        {
            get => _effects;
            set { _effects = Mathf.Clamp01(value); Save(EffectsKey, _effects); }
        }

        public static bool Fullscreen => Screen.fullScreenMode != FullScreenMode.Windowed;

        /// <summary>
        /// Borderless fullscreen at the monitor's own resolution, or a window at three quarters of it.
        /// </summary>
        public static void SetFullscreen(bool fullscreen)
        {
            var native = Screen.mainWindowDisplayInfo;
            int w = native.width > 0 ? native.width : Screen.currentResolution.width;
            int h = native.height > 0 ? native.height : Screen.currentResolution.height;
            if (fullscreen) Screen.SetResolution(w, h, FullScreenMode.FullScreenWindow);
            else Screen.SetResolution(Mathf.RoundToInt(w * 0.75f), Mathf.RoundToInt(h * 0.75f), FullScreenMode.Windowed);
            Notify();
        }

        public static void ResetToDefaults()
        {
            MasterVolume = DefaultMaster;
            MusicVolume = DefaultMusic;
            EffectsVolume = DefaultEffects;
        }

        /// <summary>Load the saved options before the first scene (and on each Play, as domain reload is off).</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Load()
        {
            _master = PlayerPrefs.GetFloat(MasterKey, DefaultMaster);
            _music = PlayerPrefs.GetFloat(MusicKey, DefaultMusic);
            _effects = PlayerPrefs.GetFloat(EffectsKey, DefaultEffects);
            AudioListener.volume = _master;
        }

        private static void Save(string key, float value)
        {
            PlayerPrefs.SetFloat(key, value);
            Notify();
        }

        /// <summary>Write the options to disk now (the settings screen calls this when it closes; Unity also does on quit).</summary>
        public static void Flush() => PlayerPrefs.Save();

        private static void Notify() => Changed?.Invoke();
    }
}
