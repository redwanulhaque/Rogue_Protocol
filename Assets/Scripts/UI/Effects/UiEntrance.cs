using UnityEngine;

namespace RogueProtocol.UI.Effects
{
    /// <summary>
    /// Glitchy entrance for a UI element when the scene opens: after a delay it flickers in
    /// while sliding from an offset into place.
    /// </summary>
    [RequireComponent(typeof(CanvasGroup))]
    public class UiEntrance : MonoBehaviour
    {
        [SerializeField] private float delay = 0.2f;
        [SerializeField] private float duration = 0.4f;
        [SerializeField] private Vector2 fromOffset = new Vector2(-60f, 0f);

        private CanvasGroup _group;
        private RectTransform _rt;
        private Vector2 _home;
        private float _start;

        public void Configure(float startDelay, Vector2 offset, float seconds = 0.4f)
        {
            delay = startDelay;
            fromOffset = offset;
            duration = seconds;
        }

        private void Awake()
        {
            _group = GetComponent<CanvasGroup>();
            _rt = (RectTransform)transform;
            _home = _rt.anchoredPosition;
            _group.alpha = 0f;
        }

        private void Start() => _start = Time.unscaledTime + delay;

        private void Update()
        {
            float t = Time.unscaledTime - _start;
            if (t < 0f) return;
            float p = Mathf.Clamp01(t / duration);
            float ease = 1f - Mathf.Pow(1f - p, 3f);

            // Hard flicker for the first few frames, with a sideways jitter.
            bool glitch = t < 0.15f;
            bool visible = !glitch || Mathf.FloorToInt(t / 0.035f) % 2 == 0;
            _group.alpha = visible ? ease : 0f;
            var jitter = glitch ? new Vector2(Random.Range(-12f, 12f), 0f) : Vector2.zero;
            _rt.anchoredPosition = _home + fromOffset * (1f - ease) + jitter;

            if (p >= 1f)
            {
                _group.alpha = 1f;
                _rt.anchoredPosition = _home;
                enabled = false;
            }
        }
    }
}
