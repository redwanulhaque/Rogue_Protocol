using System.Collections.Generic;
using UnityEngine;

namespace RogueProtocol.Gameplay
{
    /// <summary>
    /// Impact effects where a hit connects: a white flash, a quick expanding ring, a spray of sparks flying away from
    /// the attacker, and (heavy hits) a short camera shake. Runs on unscaled time so it plays through the hit-stop.
    /// One per scene (made by the scene generator with its sprites); fighters call <see cref="Spawn"/>.
    /// </summary>
    public class ImpactFx : MonoBehaviour
    {
        [SerializeField] private Sprite glow;
        [SerializeField] private Sprite ring;
        [SerializeField] private Material material;
        [SerializeField] private int sortingOrder = 14;
        [SerializeField] private Color sparkColor = new Color(1f, 0.92f, 0.75f, 1f);
        [SerializeField] private Color ringColor = new Color(0.7f, 0.95f, 1f, 1f);

        private static ImpactFx _instance;

        private class Piece
        {
            public SpriteRenderer sr;
            public Vector2 velocity;
            public float life, maxLife, size, grow;
            public Color color;
            public bool spark;
            public float flat;               // > 0: squashed to this height / width ratio (on the floor)
        }

        private readonly List<Piece> _pieces = new List<Piece>();
        private Transform _camera;
        private Vector3 _cameraHome;
        private float _shakeLeft, _shakeAmount;

        private void Awake() => _instance = this;

        private void OnDestroy()
        {
            if (_instance == this) _instance = null;
            if (_camera != null && _shakeLeft > 0f) _camera.position = _cameraHome;
        }

        /// <summary>The scene's soft glow sprite, ring sprite and unlit sprite material, for other effects (ElectroStrike).</summary>
        public static Sprite GlowSprite => _instance != null ? _instance.glow : null;
        public static Sprite RingSprite => _instance != null ? (_instance.ring != null ? _instance.ring : _instance.glow) : null;
        public static Material SpriteMaterial => _instance != null ? _instance.material : null;

        /// <summary>Shakes the camera for <paramref name="seconds"/> by up to <paramref name="amount"/> units.</summary>
        public static void ShakeCamera(float seconds, float amount)
        {
            if (_instance != null) _instance.Shake(seconds, amount);
        }

        /// <summary>An impact at <paramref name="at"/>; sparks fly toward <paramref name="direction"/> (+1 right, -1 left).</summary>
        public static void Spawn(Vector3 at, float direction, bool heavy)
        {
            if (_instance != null) _instance.Burst(at, direction, heavy);
        }

        /// <summary>A heavy landing at <paramref name="feet"/>: a dust ring across the floor, dust puffing out to both
        /// sides, a flat flash and a big camera shake.</summary>
        public static void Landing(Vector3 feet)
        {
            if (_instance != null) _instance.LandingBurst(feet);
        }

        private void LandingBurst(Vector3 feet)
        {
            var dust = new Color(0.75f, 0.8f, 0.88f, 0.7f);
            AddFlat(feet, 0.35f, new Vector2(1.2f, 0.25f), 6f, new Color(0.85f, 0.95f, 1f, 0.9f), ring != null ? ring : glow);   // dust ring
            AddFlat(feet, 0.12f, new Vector2(3.2f, 0.5f), 1f, new Color(1f, 1f, 1f, 0.8f), glow);                             // flash
            for (int i = 0; i < 18; i++)
            {
                float side = i % 2 == 0 ? 1f : -1f;
                var v = new Vector2(side * Random.Range(3f, 9f), Random.Range(0.3f, 2.2f));
                Add(feet + new Vector3(side * Random.Range(0.2f, 0.7f), Random.Range(0f, 0.25f), 0f), v,
                    Random.Range(0.35f, 0.7f), Random.Range(0.25f, 0.55f), 1.5f, dust, false, glow);
            }
            Shake(0.3f, 0.18f);
        }

        /// <summary>A flattened piece (squashed onto the floor) that grows.</summary>
        private void AddFlat(Vector3 at, float life, Vector2 size, float grow, Color color, Sprite sprite)
        {
            Add(at, Vector2.zero, life, size.x, grow, color, false, sprite);
            var p = _pieces[_pieces.Count - 1].life > 0f ? FindLast(at) : null;
            if (p != null) p.flat = size.y / Mathf.Max(0.01f, size.x);
        }

        private Piece FindLast(Vector3 at)
        {
            for (int i = _pieces.Count - 1; i >= 0; i--)
                if (_pieces[i].life > 0f && _pieces[i].sr.transform.position == at && _pieces[i].flat <= 0f) return _pieces[i];
            return null;
        }

        private void Burst(Vector3 at, float direction, bool heavy)
        {
            float scale = heavy ? 1.35f : 1f;
            Add(at, Vector2.zero, 0.09f, 1.3f * scale, 4f, Color.white, false, glow);          // flash
            Add(at, Vector2.zero, 0.2f, 0.4f * scale, 9f, ringColor, false, ring != null ? ring : glow);   // ring
            int sparks = heavy ? 14 : 8;
            for (int i = 0; i < sparks; i++)
            {
                float angle = Random.Range(-65f, 65f) * Mathf.Deg2Rad;
                float speed = Random.Range(4f, 10f) * scale;
                var v = new Vector2(Mathf.Cos(angle) * direction, Mathf.Sin(angle)) * speed;
                Add(at, v, Random.Range(0.12f, 0.26f), Random.Range(0.06f, 0.13f) * scale, 0f, sparkColor, true, glow);
            }
            if (heavy) Shake(0.14f, 0.09f);
        }

        private void Add(Vector3 at, Vector2 velocity, float life, float size, float grow, Color color, bool spark, Sprite sprite)
        {
            if (sprite == null) return;
            Piece p = null;
            foreach (var q in _pieces)
                if (q.life <= 0f) { p = q; break; }
            if (p == null)
            {
                var sr = new GameObject("Impact").AddComponent<SpriteRenderer>();
                sr.transform.SetParent(transform, false);
                sr.sortingOrder = sortingOrder;
                if (material != null) sr.sharedMaterial = material;
                p = new Piece { sr = sr };
                _pieces.Add(p);
            }
            p.sr.sprite = sprite;
            p.sr.enabled = true;
            p.sr.transform.position = at;
            p.velocity = velocity;
            p.life = p.maxLife = life;
            p.size = size;
            p.grow = grow;
            p.color = color;
            p.spark = spark;
            p.flat = 0f;
        }

        private void Shake(float seconds, float amount)
        {
            var cam = Camera.main;
            if (cam == null) return;
            if (_shakeLeft <= 0f)
            {
                _camera = cam.transform;
                _cameraHome = _camera.position;
            }
            _shakeLeft = Mathf.Max(_shakeLeft, seconds);
            _shakeAmount = Mathf.Max(_shakeAmount, amount);
        }

        private void Update()
        {
            float dt = Time.unscaledDeltaTime;
            foreach (var p in _pieces)
            {
                if (p.life <= 0f) continue;
                p.life -= dt;
                if (p.life <= 0f) { p.sr.enabled = false; continue; }
                float k = p.life / p.maxLife;                        // 1 -> 0
                var pos = p.sr.transform.position + (Vector3)(p.velocity * dt);
                if (p.spark) p.velocity *= Mathf.Exp(-6f * dt);      // sparks slow down quickly
                else if (p.velocity.sqrMagnitude > 0f) p.velocity *= Mathf.Exp(-4f * dt);   // dust drifts to a stop
                p.sr.transform.position = pos;
                float size = p.size * (1f + p.grow * (1f - k)) * (p.spark ? (0.4f + 0.6f * k) : 1f);
                var s = p.sr.sprite.bounds.size;
                if (p.spark && p.velocity.sqrMagnitude > 0.01f)
                {
                    // Sparks stretch along their motion.
                    float stretch = 1f + p.velocity.magnitude * 0.06f;
                    p.sr.transform.rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(p.velocity.y, p.velocity.x) * Mathf.Rad2Deg);
                    p.sr.transform.localScale = new Vector3(size * stretch / s.x, size / s.y, 1f);
                }
                else
                {
                    p.sr.transform.rotation = Quaternion.identity;
                    float h = p.flat > 0f ? size * p.flat : size;
                    p.sr.transform.localScale = new Vector3(size / s.x, h / s.y, 1f);
                }
                var c = p.color;
                c.a *= k;
                p.sr.color = c;
            }

            if (_shakeLeft > 0f && _camera != null)
            {
                _shakeLeft -= dt;
                _camera.position = _shakeLeft > 0f
                    ? _cameraHome + (Vector3)(Random.insideUnitCircle * _shakeAmount)
                    : _cameraHome;
                if (_shakeLeft <= 0f) _shakeAmount = 0f;
            }
        }
    }
}
