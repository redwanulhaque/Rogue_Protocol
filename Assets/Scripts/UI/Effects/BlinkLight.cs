using UnityEngine;
using UnityEngine.UI;

namespace RogueProtocol.UI.Effects
{
    /// <summary>Slow on/off blink, like an aircraft warning light on a tower.</summary>
    [RequireComponent(typeof(Graphic))]
    public class BlinkLight : MonoBehaviour
    {
        [SerializeField] private float period = 1.6f;
        [Range(0f, 1f)] [SerializeField] private float phase;
        [SerializeField] private float onAlpha = 0.9f;

        private Graphic _graphic;

        public void Configure(float blinkPeriod, float blinkPhase)
        {
            period = blinkPeriod;
            phase = blinkPhase;
        }

        private void Awake() => _graphic = GetComponent<Graphic>();

        private void Update()
        {
            float p = Mathf.Repeat(Time.unscaledTime / period + phase, 1f);
            // Quick rise, slower fade: on for roughly the first third of the cycle.
            float a = p < 0.08f ? p / 0.08f : Mathf.Clamp01(1f - (p - 0.08f) / 0.3f);
            var c = _graphic.color;
            c.a = a * onAlpha;
            _graphic.color = c;
        }
    }
}
