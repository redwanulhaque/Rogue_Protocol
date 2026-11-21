using UnityEngine;
using UnityEngine.UI;

namespace RogueProtocol.UI.Effects
{
    /// <summary>
    /// Every few seconds the text glitches for a moment: it jumps sideways and splits into
    /// cyan and magenta copies. Works on any legacy UI Text.
    /// </summary>
    [RequireComponent(typeof(Text))]
    public class GlitchText : MonoBehaviour
    {
        [SerializeField] private Vector2 interval = new Vector2(2.5f, 6f);
        [SerializeField] private Vector2 length = new Vector2(0.12f, 0.3f);
        [SerializeField] private float maxShift = 10f;

        private Text _text;
        private Text _cyan, _magenta;
        private RectTransform _rt;
        private Vector2 _home;
        private float _nextBurst, _burstEnd, _nextJump;

        private void Awake()
        {
            _text = GetComponent<Text>();
            _rt = _text.rectTransform;
            _home = _rt.anchoredPosition;
            _cyan = MakeCopy("Cyan", new Color(0.2f, 1f, 1f, 0.7f));
            _magenta = MakeCopy("Magenta", new Color(1f, 0.2f, 0.75f, 0.7f));
            _nextBurst = Time.unscaledTime + Random.Range(1f, interval.y);
        }

        private Text MakeCopy(string name, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(transform, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
            var copy = go.AddComponent<Text>();
            copy.font = _text.font;
            copy.fontSize = _text.fontSize;
            copy.fontStyle = _text.fontStyle;
            copy.alignment = _text.alignment;
            copy.horizontalOverflow = _text.horizontalOverflow;
            copy.verticalOverflow = _text.verticalOverflow;
            copy.raycastTarget = false;
            copy.color = color;
            copy.enabled = false;
            return copy;
        }

        private void Update()
        {
            float t = Time.unscaledTime;
            if (t >= _nextBurst)
            {
                _burstEnd = t + Random.Range(length.x, length.y);
                _nextBurst = _burstEnd + Random.Range(interval.x, interval.y);
                _nextJump = 0f;
            }

            bool glitching = t < _burstEnd;
            if (glitching && t >= _nextJump)
            {
                _nextJump = t + Random.Range(0.03f, 0.06f);
                _rt.anchoredPosition = _home + new Vector2(Random.Range(-maxShift, maxShift), Random.Range(-2f, 2f));
                float split = Random.Range(3f, maxShift);
                foreach (var copy in new[] { _cyan, _magenta })
                {
                    copy.text = _text.text;
                    copy.enabled = Random.value < 0.85f;
                    split = -split;
                    copy.rectTransform.offsetMin = copy.rectTransform.offsetMax = new Vector2(split, 0f);
                }
            }
            else if (!glitching && _cyan.enabled)
            {
                _rt.anchoredPosition = _home;
                _cyan.enabled = _magenta.enabled = false;
            }
        }
    }
}
