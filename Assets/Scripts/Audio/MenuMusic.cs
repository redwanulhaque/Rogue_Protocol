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
    /// while it is still playing doesn't restart it.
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

        // Domain reload is disabled in this project, so clear the statics between Play sessions.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            _current = null;
            _held = false;
        }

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
            _fade = StartCoroutine(FadeTo(volume, fadeSeconds, false));
        }

        private void OnDestroy()
        {
            if (_current != this) return;
            _current = null;
            SceneManager.sceneLoaded -= OnSceneLoaded;
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (System.Array.IndexOf(stopInScenes, scene.name) < 0) return;
            if (_fade != null) StopCoroutine(_fade);
            _fade = StartCoroutine(FadeTo(0f, fadeOutSeconds, true));
        }

        private IEnumerator FadeTo(float target, float seconds, bool destroyAfter)
        {
            float start = _source.volume;
            for (float t = 0f; t < seconds; t += Time.unscaledDeltaTime)
            {
                _source.volume = Mathf.Lerp(start, target, t / seconds);
                yield return null;
            }
            _source.volume = target;
            if (destroyAfter) Destroy(gameObject);
        }
    }
}
