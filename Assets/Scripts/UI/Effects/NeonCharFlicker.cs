using UnityEngine;
using UnityEngine.UI;

namespace RogueProtocol.UI.Effects
{
    /// <summary>
    /// A neon sign whose characters fail one tube at a time. Each character has a "dead tube"
    /// overlay (a darkened copy of that character from the background art); showing it makes
    /// the letter look switched off. Characters stay lit almost always; now and then one
    /// stutters and drops out for a moment, and one designated "broken" tube does it often.
    /// </summary>
    public class NeonCharFlicker : MonoBehaviour
    {
        [SerializeField] private Graphic[] deadOverlays;
        [SerializeField] private int brokenIndex = -1;
        [Tooltip("Average failures per second across the whole sign.")]
        [SerializeField] private float failureRate = 0.25f;
        [SerializeField] private float brokenFailureRate = 0.6f;
        [SerializeField] private float offAlpha = 0.9f;

        private float[] _failEnd;
        private float[] _seed;

        public void Configure(Graphic[] overlays, int broken)
        {
            deadOverlays = overlays;
            brokenIndex = broken;
        }

        private void Awake()
        {
            int n = deadOverlays != null ? deadOverlays.Length : 0;
            _failEnd = new float[n];
            _seed = new float[n];
            for (int i = 0; i < n; i++) _seed[i] = Random.Range(0f, 100f);
        }

        private void Update()
        {
            if (deadOverlays == null || deadOverlays.Length == 0) return;
            float t = Time.unscaledTime;
            float dt = Time.unscaledDeltaTime;

            if (Random.value < failureRate * dt)
                StartFailure(Random.Range(0, deadOverlays.Length), t);
            if (brokenIndex >= 0 && brokenIndex < deadOverlays.Length && Random.value < brokenFailureRate * dt)
                StartFailure(brokenIndex, t);

            for (int i = 0; i < deadOverlays.Length; i++)
            {
                if (deadOverlays[i] == null) continue;
                float off = t < _failEnd[i]
                    ? (Mathf.PerlinNoise(_seed[i], t * 30f) > 0.42f ? 1f : 0.15f) // stuttering tube
                    : 0.08f * Mathf.PerlinNoise(_seed[i], t * 6f);                 // healthy hum
                var c = deadOverlays[i].color;
                c.a = off * offAlpha;
                deadOverlays[i].color = c;
            }
        }

        private void StartFailure(int i, float t)
        {
            if (t < _failEnd[i]) return;
            _failEnd[i] = t + Random.Range(0.15f, 1.2f);
        }
    }
}
