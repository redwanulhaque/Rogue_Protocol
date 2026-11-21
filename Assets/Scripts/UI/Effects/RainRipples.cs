using UnityEngine;
using UnityEngine.UI;

namespace RogueProtocol.UI.Effects
{
    /// <summary>
    /// Raindrop rings popping on wet ground. Spawns pooled ring images inside a set of
    /// rectangles (parent fractions); rings expand and fade, squashed flat for perspective,
    /// and get smaller the higher (further away) they are.
    /// </summary>
    [RequireComponent(typeof(RectTransform))]
    public class RainRipples : MonoBehaviour
    {
        [SerializeField] private Sprite ringSprite;
        [Tooltip("Areas to spawn in, as (xMin, yMin, xMax, yMax) fractions of this rect.")]
        [SerializeField] private Vector4[] areas;
        [SerializeField] private int poolSize = 24;
        [SerializeField] private float ripplesPerSecond = 9f;
        [SerializeField] private float lifetime = 0.7f;
        [Tooltip("Ring diameter in pixels at the bottom of the screen and at the horizon.")]
        [SerializeField] private Vector2 sizeNearFar = new Vector2(34f, 7f);
        [SerializeField] private float horizonY = 0.36f;
        [SerializeField] private float maxAlpha = 0.35f;
        [SerializeField] private Color tint = new Color(0.75f, 0.85f, 1f);

        private Image[] _rings;
        private float[] _age;
        private float[] _size;
        private float _spawnDebt;
        private int _next;

        public void Configure(Sprite ring, Vector4[] spawnAreas)
        {
            ringSprite = ring;
            areas = spawnAreas;
        }

        private void Awake()
        {
            _rings = new Image[poolSize];
            _age = new float[poolSize];
            _size = new float[poolSize];
            for (int i = 0; i < poolSize; i++)
            {
                var go = new GameObject($"Ripple_{i}", typeof(RectTransform));
                go.transform.SetParent(transform, false);
                var img = go.AddComponent<Image>();
                img.sprite = ringSprite;
                img.raycastTarget = false;
                img.color = new Color(tint.r, tint.g, tint.b, 0f);
                _rings[i] = img;
                _age[i] = 999f;
            }
        }

        private void Update()
        {
            if (areas == null || areas.Length == 0) return;
            float dt = Time.unscaledDeltaTime;

            _spawnDebt += ripplesPerSecond * dt;
            while (_spawnDebt >= 1f)
            {
                _spawnDebt -= 1f;
                Spawn();
            }

            for (int i = 0; i < _rings.Length; i++)
            {
                if (_age[i] > lifetime) continue;
                _age[i] += dt;
                float p = Mathf.Clamp01(_age[i] / lifetime);
                float grow = 1f - (1f - p) * (1f - p); // fast out, slow settle
                float d = _size[i] * Mathf.Lerp(0.2f, 1f, grow);
                _rings[i].rectTransform.sizeDelta = new Vector2(d, d * 0.32f);
                var c = _rings[i].color;
                c.a = maxAlpha * (1f - p) * Mathf.Clamp01(p * 8f);
                _rings[i].color = c;
            }
        }

        private void Spawn()
        {
            var a = areas[Random.Range(0, areas.Length)];
            var pos = new Vector2(Random.Range(a.x, a.z), Random.Range(a.y, a.w));
            int i = _next;
            _next = (_next + 1) % _rings.Length;
            var rt = _rings[i].rectTransform;
            rt.anchorMin = rt.anchorMax = pos;
            rt.anchoredPosition = Vector2.zero;
            float depth = Mathf.Clamp01(pos.y / horizonY);
            _size[i] = Mathf.Lerp(sizeNearFar.x, sizeNearFar.y, depth) * Random.Range(0.7f, 1.2f);
            _age[i] = 0f;
        }
    }
}
