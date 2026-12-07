using System.Collections;
using RogueProtocol.Core;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace RogueProtocol.Audio
{
    /// <summary>
    /// Looping menu music. Lives in the intro scene, fades in, and keeps playing (without
    /// restarting) through the menu scenes. Fades out and removes itself when a scene listed
    /// in <see cref="stopInScenes"/> loads (gameplay by default). Coming back to the intro
    /// while it is still playing doesn't restart it. Coming back to any other menu after it was
    /// stopped (e.g. leaving the training arena) starts it again, fading in.
    /// </summary>
    [RequireComponent(typeof(AudioSource))]
    public class MenuMusic : MonoBehaviour
    {
        [SerializeField] private AudioClip clip;
        [Range(0f, 1f)] [SerializeField] private float volume = 0.6f;
        [SerializeField] private float fadeInSeconds = 2.5f;
        [SerializeField] private float fadeOutSeconds = 0.8f;
        [SerializeField] private string[] stopInScenes = { SceneNames.Gameplay };

        private static MenuMusic _current;
        private static bool _held;
        // The music as first set up (in the intro), so it can come back after a scene that stopped it.
        private static AudioClip _rememberedClip;
        private static float _rememberedVolume, _rememberedFadeIn, _rememberedFadeOut;
        private static string[] _rememberedStops;

        // Domain reload is disabled in this project, so clear the statics between Play sessions.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            _current = null;
            _held = false;
            _rememberedClip = null;
            SceneManager.sceneLoaded -= ReviveInMenus;      // (statics survive between Play sessions: no doubles)
            SceneManager.sceneLoaded += ReviveInMenus;
        }

        /// <summary>
        /// Back in a menu after the music was stopped (e.g. returning from the training arena): start it again, fading
        /// in. The intro is left alone: it has its own music object, which holds until the opening's cue.
        /// </summary>
        private static void ReviveInMenus(Scene scene, LoadSceneMode mode)
        {
            // Only a scene change counts: a scene loaded next to the current one (a training kit) isn't a menu.
            if (mode == LoadSceneMode.Additive) return;
            if (_current != null || _rememberedClip == null || scene.name == SceneNames.Intro) return;
            if (StopsIn(scene.name, _rememberedStops)) return;
            var go = new GameObject("MenuMusic");
            go.SetActive(false);                             // set it up before its Awake runs
            go.AddComponent<AudioSource>();
            var music = go.AddComponent<MenuMusic>();
            music.clip = _rememberedClip;
            music.volume = _rememberedVolume;
            music.fadeInSeconds = _rememberedFadeIn;
            music.fadeOutSeconds = _rememberedFadeOut;
            music.stopInScenes = _rememberedStops;
            go.SetActive(true);
        }

        /// <summary>The training arena always stops it (it has its own room tone), and so do the campaign's screens
        /// (they have their own music, CampaignMusic), even if a list saved in a scene still holds an old scene name.</summary>
        private static bool StopsIn(string sceneName, string[] stops) =>
            sceneName == SceneNames.Gameplay || CampaignMusic.PlaysIn(sceneName) ||
            (stops != null && System.Array.IndexOf(stops, sceneName) >= 0);

        /// <summary>
        /// Keep the music from starting on its own (call from Awake; the music starts in Start).
        /// Something must then call <see cref="Release"/>, e.g. the opening at its cue.
        /// </summary>
        public static void Hold() => _held = true;

        /// <summary>Start held music now, fading in over <paramref name="fadeSeconds"/>.</summary>
        public static void Release(float fadeSeconds)
        {
            _held = false;
            if (_current != null) _current.BeginPlayback(fadeSeconds);
        }
        private AudioSource _source;
        private Coroutine _fade;
        private float _level; // 0..1 fade, times the clip volume and the Music setting

        public void Configure(AudioClip music, float level)
        {
            clip = music;
            volume = level;
        }

        private void Awake()
        {
            if (_current != null && _current != this)
            {
                // Music already running from an earlier visit; keep that one.
                Destroy(gameObject);
                return;
            }
            _current = this;
            DontDestroyOnLoad(gameObject);
            if (clip != null)
            {
                _rememberedClip = clip;
                _rememberedVolume = volume;
                _rememberedFadeIn = fadeInSeconds;
                _rememberedFadeOut = fadeOutSeconds;
                _rememberedStops = stopInScenes;
            }

            _source = GetComponent<AudioSource>();
            _source.clip = clip;
            _source.loop = true;
            _source.playOnAwake = false;
            _source.spatialBlend = 0f;
            _source.volume = 0f;

            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        private void Start()
        {
            if (!_held) BeginPlayback(fadeInSeconds);
        }

        private void BeginPlayback(float fadeSeconds)
        {
            if (_source == null || _source.isPlaying) return;
            _source.Play();
            if (_fade != null) StopCoroutine(_fade);
            _fade = StartCoroutine(FadeTo(1f, fadeSeconds, false));
        }

        private void OnDestroy()
        {
            if (_current != this) return;
            _current = null;
            SceneManager.sceneLoaded -= OnSceneLoaded;
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (!StopsIn(scene.name, stopInScenes)) return;
            if (_fade != null) StopCoroutine(_fade);
            _fade = StartCoroutine(FadeTo(0f, fadeOutSeconds, true));
        }

        private void Update()
        {
            if (_source != null) _source.volume = volume * GameSettings.MusicVolume * _level;
        }

        private IEnumerator FadeTo(float target, float seconds, bool destroyAfter)
        {
            float start = _level;
            for (float t = 0f; t < seconds; t += Time.unscaledDeltaTime)
            {
                _level = Mathf.Lerp(start, target, t / seconds);
                yield return null;
            }
            _level = target;
            if (destroyAfter) Destroy(gameObject);
        }
    }
}
