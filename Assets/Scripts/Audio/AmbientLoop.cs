using System.Collections;
using RogueProtocol.Core;
using RogueProtocol.UI.Effects;
using UnityEngine;

namespace RogueProtocol.Audio
{
    /// <summary>
    /// Looping background ambience for one scene (e.g. rain on the title screen). Follows the Effects volume.
    /// Fades in on start and fades out when a scene transition begins, instead of cutting off.
    /// </summary>
    [RequireComponent(typeof(AudioSource))]
    public class AmbientLoop : MonoBehaviour
    {
        [SerializeField] private AudioClip clip;
        [Range(0f, 1f)] [SerializeField] private float volume = 0.35f;
        [SerializeField] private float fadeInSeconds = 3f;
        [SerializeField] private float fadeOutSeconds = 0.35f;

        private AudioSource _source;
        private Coroutine _fade;
        private float _level; // 0..1 fade, times the clip volume and the Effects setting

        public void Configure(AudioClip loop, float level)
        {
            clip = loop;
            volume = level;
        }

        private void Awake()
        {
            _source = GetComponent<AudioSource>();
            _source.clip = clip;
            _source.loop = true;
            _source.playOnAwake = false;
            _source.spatialBlend = 0f;
            _source.volume = 0f;
        }

        private void OnEnable() => ScreenFader.TransitionStarted += OnTransition;
        private void OnDisable() => ScreenFader.TransitionStarted -= OnTransition;

        private void Start()
        {
            // Start somewhere random in the loop so it never sounds like it "begins".
            if (clip != null) _source.time = Random.Range(0f, clip.length * 0.9f);
            _source.Play();
            _fade = StartCoroutine(FadeTo(1f, fadeInSeconds));
        }

        private void OnTransition(float seconds)
        {
            if (_fade != null) StopCoroutine(_fade);
            _fade = StartCoroutine(FadeTo(0f, Mathf.Min(fadeOutSeconds, seconds)));
        }

        private void Update() => _source.volume = volume * GameSettings.EffectsVolume * _level;

        private IEnumerator FadeTo(float target, float seconds)
        {
            float start = _level;
            for (float t = 0f; t < seconds; t += Time.unscaledDeltaTime)
            {
                _level = Mathf.Lerp(start, target, t / seconds);
                yield return null;
            }
            _level = target;
        }
    }
}
