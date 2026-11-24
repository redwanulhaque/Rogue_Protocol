using UnityEngine;

namespace RogueProtocol.Gameplay.Ambience
{
    /// <summary>
    /// World-space neon light: a constant low buzz in brightness plus occasional stutters where it cuts out,
    /// like a tube on its last legs. The sprite version of the menus' NeonFlicker.
    /// </summary>
    [RequireComponent(typeof(SpriteRenderer))]
    public class SpriteFlicker : MonoBehaviour
    {
        [SerializeField] private float baseAlpha = 0.3f;
        [Tooltip("How much brightness wobbles from the base, as a fraction of it.")]
        [SerializeField] private float buzz = 0.3f;
        [SerializeField] private float buzzSpeed = 4f;
        [Tooltip("Average stutters per second.")]
        [SerializeField] private float stutterRate = 0.08f;

        private SpriteRenderer _sprite;
        private float _seed, _stutterLeft;

        public void Configure(float alpha, float stutters)
        {
            baseAlpha = alpha;
            stutterRate = stutters;
        }

        private void Awake()
        {
            _sprite = GetComponent<SpriteRenderer>();
            _seed = Random.Range(0f, 100f);
        }

        private void Update()
        {
            float t = Time.time;
            float a = baseAlpha * (1f + (Mathf.PerlinNoise(_seed, t * buzzSpeed) * 2f - 1f) * buzz);
            if (_stutterLeft > 0f)
            {
                _stutterLeft -= Time.deltaTime;
                a *= Mathf.PerlinNoise(_seed + 50f, t * 40f) > 0.5f ? 1f : 0.05f;   // rapid on / off
            }
            else if (Random.value < stutterRate * Time.deltaTime)
            {
                _stutterLeft = Random.Range(0.08f, 0.45f);
            }
            var c = _sprite.color;
            c.a = Mathf.Max(0f, a);
            _sprite.color = c;
        }
    }
}
