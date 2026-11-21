using UnityEngine;
using UnityEngine.UI;

namespace RogueProtocol.UI.Effects
{
    /// <summary>
    /// Digital-billboard glitch over a region of the background art. Every few seconds a
    /// burst of horizontal slices of the sign is redrawn shifted sideways with a cyan/magenta
    /// colour split; between bursts a faint refresh bar rolls down the panel.
    /// Place this on a RectTransform that exactly covers the sign; sourceUV is the same
    /// region in the texture's 0..1 UV space.
    /// </summary>
    [RequireComponent(typeof(RectTransform))]
    public class SignGlitch : MonoBehaviour
    {
        [SerializeField] private Texture source;
        [SerializeField] private Rect sourceUV;
        [SerializeField] private Vector2 burstInterval = new Vector2(3f, 9f);
        [SerializeField] private Vector2 burstLength = new Vector2(0.12f, 0.35f);
        [SerializeField] private float maxShiftPixels = 10f;
        [SerializeField] private int slices = 3;

        [Header("Refresh bar")]
        [SerializeField] private Sprite barSprite;
        [SerializeField] private Color barColor = new Color(0.6f, 0.95f, 1f, 0.18f);
        [SerializeField] private float barPeriod = 3.5f;

        private RawImage[] _slices;
        private Image _bar;
        private float _nextBurst;
        private float _burstEnd;
        private float _nextReshuffle;
        private float _seed;

        public void Configure(Texture tex, Rect uv, Sprite bar, Color barTint, float rateScale)
        {
            source = tex;
            sourceUV = uv;
            barSprite = bar;
            barColor = barTint;
            burstInterval /= Mathf.Max(rateScale, 0.01f);
        }

        private void Awake()
        {
            _seed = Random.Range(0f, 10f);
            _slices = new RawImage[slices * 2];
            for (int i = 0; i < _slices.Length; i++)
            {
                var go = new GameObject($"Slice_{i}", typeof(RectTransform));
                go.transform.SetParent(transform, false);
                var raw = go.AddComponent<RawImage>();
                raw.texture = source;
                raw.raycastTarget = false;
                raw.enabled = false;
                _slices[i] = raw;
            }

            if (barSprite != null)
            {
                var go = new GameObject("RefreshBar", typeof(RectTransform));
                go.transform.SetParent(transform, false);
                _bar = go.AddComponent<Image>();
                _bar.sprite = barSprite;
                _bar.raycastTarget = false;
                _bar.color = barColor;
            }

            _nextBurst = Time.unscaledTime + Random.Range(0.5f, burstInterval.y);
        }

        /// <summary>Glitch right now for the given time (used by the opening animation).</summary>
        public void Burst(float seconds)
        {
            _burstEnd = Time.unscaledTime + seconds;
            _nextReshuffle = 0f;
        }

        private void Update()
        {
            float t = Time.unscaledTime;

            if (t >= _nextBurst)
            {
                _burstEnd = t + Random.Range(burstLength.x, burstLength.y);
                _nextBurst = _burstEnd + Random.Range(burstInterval.x, burstInterval.y);
                _nextReshuffle = 0f;
            }

            bool glitching = t < _burstEnd;
            if (glitching && t >= _nextReshuffle)
            {
                _nextReshuffle = t + Random.Range(0.03f, 0.07f); // jumpy, not smooth
                Reshuffle();
            }
            else if (!glitching)
            {
                foreach (var s in _slices) s.enabled = false;
            }

            if (_bar != null)
            {
                float p = Mathf.Repeat(t / barPeriod + _seed, 1f);
                float y = 1.1f - p * 1.2f;
                var rt = _bar.rectTransform;
                rt.anchorMin = new Vector2(0f, y - 0.05f);
                rt.anchorMax = new Vector2(1f, y + 0.05f);
                rt.offsetMin = rt.offsetMax = Vector2.zero;
                var c = barColor;
                c.a *= glitching ? 2.5f : 1f;
                _bar.color = c;
            }
        }

        private void Reshuffle()
        {
            for (int i = 0; i < slices; i++)
            {
                float h = Random.Range(0.04f, 0.18f);
                float y = Random.Range(0f, 1f - h);
                float shift = Random.Range(-maxShiftPixels, maxShiftPixels);
                bool show = Random.value < 0.8f;
                PlaceSlice(_slices[i * 2], y, h, shift, new Color(0.3f, 1f, 1f, 0.75f), show);
                PlaceSlice(_slices[i * 2 + 1], y, h, -shift * 0.6f, new Color(1f, 0.25f, 0.8f, 0.6f), show);
            }
        }

        private void PlaceSlice(RawImage raw, float y, float h, float shift, Color color, bool show)
        {
            raw.enabled = show;
            if (!show) return;
            var rt = raw.rectTransform;
            rt.anchorMin = new Vector2(0f, y);
            rt.anchorMax = new Vector2(1f, y + h);
            rt.offsetMin = rt.offsetMax = new Vector2(shift, 0f);
            raw.uvRect = new Rect(sourceUV.x, sourceUV.y + y * sourceUV.height, sourceUV.width, h * sourceUV.height);
            raw.color = color;
        }
    }
}
