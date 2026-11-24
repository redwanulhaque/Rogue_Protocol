using UnityEngine;

namespace RogueProtocol.Gameplay.Ambience
{
    /// <summary>
    /// Specks drifting slowly through a box and twinkling: dust in the room's light, or sparks rising off a
    /// hologram projector. Built at start from one glow sprite.
    /// </summary>
    public class FloatingMotes : MonoBehaviour
    {
        [SerializeField] private Sprite sprite;
        [SerializeField] private Material material;
        [SerializeField] private int count = 30;
        [Tooltip("World-space box the motes live in.")]
        [SerializeField] private Rect area = new Rect(-5f, -2f, 10f, 4f);
        [SerializeField] private Vector2 sizeRange = new Vector2(0.03f, 0.09f);
        [Tooltip("Drift velocity (units per second); a little randomness is added per mote.")]
        [SerializeField] private Vector2 drift = new Vector2(0.05f, 0.08f);
        [SerializeField] private Color color = new Color(0.75f, 0.9f, 1f, 0.5f);
        [SerializeField] private int sortingOrder = -40;

        private Transform[] _motes;
        private SpriteRenderer[] _renderers;
        private Vector2[] _velocity;
        private float[] _phase;

        public void Configure(Sprite glow, Material mat, int n, Rect box, Vector2 sizes, Vector2 velocity, Color tint, int order)
        {
            sprite = glow;
            material = mat;
            count = n;
            area = box;
            sizeRange = sizes;
            drift = velocity;
            color = tint;
            sortingOrder = order;
        }

        private void Start()
        {
            _motes = new Transform[count];
            _renderers = new SpriteRenderer[count];
            _velocity = new Vector2[count];
            _phase = new float[count];
            var bounds = sprite != null ? sprite.bounds.size : Vector3.one;
            for (int i = 0; i < count; i++)
            {
                var sr = new GameObject($"Mote_{i}").AddComponent<SpriteRenderer>();
                sr.transform.SetParent(transform, false);
                sr.sprite = sprite;
                sr.sortingOrder = sortingOrder;
                if (material != null) sr.sharedMaterial = material;
                float s = Random.Range(sizeRange.x, sizeRange.y);
                sr.transform.localScale = new Vector3(s / bounds.x, s / bounds.y, 1f);
                sr.transform.position = new Vector3(Random.Range(area.xMin, area.xMax), Random.Range(area.yMin, area.yMax), 0f);
                _motes[i] = sr.transform;
                _renderers[i] = sr;
                _velocity[i] = new Vector2(drift.x * Random.Range(-1f, 1f), drift.y * Random.Range(0.4f, 1.2f));
                _phase[i] = Random.Range(0f, 10f);
            }
        }

        private void Update()
        {
            if (_motes == null) return;
            float dt = Time.deltaTime, t = Time.time;
            for (int i = 0; i < _motes.Length; i++)
            {
                var p = (Vector2)_motes[i].position + (_velocity[i] + new Vector2(Mathf.Sin(t * 0.7f + _phase[i]) * 0.04f, 0f)) * dt;
                // Wrap around the box so the density stays even.
                if (p.y > area.yMax) p.y = area.yMin;
                if (p.y < area.yMin) p.y = area.yMax;
                if (p.x > area.xMax) p.x = area.xMin;
                if (p.x < area.xMin) p.x = area.xMax;
                _motes[i].position = new Vector3(p.x, p.y, 0f);
                // Twinkle, and fade near the top and bottom of the box.
                float edge = Mathf.Clamp01(Mathf.Min(p.y - area.yMin, area.yMax - p.y) / (area.height * 0.2f));
                var c = color;
                c.a *= edge * (0.55f + 0.45f * Mathf.Sin(t * 2.3f + _phase[i] * 3f));
                _renderers[i].color = c;
            }
        }
    }
}
