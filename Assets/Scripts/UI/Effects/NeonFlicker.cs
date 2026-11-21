using UnityEngine;
using UnityEngine.UI;

namespace RogueProtocol.UI.Effects
{
    /// <summary>
    /// Makes a glow behave like a neon sign: a constant low buzz in brightness,
    /// plus occasional stutters where it cuts out for a moment.
    /// </summary>
    [RequireComponent(typeof(Graphic))]
    public class NeonFlicker : MonoBehaviour
    {
        [SerializeField] private float baseAlpha = 0.18f;
        [Tooltip("How much brightness wobbles from the base, as a fraction of it.")]
        [SerializeField] private float buzz = 0.35f;
        [SerializeField] private float buzzSpeed = 4f;
        [Tooltip("Average stutters per second.")]
        [SerializeField] private float stutterRate = 0.12f;

        private Graphic _graphic;
        private float _seed;
        private float _stutterTimeLeft;
        private bool _off;

        /// <summary>Switch the glow off until <see cref="PowerOn"/> is called (opening animation).</summary>
        public void SetOff() => _off = true;

        /// <summary>Turn on with a short stutter, like a neon tube warming up.</summary>
        public void PowerOn(float stutterSeconds)
        {
            _off = false;
            _stutterTimeLeft = stutterSeconds;
        }

        public void Configure(float alpha, float stutters)
        {
            baseAlpha = alpha;
            stutterRate = stutters;
        }

        private void Awake()
        {
            _graphic = GetComponent<Graphic>();
            _seed = Random.Range(0f, 100f);
        }

        private void Update()
        {
            float t = Time.unscaledTime;
            float dt = Time.unscaledDeltaTime;

            if (_off)
            {
                var off = _graphic.color;
                off.a = 0f;
                _graphic.color = off;
                return;
            }

            float noise = Mathf.PerlinNoise(_seed, t * buzzSpeed) * 2f - 1f;
            float a = baseAlpha * (1f + noise * buzz);

            if (_stutterTimeLeft > 0f)
            {
                _stutterTimeLeft -= dt;
                // Rapid on/off while stuttering.
                a *= Mathf.PerlinNoise(_seed + 50f, t * 40f) > 0.5f ? 1f : 0.05f;
            }
            else if (Random.value < stutterRate * dt)
            {
                _stutterTimeLeft = Random.Range(0.08f, 0.45f);
            }

            var c = _graphic.color;
            c.a = Mathf.Max(0f, a);
            _graphic.color = c;
        }
    }
}
