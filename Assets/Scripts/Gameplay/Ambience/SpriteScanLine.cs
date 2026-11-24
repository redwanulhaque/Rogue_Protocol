using UnityEngine;

namespace RogueProtocol.Gameplay.Ambience
{
    /// <summary>
    /// A thin bright line that sweeps over an area now and then (a hologram screen refreshing, a scanner).
    /// The line is this object's sprite; it moves in local space between <see cref="from"/> and <see cref="to"/>.
    /// </summary>
    [RequireComponent(typeof(SpriteRenderer))]
    public class SpriteScanLine : MonoBehaviour
    {
        [SerializeField] private Vector3 from;
        [SerializeField] private Vector3 to;
        [SerializeField] private float sweepSeconds = 1.4f;
        [SerializeField] private float restSeconds = 2.5f;
        [SerializeField] private float maxAlpha = 0.6f;
        [SerializeField] private float startDelay;

        private SpriteRenderer _sprite;

        public void Configure(Vector3 start, Vector3 end, float sweep, float rest, float alpha, float delay)
        {
            from = start;
            to = end;
            sweepSeconds = sweep;
            restSeconds = rest;
            maxAlpha = alpha;
            startDelay = delay;
        }

        private void Awake() => _sprite = GetComponent<SpriteRenderer>();

        private void Update()
        {
            float t = Time.time - startDelay;
            float p = t < 0f ? -1f : Mathf.Repeat(t, sweepSeconds + restSeconds) / Mathf.Max(0.01f, sweepSeconds);
            var c = _sprite.color;
            if (p < 0f || p > 1f)
            {
                c.a = 0f;
            }
            else
            {
                transform.localPosition = Vector3.Lerp(from, to, p);
                c.a = maxAlpha * Mathf.Sin(p * Mathf.PI);
            }
            _sprite.color = c;
        }
    }
}
