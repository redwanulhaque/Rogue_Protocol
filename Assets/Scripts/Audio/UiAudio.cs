using RogueProtocol.Core;
using UnityEngine;

namespace RogueProtocol.Audio
{
    /// <summary>
    /// Plays short 2D sound effects from a small pool of AudioSources that survives scene loads,
    /// so a button's click sound isn't cut off when the button's scene unloads.
    /// Creates itself on first use; no scene needs to contain it.
    /// </summary>
    public static class UiAudio
    {
        private const int PoolSize = 8;
        private static AudioSource[] _sources;
        private static int _next;

        public static void Play(AudioClip clip, float volume = 1f, float pitch = 1f)
        {
            if (clip == null) return;
            EnsurePool();
            var source = _sources[_next];
            _next = (_next + 1) % _sources.Length;
            source.Stop();
            source.clip = clip;
            source.volume = volume * GameSettings.EffectsVolume;
            source.pitch = pitch;
            source.Play();
        }

        public static void StopAll()
        {
            if (_sources == null || _sources[0] == null) return;
            foreach (var s in _sources) s.Stop();
        }

        private static void EnsurePool()
        {
            // Unity-null check also catches a pool destroyed when leaving Play mode.
            if (_sources != null && _sources[0] != null) return;
            var go = new GameObject("UiAudio");
            Object.DontDestroyOnLoad(go);
            _sources = new AudioSource[PoolSize];
            for (int i = 0; i < PoolSize; i++)
            {
                var s = go.AddComponent<AudioSource>();
                s.playOnAwake = false;
                s.spatialBlend = 0f;
                s.ignoreListenerPause = true;           // menu sounds still play while the game is paused
                _sources[i] = s;
            }
            _next = 0;
        }

        // Domain reload is disabled in this project; clear statics between Play sessions.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            _sources = null;
            _next = 0;
        }
    }
}
