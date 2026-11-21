using UnityEngine;
using UnityEngine.UI;

namespace RogueProtocol.UI.Effects
{
    /// <summary>
    /// Ambient animation for the title screen: fade-in, slow camera drift on the
    /// artwork, scrolling rain layers, neon title glow with flicker, a pulsing
    /// START GAME highlight, rolling scanlines and occasional lightning.
    /// Every reference is optional; missing ones are skipped.
    /// </summary>
    public class IntroAnimator : MonoBehaviour
    {
        [Header("Fade in")]
        [SerializeField] private float fadeInDuration = 1.5f;

        [Header("Camera drift (background artwork)")]
        [SerializeField] private RectTransform background;
        [Tooltip("Base zoom keeps the edges covered while drifting.")]
        [SerializeField] private float baseZoom = 1.04f;
        [SerializeField] private float zoomAmount = 0.03f;
        [SerializeField] private float zoomPeriod = 24f;
        [SerializeField] private Vector2 driftPixels = new Vector2(14f, 6f);

        [Header("Title glow")]
        [SerializeField] private Image titleGlow;
        [SerializeField] private float glowMin = 0.10f;
        [SerializeField] private float glowMax = 0.28f;
        [SerializeField] private float glowSpeed = 1.3f;
        [Tooltip("Average flickers per second.")]
        [SerializeField] private float flickerRate = 0.25f;

        [Header("START GAME pulse")]
        [SerializeField] private Image startPulse;
        [SerializeField] private float pulseSpeed = 2.6f;

        [Header("Scrolling layers: rain, fog (RawImages with repeating textures)")]
        [SerializeField] private RawImage[] rainLayers;
        [Tooltip("UV units per second for each layer; y = fall speed, x = sideways drift.")]
        [SerializeField] private Vector2[] rainSpeeds = { new Vector2(0.05f, 0.9f), new Vector2(0.09f, 1.6f) };

        [Header("Scanlines")]
        [SerializeField] private RawImage scanlines;
        [SerializeField] private float scanlineSpeed = 0.6f;

        [Header("Lightning")]
        [SerializeField] private Image lightning;
        [SerializeField] private Vector2 lightningInterval = new Vector2(9f, 18f);
        [Tooltip("Peak opacity of the brighter of the two flashes.")]
        [SerializeField] private float lightningStrength = 0.14f;

        /// <summary>Extra zoom on top of the drift, driven by the opening animation (1 = none).</summary>
        public float SequenceZoom { get; set; } = 1f;

        /// <summary>Point of the artwork the exit dive zooms into (0..1, 0,0 = bottom-left).</summary>
        public Vector2 DiveTarget { get; set; } = new Vector2(0.5f, 0.5f);
        /// <summary>Exit dive zoom on top of everything else (1 = none).</summary>
        public float DiveZoom { get; set; } = 1f;
        /// <summary>How far the dive target has been pulled to the centre of the screen (0..1).</summary>
        public float DiveCenter { get; set; }

        private float _flickerTimer;
        private float _nextLightning;
        private float _lightningAge = 999f;

        private void Start()
        {
            ScreenFader.FadeFromBlack(fadeInDuration);
            _nextLightning = Time.unscaledTime + Random.Range(3f, 6f); // first one comes early
        }

        private void Update()
        {
            float t = Time.unscaledTime;
            float dt = Time.unscaledDeltaTime;

            AnimateBackground(t);
            AnimateTitleGlow(t, dt);
            AnimateStartPulse(t);
            AnimateRain(dt);
            AnimateScanlines(dt);
            AnimateLightning(t, dt);
        }

        private void AnimateBackground(float t)
        {
            if (background == null) return;
            float phase = t * Mathf.PI * 2f / zoomPeriod;
            float s = baseZoom + zoomAmount * (0.5f - 0.5f * Mathf.Cos(phase));
            s *= SequenceZoom;
            var drift = new Vector2(
                driftPixels.x * Mathf.Sin(phase * 0.7f),
                driftPixels.y * Mathf.Sin(phase * 1.1f));

            if (DiveZoom == 1f && DiveCenter == 0f)
            {
                background.localScale = new Vector3(s, s, 1f);
                background.anchoredPosition = drift;
                return;
            }

            // Dive: zoom in on the target point while sliding it towards the screen centre.
            Vector2 local = (DiveTarget - background.pivot) * background.rect.size; // target, unscaled
            Vector2 onScreen = Vector2.Lerp(drift + local * s, Vector2.zero, DiveCenter);
            // Never smaller than the screen (the artwork is sized to cover it at scale 1)...
            float zoomed = Mathf.Max(s * DiveZoom, 1f);
            background.localScale = new Vector3(zoomed, zoomed, 1f);

            // ...and never slid so far that an edge of the artwork comes into view.
            Vector2 pos = onScreen - local * zoomed;
            if (background.parent is RectTransform parent)
            {
                Vector2 slack = (background.rect.size * zoomed - parent.rect.size) * 0.5f;
                slack = Vector2.Max(slack, Vector2.zero);
                pos = new Vector2(Mathf.Clamp(pos.x, -slack.x, slack.x), Mathf.Clamp(pos.y, -slack.y, slack.y));
            }
            background.anchoredPosition = pos;
        }

        private void AnimateTitleGlow(float t, float dt)
        {
            if (titleGlow == null) return;

            if (_flickerTimer > 0f) _flickerTimer -= dt;
            else if (Random.value < flickerRate * dt) _flickerTimer = Random.Range(0.05f, 0.18f);

            float a = Mathf.Lerp(glowMin, glowMax, 0.5f + 0.5f * Mathf.Sin(t * glowSpeed));
            if (_flickerTimer > 0f) a *= Random.Range(0.1f, 0.5f);
            SetAlpha(titleGlow, a);
        }

        private void AnimateStartPulse(float t)
        {
            if (startPulse == null) return;
            SetAlpha(startPulse, 0.08f + 0.14f * (0.5f + 0.5f * Mathf.Sin(t * pulseSpeed)));
        }

        private void AnimateRain(float dt)
        {
            if (rainLayers == null) return;
            for (int i = 0; i < rainLayers.Length; i++)
            {
                if (rainLayers[i] == null) continue;
                var speed = i < rainSpeeds.Length ? rainSpeeds[i] : Vector2.up;
                var r = rainLayers[i].uvRect;
                // Moving the UV window up/right makes the texture appear to move down/left.
                // Wrap to keep values small.
                r.x = Mathf.Repeat(r.x + speed.x * dt, 1f);
                r.y = Mathf.Repeat(r.y + speed.y * dt, 1f);
                rainLayers[i].uvRect = r;
            }
        }

        private void AnimateScanlines(float dt)
        {
            if (scanlines == null) return;
            var r = scanlines.uvRect;
            r.y = Mathf.Repeat(r.y + scanlineSpeed * dt, 1f);
            scanlines.uvRect = r;
        }

        private void AnimateLightning(float t, float dt)
        {
            if (lightning == null) return;

            if (t >= _nextLightning)
            {
                _lightningAge = 0f;
                _nextLightning = t + Random.Range(lightningInterval.x, lightningInterval.y);
            }

            _lightningAge += dt;
            // Two quick decaying flashes, like distant lightning.
            float a = Mathf.Exp(-_lightningAge * 14f);
            if (_lightningAge > 0.16f) a += 0.6f * Mathf.Exp(-(_lightningAge - 0.16f) * 7f);
            SetAlpha(lightning, Mathf.Min(a, 1f) * lightningStrength);
        }

        private static void SetAlpha(Graphic g, float a)
        {
            var c = g.color;
            c.a = a;
            g.color = c;
        }
    }
}
