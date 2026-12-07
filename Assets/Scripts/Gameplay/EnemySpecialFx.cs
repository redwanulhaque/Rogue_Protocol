using UnityEngine;

namespace RogueProtocol.Gameplay
{
    /// <summary>
    /// The projectile a campaign enemy's special fires (see <see cref="EnemyAttack.effect"/>): CORPORAL's Shock Pistol,
    /// a crackling electric bolt that flies straight on from his gun's muzzle and hits the first thing it reaches (it
    /// can be blocked or parried like any hit). It moves and draws itself and calls back when it reaches the target;
    /// the enemy lands the hit (damage, hit-stop, sparks). Built in code (its own sprites); runs on scaled time, so it
    /// freezes with hit-stop.
    /// </summary>
    public class EnemySpecialFx : MonoBehaviour
    {
        /// <summary>Asked when the effect reaches the target at <c>at</c>: lands the hit; true if it connected.</summary>
        public delegate bool Reached(Vector3 at);

        private const float BodyHalfWidth = 0.45f;
        private const float BodyHeight = 4.4f;

        private float _facing, _speed, _range, _travelled;
        private Vector3 _start, _head;
        private Color _color;
        private TrainingFighter _target;
        private Reached _onReach;
        private bool _spent;        // the projectile hit something: it bursts and fades
        private float _fade = 1f;

        private SpriteRenderer _core, _halo, _trail;
        private SpriteRenderer[] _arcs;

        private static Sprite _square, _glow;

        /// <param name="origin">Where it starts: the gun's muzzle.</param>
        /// <param name="facing">+1 to the right, -1 to the left.</param>
        /// <param name="material">The unlit sprite material the enemy is drawn with (the arena has no 2D lights).</param>
        public static void Spawn(Vector3 origin, float facing, float speed, float range,
            TrainingFighter target, Material material, Color color, Reached onReach)
        {
            var fx = new GameObject("ShockBolt").AddComponent<EnemySpecialFx>();
            fx._facing = Mathf.Sign(facing);
            fx._speed = speed;
            fx._range = range;
            fx._start = fx._head = origin;
            fx._color = color;
            fx._target = target;
            fx._onReach = onReach;
            fx.Build(material);
        }

        private void Build(Material material)
        {
            EnsureSprites();
            SpriteRenderer Make(string n, Sprite s, int order)
            {
                var sr = new GameObject(n).AddComponent<SpriteRenderer>();
                sr.transform.SetParent(transform, false);
                sr.sprite = s;
                sr.sortingOrder = order;
                if (material != null) sr.sharedMaterial = material;
                return sr;
            }
            _trail = Make("Trail", _square, 12);
            _halo = Make("Halo", _glow, 13);
            _core = Make("Core", _square, 14);
            _arcs = new SpriteRenderer[4];
            for (int i = 0; i < _arcs.Length; i++) _arcs[i] = Make("Arc", _square, 14);
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (_spent || _travelled >= _range)
            {
                _fade -= dt / 0.18f;
                if (_fade <= 0f)
                {
                    Destroy(gameObject);
                    return;
                }
            }
            else
            {
                float step = _speed * dt;
                CheckTarget(step);
                if (!_spent)
                {
                    _travelled = Mathf.Min(_range, _travelled + step);
                    _head = _start + new Vector3(_facing * _travelled, 0f, 0f);
                }
            }
            DrawBolt();
        }

        /// <summary>Does the front reach the target's body during this step? Then the enemy lands the hit.</summary>
        private void CheckTarget(float step)
        {
            if (_target == null) return;
            var them = _target.Position;
            float front = (them.x - _head.x) * _facing - BodyHalfWidth;     // distance to the front of their body
            if (front < -2f * BodyHalfWidth || front > step) return;          // behind it, or not reached yet
            if (_head.y < them.y - 0.1f || _head.y > them.y + BodyHeight) return;   // over or under them
            var at = new Vector3(them.x - _facing * BodyHalfWidth, _head.y, _head.z);
            if (_onReach != null && _onReach(at))
            {
                _spent = true;
                _head = at;
                _travelled = Mathf.Abs(at.x - _start.x);
            }
        }

        private void DrawBolt()
        {
            float a = Mathf.Clamp01(_fade);
            float flicker = 0.75f + 0.25f * Random.value;
            float trailLen = Mathf.Min(_travelled, 2.6f);
            Place(_trail, _head - new Vector3(_facing * trailLen / 2f, 0f, 0f), new Vector2(trailLen, 0.14f),
                new Color(_color.r, _color.g, _color.b, 0.45f * a));
            Place(_core, _head, new Vector2(0.75f, 0.16f), new Color(1f, 1f, 1f, a));
            Place(_halo, _head, new Vector2(_spent ? 2.2f : 1.3f, _spent ? 2.2f : 0.9f) * flicker,
                new Color(_color.r, _color.g, _color.b, 0.85f * a));
            // Lightning crackling round the bolt: short bars at random angles, re-drawn every frame.
            foreach (var arc in _arcs)
            {
                var off = new Vector3(Random.Range(-0.6f, 0.3f) * _facing, Random.Range(-0.3f, 0.3f), 0f);
                Place(arc, _head + off, new Vector2(Random.Range(0.25f, 0.6f), 0.05f), new Color(0.85f, 0.95f, 1f, a * (Random.value < 0.8f ? 1f : 0f)));
                arc.transform.rotation = Quaternion.Euler(0f, 0f, Random.Range(-70f, 70f));
            }
        }

        private static void Place(SpriteRenderer sr, Vector3 at, Vector2 size, Color color)
        {
            if (sr == null) return;
            var s = sr.sprite.bounds.size;
            sr.transform.position = at;
            sr.transform.localScale = new Vector3(size.x / s.x, size.y / s.y, 1f);
            sr.color = color;
        }

        /// <summary>A plain square and a soft round glow, made once.</summary>
        private static void EnsureSprites()
        {
            if (_square == null)
            {
                var t = new Texture2D(4, 4) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
                var px = new Color[16];
                for (int i = 0; i < px.Length; i++) px[i] = Color.white;
                t.SetPixels(px);
                t.Apply();
                _square = Sprite.Create(t, new Rect(0, 0, 4, 4), new Vector2(0.5f, 0.5f), 4f);
            }
            if (_glow == null)
            {
                const int n = 64;
                var t = new Texture2D(n, n) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
                var px = new Color[n * n];
                for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(n / 2f, n / 2f)) / (n / 2f);
                    float a = Mathf.Clamp01(1f - d);
                    px[y * n + x] = new Color(1f, 1f, 1f, a * a);
                }
                t.SetPixels(px);
                t.Apply();
                _glow = Sprite.Create(t, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), n);
            }
        }
    }
}
