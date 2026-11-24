using UnityEngine;

namespace RogueProtocol.Gameplay.Ambience
{
    /// <summary>Slow, smooth breathing of a sprite's brightness (holograms, floor neon).</summary>
    [RequireComponent(typeof(SpriteRenderer))]
    public class SpritePulse : MonoBehaviour
    {
        [SerializeField] private float minAlpha = 0.15f;
        [SerializeField] private float maxAlpha = 0.45f;
        [SerializeField] private float period = 2.5f;
        [Range(0f, 1f)] [SerializeField] private float phase;

        private SpriteRenderer _sprite;

        public void Configure(float min, float max, float seconds, float startPhase)
        {
            minAlpha = min;
            maxAlpha = max;
            period = seconds;
            phase = startPhase;
        }

        private void Awake() => _sprite = GetComponent<SpriteRenderer>();

        private void Update()
        {
            float k = 0.5f + 0.5f * Mathf.Sin((Time.time / Mathf.Max(0.1f, period) + phase) * Mathf.PI * 2f);
            var c = _sprite.color;
            c.a = Mathf.Lerp(minAlpha, maxAlpha, k);
            _sprite.color = c;
        }
    }
}
