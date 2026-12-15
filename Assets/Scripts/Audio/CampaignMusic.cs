using System.Collections;
using System.Collections.Generic;
using RogueProtocol.Core;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace RogueProtocol.Audio
{
    /// <summary>
    /// The campaign's music (Assets/Art/Campaign/Music): starts on the Chain of Command screen and keeps playing,
    /// without restarting, through the VS screen and the campaign's fights. The songs play one after another in a
    /// shuffled order: every song once before any plays again, and a new round never starts with the song that just
    /// ended. Leaving the campaign (any other scene, or the arena in another mode) fades it out and removes it; the
    /// menu music comes back there (MenuMusic). Volume follows the Music setting.
    /// </summary>
    [RequireComponent(typeof(AudioSource))]
    public class CampaignMusic : MonoBehaviour
    {
        [SerializeField] private AudioClip[] songs = new AudioClip[0];
        [Range(0f, 1f)] [SerializeField] private float volume = 0.3f;
        [SerializeField] private float fadeInSeconds = 1.5f;
        [SerializeField] private float fadeOutSeconds = 1f;

        private static CampaignMusic _current;
        private readonly List<int> _bag = new List<int>();     // songs still to play this round
        private int _last = -1;
        private AudioSource _source;
        private float _level;
        private float songVolume = 0.3f;                       // the songs' level, restored after a boss theme
        private Coroutine _fade;
        private bool _leaving;
        private bool _boss;                                    // a boss's own theme is playing, on loop

        // Domain reload is disabled in this project: clear the statics between Play sessions.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => _current = null;

        /// <summary>
        /// A boss fight's own theme in place of the shuffled songs: loops until <see cref="EndBoss"/> (the fight's
        /// scene closing). Returns false when the campaign music isn't running (the stage opened on its own).
        /// </summary>
        public static bool PlayBoss(AudioClip clip, float level)
        {
            if (_current == null || _current._source == null || clip == null) return false;
            var m = _current;
            m._boss = true;
            m.volume = level;
            m._source.clip = clip;
            m._source.loop = true;
            m._source.Play();
            return true;
        }

        /// <summary>The boss fight is over: back to the shuffled songs.</summary>
        public static void EndBoss()
        {
            var m = _current;
            if (m == null || !m._boss) return;
            m._boss = false;
            m.volume = m.songVolume;
            if (m._source == null) return;
            m._source.loop = false;
            if (!m._leaving) m.PlayNext();
        }

        public void Configure(AudioClip[] clips, float level)
        {
            songs = clips;
            volume = level;
            songVolume = level;
        }

        /// <summary>Scenes the campaign's music plays in.</summary>
        public static bool PlaysIn(string sceneName) =>
            sceneName == SceneNames.Campaign || sceneName == SceneNames.Versus ||
            (sceneName == SceneNames.Gameplay && GameSession.GameType == GameType.Campaign);

        private void Awake()
        {
            if (_current != null && _current != this)
            {
                Destroy(gameObject);                 // already playing from an earlier visit: keep that one
                return;
            }
            _current = this;
            songVolume = volume;
            DontDestroyOnLoad(gameObject);
            _source = GetComponent<AudioSource>();
            _source.loop = false;
            _source.playOnAwake = false;
            _source.spatialBlend = 0f;
            _source.volume = 0f;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        private void Start()
        {
            PlayNext();
            _fade = StartCoroutine(FadeTo(1f, fadeInSeconds, false));
        }

        private void OnDestroy()
        {
            if (_current != this) return;
            _current = null;
            SceneManager.sceneLoaded -= OnSceneLoaded;
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (mode == LoadSceneMode.Additive || _leaving || PlaysIn(scene.name)) return;
            _leaving = true;
            if (_fade != null) StopCoroutine(_fade);
            _fade = StartCoroutine(FadeTo(0f, fadeOutSeconds, true));
        }

        private void Update()
        {
            if (_source == null) return;
            _source.volume = volume * GameSettings.MusicVolume * _level;
            // A song ended: the next one (not while the game is out of focus, when the audio is paused).
            if (!_leaving && !_boss && !_source.isPlaying && Application.isFocused) PlayNext();
        }

        /// <summary>The next song from the shuffled round; a new round when every song has played.</summary>
        private void PlayNext()
        {
            if (songs == null || songs.Length == 0) return;
            if (_bag.Count == 0)
            {
                for (int i = 0; i < songs.Length; i++) if (songs[i] != null) _bag.Add(i);
                if (_bag.Count == 0) return;
                for (int i = _bag.Count - 1; i > 0; i--)
                {
                    int j = Random.Range(0, i + 1);
                    (_bag[i], _bag[j]) = (_bag[j], _bag[i]);
                }
                // Never the song that just ended twice in a row across rounds.
                if (_bag.Count > 1 && _bag[0] == _last) (_bag[0], _bag[_bag.Count - 1]) = (_bag[_bag.Count - 1], _bag[0]);
            }
            _last = _bag[0];
            _bag.RemoveAt(0);
            _source.clip = songs[_last];
            _source.Play();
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
