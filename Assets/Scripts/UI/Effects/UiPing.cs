using UnityEngine;
using UnityEngine.UI;

namespace RogueProtocol.UI.Effects
{
    /// <summary>
    /// A radar ping: the graphic (a ring) grows from nothing to full size while fading out, then waits and repeats.
    /// Runs on unscaled time.
    /// </summary>
    [RequireComponent(typeof(Graphic))]
    public class UiPing : MonoBehaviour
    {
        [SerializeField] private float growSeconds = 1.1f;
        [SerializeField] private float period = 2.6f;
        [SerializeField] private float phase;
        [SerializeField] private float startAlpha = 0.6f;

        private Graphic _graphic;

        public void Configure(float grow, float every, float offset, float alpha)
        {
            growSeconds = grow;
            period = every;
            phase = offset;
            startAlpha = alpha;
        }

        private void Awake() => _graphic = GetComponent<Graphic>();

        private void Update()
        {
            float t = Mathf.Repeat(Time.unscaledTime + phase, Mathf.Max(period, growSeconds)) / growSeconds;
            bool on = t < 1f;
            float e = 1f - (1f - t) * (1f - t);
            transform.localScale = Vector3.one * (on ? Mathf.Lerp(0.05f, 1f, e) : 0f);
            var c = _graphic.color;
            c.a = on ? startAlpha * (1f - t) : 0f;
            _graphic.color = c;
        }
    }
}
