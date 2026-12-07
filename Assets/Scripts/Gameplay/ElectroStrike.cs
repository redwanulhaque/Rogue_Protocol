using System.Collections.Generic;
using UnityEngine;

namespace RogueProtocol.Gameplay
{
    /// <summary>
    /// ELECTRO's special, the part the player sees while he is up off the screen (TrainingDummy's sky strike):
    ///  1. warning (<c>warning</c> seconds, the player's time to react): a ball of lightning charges at the top of the
    ///     screen above where he leapt, growing and crackling; a target ring locks onto the floor where the player
    ///     stood, joined to the ball by a flickering aim line; ring and line go from cyan to red and blink faster as
    ///     the time runs out;
    ///  2. the throw: the ball streaks down the line onto the ring;
    ///  3. the blast: a white flash, a shockwave ring across the floor, bolts lashing out and up, sparks and a camera
    ///     shake; <c>onImpact</c> is called once (the dummy deals the damage to whoever is inside the ring); it fades.
    /// Uses the scene's ImpactFx sprites and material. Runs on scaled time (freezes with the hit-stop).
    /// </summary>
    public class ElectroStrike : MonoBehaviour
    {
        private const int SortBall = 15, SortFloor = 2;
        private static readonly Color Cyan = new Color(0.35f, 0.85f, 1f, 1f);
        private static readonly Color Core = new Color(0.9f, 0.97f, 1f, 1f);
        private static readonly Color Danger = new Color(1f, 0.25f, 0.3f, 1f);

        private Vector3 _sky, _ground;
        private float _warning, _radius, _t;
        private System.Action<Vector3> _onImpact;
        private bool _thrown, _hit;
        private float _impactAt = -1f;
        private const float Travel = 0.13f;       // seconds the ball takes to come down
        private const float Fade = 0.8f;          // seconds the blast takes to die out

        private Sprite _glow, _ring;
        private Material _material;
        private SpriteRenderer _halo, _ball, _core, _rim, _ringFloor, _ringFill, _flash, _shock, _dome, _shock2;
        private readonly List<Bolt> _bolts = new List<Bolt>();
        private LineRenderer _aim;
        private readonly List<Spark> _sparks = new List<Spark>();

        private class Bolt
        {
            public LineRenderer glow, line;
            public Vector3[] shape;
            public float timer;
            public bool blast;        // a blast bolt (from the impact) rather than one crackling round the ball
        }

        private class Spark
        {
            public SpriteRenderer sr;
            public Vector2 velocity;
            public float life, maxLife;
        }

        /// <summary>
        /// Starts a strike: the ball charges at <paramref name="sky"/>, the ring sits at <paramref name="ground"/> (the
        /// floor point it will hit), <paramref name="warning"/> seconds later it comes down; <paramref name="radius"/>
        /// is the blast's half-width (world units).
        /// </summary>
        public static ElectroStrike Launch(Vector3 sky, Vector3 ground, float warning, float radius, System.Action<Vector3> onImpact)
        {
            var s = new GameObject("ElectroStrike").AddComponent<ElectroStrike>();
            s._sky = sky;
            s._ground = ground;
            s._warning = warning;
            s._radius = radius;
            s._onImpact = onImpact;
            s.Build();
            return s;
        }

        private void Build()
        {
            _glow = ImpactFx.GlowSprite;
            _ring = ImpactFx.RingSprite;
            _material = ImpactFx.SpriteMaterial;
            _ringFloor = Sprite("TargetRing", _ring, SortFloor);
            _ringFill = Sprite("TargetFill", _glow, SortFloor - 1);
            _halo = Sprite("BallHalo", _glow, SortBall);
            _ball = Sprite("Ball", _glow, SortBall + 1);
            _core = Sprite("BallCore", _glow, SortBall + 2);
            _rim = Sprite("BallRim", _ring, SortBall + 2);
            _flash = Sprite("Flash", _glow, SortBall + 3);
            _shock = Sprite("Shockwave", _ring, SortFloor + 1);
            _shock2 = Sprite("Shockwave2", _ring, SortFloor + 1);
            _dome = Sprite("BlastDome", _glow, SortBall);
            _flash.enabled = _shock.enabled = _shock2.enabled = _dome.enabled = false;
            _aim = Line("AimLine", SortFloor + 2, 0.05f, 2);
            for (int i = 0; i < 10; i++) _bolts.Add(NewBolt(false));
        }

        private Bolt NewBolt(bool blast)
        {
            var b = new Bolt
            {
                glow = Line("BoltGlow", SortBall + 1, blast ? 0.36f : 0.2f, 7),
                line = Line("Bolt", SortBall + 2, blast ? 0.11f : 0.06f, 7),
                shape = new Vector3[7],
                blast = blast,
            };
            Reshape(b);
            return b;
        }

        private SpriteRenderer Sprite(string name, Sprite sprite, int order)
        {
            var sr = new GameObject(name).AddComponent<SpriteRenderer>();
            sr.transform.SetParent(transform, false);
            sr.sprite = sprite;
            sr.sortingOrder = order;
            if (_material != null) sr.sharedMaterial = _material;
            return sr;
        }

        private LineRenderer Line(string name, int order, float width, int points)
        {
            var lr = new GameObject(name).AddComponent<LineRenderer>();
            lr.transform.SetParent(transform, false);
            lr.useWorldSpace = true;
            lr.positionCount = points;
            lr.widthMultiplier = width;
            lr.numCapVertices = 2;
            lr.numCornerVertices = 1;
            lr.sortingOrder = order;
            if (_material != null) lr.sharedMaterial = _material;
            return lr;
        }

        /// <summary>A new jagged path: round the ball, a short arc out of it; in the blast, a long bolt out and up.</summary>
        private void Reshape(Bolt b)
        {
            int n = b.shape.Length;
            float angle = b.blast ? Random.Range(10f, 170f) * Mathf.Deg2Rad : Random.Range(0f, Mathf.PI * 2f);
            float length = b.blast ? Random.Range(3f, 6f) : Random.Range(1.1f, 2.3f);
            var p = Vector3.zero;
            b.shape[0] = p;
            for (int i = 1; i < n; i++)
            {
                float a = angle + Random.Range(-0.8f, 0.8f);
                p += new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f) * (length / (n - 1));
                b.shape[i] = p;
            }
            b.timer = Random.Range(0.03f, 0.07f);
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            _t += dt;
            foreach (var s in _sparks) s.life -= dt;
            UpdateSparks(dt);

            if (!_thrown)
            {
                Charge(Mathf.Clamp01(_t / _warning));
                if (_t >= _warning) { _thrown = true; _t = 0f; }
                return;
            }
            if (!_hit)
            {
                // The throw: down the line onto the ring, stretched along its path.
                float k = Mathf.Clamp01(_t / Travel);
                var at = Vector3.Lerp(BallPoint(1f), _ground + Vector3.up * 0.4f, k * k);
                DrawBall(at, 1f, 1.25f);
                _aim.enabled = false;
                if (k >= 1f) Impact();
                return;
            }
            Blast(Mathf.Clamp01((_t - _impactAt) / Fade));
        }

        private Vector3 BallPoint(float charge) => _sky + new Vector3(0f, 0.15f * Mathf.Sin(_t * 9f) * charge, 0f);

        /// <summary>The warning: the ball grows and crackles; the ring and the aim line blink faster, cyan to red.</summary>
        private void Charge(float k)
        {
            var at = BallPoint(k);
            DrawBall(at, Mathf.Lerp(0.35f, 1f, Mathf.Sqrt(k)), 1f);

            float blink = 0.55f + 0.45f * Mathf.Sin(_t * Mathf.Lerp(10f, 40f, k));
            var c = Color.Lerp(Cyan, Danger, k);
            float width = _radius * 2f;
            _ringFloor.transform.position = _ground;
            _ringFloor.transform.localScale = Scale(_ringFloor, width * Mathf.Lerp(1.35f, 1f, Mathf.Min(1f, k * 3f)), width * 0.22f);
            _ringFloor.color = new Color(c.r, c.g, c.b, Mathf.Min(1f, k * 5f) * (0.55f + 0.45f * blink));
            // The ring fills in as the time runs out.
            _ringFill.transform.position = _ground;
            _ringFill.transform.localScale = Scale(_ringFill, width * k, width * 0.2f * k);
            _ringFill.color = new Color(c.r, c.g, c.b, 0.35f * blink);

            _aim.enabled = true;
            _aim.SetPosition(0, at);
            _aim.SetPosition(1, _ground);
            var line = new Color(c.r, c.g, c.b, 0.15f + 0.45f * blink * k);
            _aim.startColor = line;
            _aim.endColor = new Color(line.r, line.g, line.b, line.a * 1.4f);
        }

        /// <summary>The ball at <paramref name="at"/>, at <paramref name="size"/> of its full size, crackling.</summary>
        private void DrawBall(Vector3 at, float size, float stretch)
        {
            // A massive ball: a wide blue halo, a deep electric-blue body with a bright rim, a white-hot core.
            float flicker = 0.85f + 0.15f * Mathf.PerlinNoise(_t * 20f, 0.7f);
            Place(_halo, at, 6f * size * flicker, 6f * size * flicker * stretch, new Color(0.15f, 0.5f, 1f, 0.55f));
            Place(_ball, at, 3.3f * size, 3.3f * size * stretch, new Color(0.15f, 0.55f, 1f, 1f));
            Place(_rim, at, 2.6f * size * flicker, 2.6f * size * flicker * stretch, new Color(0.55f, 0.95f, 1f, 0.95f));
            _rim.transform.rotation = Quaternion.Euler(0f, 0f, _t * 400f);
            Place(_core, at, 1.5f * size * flicker, 1.5f * size * flicker * stretch, Core);
            float dt = Time.deltaTime;
            foreach (var b in _bolts)
            {
                if (b.blast) continue;
                b.timer -= dt;
                if (b.timer <= 0f) Reshape(b);
                bool on = Random.value > 0.12f;
                b.glow.enabled = b.line.enabled = on;
                if (!on) continue;
                for (int i = 0; i < b.shape.Length; i++)
                {
                    var p = at + b.shape[i] * size;
                    b.glow.SetPosition(i, p);
                    b.line.SetPosition(i, p);
                }
                Tint(b.glow, new Color(Cyan.r, Cyan.g, Cyan.b, 0.5f));
                Tint(b.line, Core);
            }
            if (Random.value < 0.4f) AddSpark(at, Random.insideUnitCircle * 4f, 0.25f);
        }

        private void Impact()
        {
            _hit = true;
            _impactAt = _t;
            _ringFloor.enabled = _ringFill.enabled = false;
            _halo.enabled = _ball.enabled = _core.enabled = _rim.enabled = false;
            foreach (var b in _bolts) b.glow.enabled = b.line.enabled = false;
            for (int i = 0; i < 14; i++) _bolts.Add(NewBolt(true));
            _flash.enabled = _shock.enabled = _shock2.enabled = _dome.enabled = true;
            for (int i = 0; i < 80; i++)
            {
                float a = Random.Range(5f, 175f) * Mathf.Deg2Rad;
                AddSpark(_ground + Vector3.up * 0.2f, new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * Random.Range(5f, 18f), Random.Range(0.35f, 0.9f));
            }
            ImpactFx.ShakeCamera(0.55f, 0.5f);
            _onImpact?.Invoke(_ground);
        }

        /// <summary>The blast dying out (<paramref name="k"/> 0..1): flash, shockwave and bolts, then gone.</summary>
        private void Blast(float k)
        {
            float width = _radius * 2f;
            // A white flash, a dome of blue light swelling over the impact, and two shockwaves racing across the floor.
            Place(_flash, _ground + Vector3.up * 1.6f, Mathf.Lerp(8f, 12f, k), Mathf.Lerp(8f, 10f, k),
                  new Color(0.85f, 0.95f, 1f, Mathf.Clamp01(1f - k * 2f)));
            float swell = Mathf.Sqrt(Mathf.Clamp01(k * 2.5f));
            Place(_dome, _ground + Vector3.up * 0.8f, width * Mathf.Lerp(0.8f, 2.2f, swell), width * Mathf.Lerp(0.6f, 1.6f, swell),
                  new Color(0.2f, 0.6f, 1f, 0.75f * (1f - k)));
            Place(_shock, _ground, Mathf.Lerp(width * 0.6f, width * 3.6f, Mathf.Sqrt(k)), Mathf.Lerp(0.5f, 1.8f, k),
                  new Color(Cyan.r, Cyan.g, Cyan.b, 1f - k));
            float k2 = Mathf.Clamp01((k - 0.12f) / 0.88f);
            Place(_shock2, _ground, Mathf.Lerp(width * 0.3f, width * 2.4f, Mathf.Sqrt(k2)), Mathf.Lerp(0.3f, 1.2f, k2),
                  new Color(Core.r, Core.g, Core.b, k2 > 0f ? 0.8f * (1f - k2) : 0f));
            float dt = Time.deltaTime;
            foreach (var b in _bolts)
            {
                if (!b.blast) continue;
                b.timer -= dt;
                if (b.timer <= 0f) Reshape(b);
                bool on = Random.value < 1f - k;
                b.glow.enabled = b.line.enabled = on;
                if (!on) continue;
                for (int i = 0; i < b.shape.Length; i++)
                {
                    var p = _ground + new Vector3(b.shape[i].x * 1.4f, b.shape[i].y, 0f);
                    b.glow.SetPosition(i, p);
                    b.line.SetPosition(i, p);
                }
                Tint(b.glow, new Color(Cyan.r, Cyan.g, Cyan.b, 0.6f * (1f - k)));
                Tint(b.line, new Color(Core.r, Core.g, Core.b, 1f - k));
            }
            if (k >= 1f && _sparks.Count == 0) Destroy(gameObject);
        }

        private void AddSpark(Vector3 at, Vector2 velocity, float life)
        {
            var s = new Spark { sr = Sprite("Spark", _glow, SortBall + 2), velocity = velocity, life = life, maxLife = life };
            s.sr.transform.position = at;
            _sparks.Add(s);
        }

        private void UpdateSparks(float dt)
        {
            for (int i = _sparks.Count - 1; i >= 0; i--)
            {
                var s = _sparks[i];
                if (s.life <= 0f) { Destroy(s.sr.gameObject); _sparks.RemoveAt(i); continue; }
                s.velocity.y -= 14f * dt;
                s.sr.transform.position += (Vector3)(s.velocity * dt);
                float k = s.life / s.maxLife;
                float size = 0.18f * k + 0.04f;
                s.sr.transform.localScale = Scale(s.sr, size, size);
                s.sr.color = Color.Lerp(Cyan, Core, k) * new Color(1f, 1f, 1f, k);
            }
        }

        private static void Place(SpriteRenderer sr, Vector3 at, float w, float h, Color c)
        {
            sr.transform.position = at;
            sr.transform.localScale = Scale(sr, w, h);
            sr.color = c;
        }

        private static Vector3 Scale(SpriteRenderer sr, float w, float h)
        {
            if (sr.sprite == null) return Vector3.one;
            var size = sr.sprite.bounds.size;
            return new Vector3(w / Mathf.Max(0.001f, size.x), h / Mathf.Max(0.001f, size.y), 1f);
        }

        private static void Tint(LineRenderer lr, Color c)
        {
            lr.startColor = c;
            lr.endColor = new Color(c.r, c.g, c.b, c.a * 0.4f);
        }
    }
}
