using UnityEngine;

namespace RogueProtocol.UI.Effects
{
    /// <summary>
    /// Sweeps a beam across its parent rect now and then: top to bottom (a bio-scan line) or left to
    /// right (a light streak over a button). The beam fades in and out with a <see cref="CanvasGroup"/>,
    /// so it can have several pieces (soft glow plus a sharp core). Put a RectMask2D on the parent to keep
    /// the beam inside.
    /// </summary>
    public class SweepBeam : MonoBehaviour
    {
        [SerializeField] private RectTransform beam;
        [Tooltip("True: top to bottom, beam spans the full width. False: left to right.")]
        [SerializeField] private bool vertical = true;
        [SerializeField] private float sweepSeconds = 1.6f;
        [Tooltip("Pause between sweeps.")]
        [SerializeField] private float restSeconds = 3f;
        [Tooltip("Seconds before the first sweep, so several beams don't move together.")]
        [SerializeField] private float startDelay;
        [SerializeField] private float maxAlpha = 0.7f;
        [Tooltip("How far past each edge the sweep starts and ends, as a fraction of the rect.")]
        [SerializeField] private float overshoot = 0.15f;

        private CanvasGroup _group;

        public void Configure(RectTransform beamRect, bool sweepVertical, float sweep, float rest, float delay, float alpha)
        {
            beam = beamRect;
            vertical = sweepVertical;
            sweepSeconds = sweep;
            restSeconds = rest;
            startDelay = delay;
            maxAlpha = alpha;
        }

        private float _start;

        private void OnEnable()
        {
            _start = Time.unscaledTime + startDelay;
            if (beam != null)
            {
                _group = beam.GetComponent<CanvasGroup>();
                if (_group == null) _group = beam.gameObject.AddComponent<CanvasGroup>();
                _group.blocksRaycasts = false;
                _group.interactable = false;
                _group.alpha = 0f;
            }
        }

        private void Update()
        {
            if (beam == null || _group == null) return;
            float t = Time.unscaledTime - _start;
            float cycle = Mathf.Max(0.01f, sweepSeconds + restSeconds);
            float p = t < 0f ? -1f : Mathf.Repeat(t, cycle) / Mathf.Max(0.01f, sweepSeconds);
            if (p < 0f || p > 1f)
            {
                _group.alpha = 0f;
                return;
            }

            float pos = Mathf.Lerp(-overshoot, 1f + overshoot, p);
            if (vertical)
            {
                float y = 1f - pos;
                beam.anchorMin = new Vector2(0f, y);
                beam.anchorMax = new Vector2(1f, y);
            }
            else
            {
                beam.anchorMin = beam.anchorMax = new Vector2(pos, 0.5f);
            }
            beam.anchoredPosition = Vector2.zero;
            _group.alpha = maxAlpha * Mathf.Sin(p * Mathf.PI); // fades in and out at the edges
        }
    }
}
