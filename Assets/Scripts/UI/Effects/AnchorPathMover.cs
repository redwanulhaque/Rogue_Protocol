using UnityEngine;
using UnityEngine.UI;

namespace RogueProtocol.UI.Effects
{
    /// <summary>
    /// Moves a UI element along a straight line in its parent's fractional space
    /// (0,0 bottom-left, 1,1 top-right), looping forever. Used for flying cars and road
    /// traffic painted over the background art. Scale and an easing exponent fake depth.
    /// </summary>
    [RequireComponent(typeof(RectTransform))]
    public class AnchorPathMover : MonoBehaviour
    {
        [SerializeField] private Vector2 from;
        [SerializeField] private Vector2 to;
        [SerializeField] private float duration = 20f;
        [Range(0f, 1f)] [SerializeField] private float startOffset;
        [Tooltip("Scale at the start and end of the path.")]
        [SerializeField] private Vector2 scaleRange = Vector2.one;
        [Tooltip(">1 starts slow and speeds up (approaching); <1 starts fast and slows (receding).")]
        [SerializeField] private float easeExponent = 1f;
        [SerializeField] private float maxAlpha = 1f;

        [Header("Extras")]
        [Tooltip("Mirror the sprite when travelling left (for sprites drawn facing right).")]
        [SerializeField] private bool autoFlip = true;
        [Tooltip("Vertical hover wobble, in canvas pixels.")]
        [SerializeField] private float bobPixels;
        [SerializeField] private float bobSpeed = 1.5f;

        private RectTransform _rt;
        private Graphic _graphic;
        private float _bobSeed;

        public void Configure(Vector2 start, Vector2 end, float seconds, float offset,
            Vector2 scales, float exponent, float alpha, bool flip = true, float bob = 0f)
        {
            from = start;
            to = end;
            duration = seconds;
            startOffset = offset;
            scaleRange = scales;
            easeExponent = exponent;
            maxAlpha = alpha;
            autoFlip = flip;
            bobPixels = bob;
        }

        private void Awake()
        {
            _rt = (RectTransform)transform;
            _graphic = GetComponent<Graphic>();
            _bobSeed = Random.Range(0f, 10f);
        }

        private void Update()
        {
            float p = Mathf.Repeat(Time.unscaledTime / duration + startOffset, 1f);
            float eased = Mathf.Pow(p, easeExponent);

            var pos = Vector2.LerpUnclamped(from, to, eased);
            _rt.anchorMin = _rt.anchorMax = pos;
            float bob = bobPixels * Mathf.Sin(Time.unscaledTime * bobSpeed + _bobSeed);
            _rt.anchoredPosition = new Vector2(0f, bob);

            float s = Mathf.Lerp(scaleRange.x, scaleRange.y, eased);
            float facing = autoFlip && to.x < from.x ? -1f : 1f;
            _rt.localScale = new Vector3(s * facing, s, 1f);

            if (_graphic != null)
            {
                // Fade in/out at the ends so the loop restart is invisible.
                float fade = Mathf.Clamp01(p / 0.08f) * Mathf.Clamp01((1f - p) / 0.08f);
                var c = _graphic.color;
                c.a = maxAlpha * fade;
                _graphic.color = c;
            }
        }
    }
}
