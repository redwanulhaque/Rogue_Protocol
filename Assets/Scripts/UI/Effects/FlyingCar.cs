using UnityEngine;
using UnityEngine.UI;

namespace RogueProtocol.UI.Effects
{
    /// <summary>
    /// Flies a hover-car sprite (drawn facing right) along a curved path in its parent's
    /// fractional space (0,0 bottom-left, 1,1 top-right), looping forever.
    /// The nose follows the direction of travel, the body bobs and pitches gently, a light
    /// trail stretches with on-screen speed, and scale + haze fake depth. Ends of the path
    /// that are on screen fade in/out (cars appearing from or vanishing into the fog);
    /// ends that are off screen don't need to.
    /// </summary>
    [RequireComponent(typeof(RectTransform))]
    public class FlyingCar : MonoBehaviour
    {
        [Header("Path (quadratic Bezier, parent fractions)")]
        [SerializeField] private Vector2 from;
        [SerializeField] private Vector2 control;
        [SerializeField] private Vector2 to;
        [SerializeField] private float duration = 12f;
        [Range(0f, 1f)] [SerializeField] private float startOffset;
        [Tooltip("Random extra wait (seconds) between loops, so traffic doesn't look clockwork.")]
        [SerializeField] private float maxPause = 3f;

        [Header("Depth")]
        [Tooltip("Scale at the start and end of the path.")]
        [SerializeField] private Vector2 scaleRange = Vector2.one;
        [Tooltip(">1 starts slow and speeds up (approaching); <1 starts fast and slows (receding).")]
        [SerializeField] private float easeExponent = 1f;
        [SerializeField] private float maxAlpha = 1f;
        [Tooltip("Colour the car fades towards when small/far away.")]
        [SerializeField] private Color hazeColor = new Color(0.45f, 0.55f, 0.72f);

        [Header("Motion feel")]
        [SerializeField] private float bobPixels = 4f;
        [SerializeField] private float bobSpeed = 1.3f;
        [SerializeField] private float maxTiltDegrees = 14f;

        [Header("Trail")]
        [SerializeField] private RectTransform trail;
        [Tooltip("Trail length in canvas pixels per (canvas pixel / second) of speed.")]
        [SerializeField] private float trailPerSpeed = 0.9f;
        [SerializeField] private float maxTrailLength = 420f;

        [Header("Lights")]
        [Tooltip("Head/tail-light glows (children). Shrink less than the car so distant cars still read as lights.")]
        [SerializeField] private Graphic[] lights;

        private RectTransform _rt;
        private RectTransform _parent;
        private Graphic _body;
        private Graphic _trailGraphic;
        private float _seed;
        private int _loop = -1;
        private float _pause;

        public void Configure(Vector2 start, Vector2 bend, Vector2 end, float seconds, float offset,
            Vector2 scales, float exponent, float alpha, RectTransform trailRect, Graphic[] lightGlows)
        {
            from = start;
            control = bend;
            to = end;
            duration = seconds;
            startOffset = offset;
            scaleRange = scales;
            easeExponent = exponent;
            maxAlpha = alpha;
            trail = trailRect;
            lights = lightGlows;
        }

        private void Awake()
        {
            _rt = (RectTransform)transform;
            _parent = _rt.parent as RectTransform;
            _body = GetComponent<Graphic>();
            if (trail != null) _trailGraphic = trail.GetComponent<Graphic>();
            _seed = Random.Range(0f, 100f);
        }

        private void Update()
        {
            float t = Time.unscaledTime;
            float cycle = duration + maxPause;
            float raw = t / cycle + startOffset;
            int loop = Mathf.FloorToInt(raw);
            if (loop != _loop)
            {
                _loop = loop;
                _pause = Random.Range(0f, maxPause);
            }

            // Time within this loop: fly for `duration`, then sit hidden for the pause.
            float local = (raw - loop) * cycle - _pause;
            if (local < 0f || local > duration)
            {
                SetVisible(0f);
                return;
            }

            float p = local / duration;
            float u = Mathf.Pow(p, easeExponent);

            Vector2 size = _parent != null ? _parent.rect.size : new Vector2(1920f, 1080f);
            Vector2 pos = Bezier(u);
            _rt.anchorMin = _rt.anchorMax = pos;

            // Velocity in canvas pixels per second (accounting for easing).
            float du = easeExponent * Mathf.Pow(Mathf.Max(p, 0.001f), easeExponent - 1f) / duration;
            Vector2 vel = Vector2.Scale(BezierTangent(u), size) * du;
            float speed = vel.magnitude;

            bool goingLeft = vel.x < 0f;
            // Angle of travel, measured so a right-facing sprite (flipped when going left) points along it.
            float angle = Mathf.Atan2(vel.y, Mathf.Abs(vel.x)) * Mathf.Rad2Deg * (goingLeft ? -1f : 1f);
            angle = Mathf.Clamp(angle, -maxTiltDegrees, maxTiltDegrees);
            // Gentle hover pitch on top of the travel angle.
            angle += 1.5f * Mathf.Sin(t * bobSpeed * 0.8f + _seed);

            float s = Mathf.Lerp(scaleRange.x, scaleRange.y, u);
            _rt.localScale = new Vector3(goingLeft ? -s : s, s, 1f);
            _rt.localRotation = Quaternion.Euler(0f, 0f, angle);
            _rt.anchoredPosition = new Vector2(0f, bobPixels * s * Mathf.Sin(t * bobSpeed + _seed));

            // Fade only at path ends that are visible on screen.
            const float fadeSpan = 0.18f;
            float fadeIn = OnScreen(from) ? Smooth01(p / fadeSpan) : 1f;
            float fadeOut = OnScreen(to) ? Smooth01((1f - p) / fadeSpan) : 1f;
            SetVisible(maxAlpha * fadeIn * fadeOut, s);

            if (lights != null)
            {
                // Effective size ~ sqrt(scale): far cars become mostly a pair of lights.
                float ls = 1f / Mathf.Sqrt(Mathf.Max(s, 0.05f));
                foreach (var l in lights)
                    if (l != null) l.rectTransform.localScale = new Vector3(ls, ls, 1f);
            }

            if (trail != null)
            {
                // Trail is a child, so it inherits rotation/flip. Its length is in the car's
                // local units, so divide out the scale to keep it tied to real speed.
                float len = Mathf.Min(speed * trailPerSpeed, maxTrailLength) / Mathf.Max(s, 0.05f);
                var sd = trail.sizeDelta;
                sd.x = len;
                trail.sizeDelta = sd;
            }
        }

        private void SetVisible(float alpha, float scale = 1f)
        {
            // Smaller = further away = more haze.
            float haze = Mathf.Clamp01(1f - scale) * 0.5f;
            if (_body != null)
            {
                var c = Color.Lerp(Color.white, hazeColor, haze);
                c.a = alpha;
                _body.color = c;
            }
            if (_trailGraphic != null)
            {
                var c = _trailGraphic.color;
                c.a = alpha * Mathf.Lerp(0.85f, 0.5f, haze);
                _trailGraphic.color = c;
            }
            if (lights != null)
            {
                // Lights cut through the haze, with a slight pulse.
                float pulse = 0.85f + 0.15f * Mathf.Sin(Time.unscaledTime * 9f + _seed);
                foreach (var l in lights)
                {
                    if (l == null) continue;
                    var c = l.color;
                    c.a = alpha * pulse;
                    l.color = c;
                }
            }
        }

        private Vector2 Bezier(float u)
        {
            float a = 1f - u;
            return a * a * from + 2f * a * u * control + u * u * to;
        }

        private Vector2 BezierTangent(float u) => 2f * (1f - u) * (control - from) + 2f * u * (to - control);

        private static bool OnScreen(Vector2 f) => f.x > 0f && f.x < 1f && f.y > 0f && f.y < 1f;

        private static float Smooth01(float x)
        {
            x = Mathf.Clamp01(x);
            return x * x * (3f - 2f * x);
        }
    }
}
