using System.Collections.Generic;
using UnityEngine;

namespace RogueProtocol.Gameplay
{
    /// <summary>
    /// SENTRY's look: blue lightning always crackling off his eye. A few jagged bolts stream back from the eye toward
    /// the back of his head (white-hot cores in a blue glow), with a couple of short sparks and a soft halo; each bolt
    /// re-forks every few hundredths of a second and now and then blinks out, and the tips lag behind when he moves
    /// so they trail. The eye's position comes from the sprite he is showing (EyeTrack.json, written by
    /// Tools/fighter1_arena_frames.py eyetrack), so it stays on his face through every move; it fades where his head
    /// hides the eye (mid-backflip). Freezes with hit-stop (it runs on scaled time).
    /// </summary>
    public class EyeLightning : MonoBehaviour
    {
        [Tooltip("The fighter's body sprite: its current frame picks the eye position; its scale gives facing.")]
        [SerializeField] private SpriteRenderer body;
        [SerializeField] private Material material;
        [Tooltip("Soft round glow (halo around the eye).")]
        [SerializeField] private Sprite glowSprite;
        [SerializeField] private int sortingOrder = 14;

        [Header("Eye per frame")]
        [Tooltip("Sprite names, matching frameEyes.")]
        [SerializeField] private string[] frameNames = new string[0];
        [Tooltip("Eye position from the feet (sprite pivot) facing right, in world units (x, y); z = how far in front of "
               + "the head's middle it is (below 0 the head hides it).")]
        [SerializeField] private Vector3[] frameEyes = new Vector3[0];
        [Tooltip("Used for frames missing from the table.")]
        [SerializeField] private Vector2 fallbackEye = new Vector2(0.03f, 3.67f);

        [Header("Bolts")]
        [SerializeField] private int boltCount = 4;
        [Tooltip("Length of a trailing bolt (world units, min / max).")]
        [SerializeField] private Vector2 boltLength = new Vector2(0.26f, 0.46f);
        [Tooltip("Degrees either side of straight back the bolts fan out.")]
        [SerializeField] private float spread = 22f;
        [Tooltip("Degrees the fan tilts upward.")]
        [SerializeField] private float rise = 4f;
        [SerializeField] private int segments = 6;
        [Tooltip("How sharply each segment kinks (radians either way).")]
        [SerializeField] private float kink = 0.9f;
        [Tooltip("Seconds between a bolt re-forking (random between these).")]
        [SerializeField] private Vector2 redrawSeconds = new Vector2(0.04f, 0.1f);
        [Tooltip("Chance a bolt blinks out for one re-fork.")]
        [SerializeField] private float blinkChance = 0.15f;
        [SerializeField] private int sparkCount = 2;
        [SerializeField] private Vector2 sparkLength = new Vector2(0.06f, 0.11f);
        [Tooltip("When he moves, the bolt tips lag behind by his speed times this (seconds), up to maxTrail units.")]
        [SerializeField] private float trailDrag = 0.045f;
        [SerializeField] private float maxTrail = 0.35f;

        [Header("Look")]
        [SerializeField] private Color boltColor = new Color(0.27f, 0.59f, 1f, 1f);
        [SerializeField] private Color coreColor = new Color(0.88f, 0.96f, 1f, 1f);
        [SerializeField] private Color glowColor = new Color(0.3f, 0.6f, 1f, 0.3f);
        [SerializeField] private float boltWidth = 0.022f;
        [SerializeField] private float coreWidth = 0.008f;
        [SerializeField] private float glowWidth = 0.075f;
        [SerializeField] private Color haloColor = new Color(0.31f, 0.63f, 1f, 0.6f);
        [SerializeField] private float haloSize = 0.24f;
        [SerializeField] private float dotSize = 0.06f;

        private class Bolt
        {
            public LineRenderer glow, blue, core;
            public Vector2[] shape;          // offsets from the eye, facing right (world units)
            public float timer;
            public bool on;
            public bool spark;
        }

        private readonly List<Bolt> _bolts = new List<Bolt>();
        private Dictionary<string, Vector3> _eyes;
        private SpriteRenderer _halo, _dot;
        private Vector3 _lastEye;
        private Vector2 _trail;
        private bool _hasLast;

        /// <summary>Fills the per-frame eye table (editor scene generation).</summary>
        public void Configure(SpriteRenderer bodyRenderer, Material mat, Sprite glow, string[] names, Vector3[] eyes, Vector2 fallback)
        {
            body = bodyRenderer;
            material = mat;
            glowSprite = glow;
            frameNames = names;
            frameEyes = eyes;
            fallbackEye = fallback;
        }

        private void Awake()
        {
            _eyes = new Dictionary<string, Vector3>();
            for (int i = 0; i < Mathf.Min(frameNames.Length, frameEyes.Length); i++) _eyes[frameNames[i]] = frameEyes[i];
            _halo = Glow("EyeHalo", sortingOrder - 1);
            _dot = Glow("EyeCore", sortingOrder + 2);
            for (int i = 0; i < boltCount + sparkCount; i++)
            {
                var b = new Bolt
                {
                    glow = Line($"BoltGlow_{i}", sortingOrder - 1, glowWidth),
                    blue = Line($"Bolt_{i}", sortingOrder, boltWidth),
                    core = Line($"BoltCore_{i}", sortingOrder + 1, coreWidth),
                    shape = new Vector2[segments + 1],
                    spark = i >= boltCount,
                };
                Reshape(b);
                b.timer = Random.Range(0f, redrawSeconds.y);
                _bolts.Add(b);
            }
        }

        private SpriteRenderer Glow(string name, int order)
        {
            var sr = new GameObject(name).AddComponent<SpriteRenderer>();
            sr.transform.SetParent(transform, false);
            sr.sprite = glowSprite;
            sr.sortingOrder = order;
            if (material != null) sr.sharedMaterial = material;
            return sr;
        }

        private LineRenderer Line(string name, int order, float width)
        {
            var lr = new GameObject(name).AddComponent<LineRenderer>();
            lr.transform.SetParent(transform, false);
            lr.useWorldSpace = true;
            lr.positionCount = segments + 1;
            lr.widthMultiplier = width;
            lr.widthCurve = new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(1f, 0.35f));   // thinning to the tip
            lr.numCapVertices = 2;
            lr.numCornerVertices = 1;
            if (material != null) lr.sharedMaterial = material;
            lr.sortingOrder = order;
            return lr;
        }

        /// <summary>A new jagged path: a trailing bolt fans back from the eye, a spark flicks off in any direction.</summary>
        private void Reshape(Bolt b)
        {
            float angle = b.spark ? Random.Range(0f, Mathf.PI * 2f)
                                  : (180f - rise + Random.Range(-spread, spread)) * Mathf.Deg2Rad;
            float length = b.spark ? Random.Range(sparkLength.x, sparkLength.y) : Random.Range(boltLength.x, boltLength.y);
            float step = length / segments;
            var p = Vector2.zero;
            b.shape[0] = p;
            for (int i = 1; i <= segments; i++)
            {
                float a = angle + Random.Range(-kink, kink);
                p += new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * step;
                b.shape[i] = p;
            }
            b.on = Random.value >= blinkChance;
        }

        private void LateUpdate()
        {
            bool show = body != null && body.enabled && body.sprite != null && body.gameObject.activeInHierarchy;
            if (!show)
            {
                SetEnabled(false);
                _hasLast = false;
                return;
            }

            var e = _eyes != null && _eyes.TryGetValue(body.sprite.name, out var found)
                ? found : new Vector3(fallbackEye.x, fallbackEye.y, 0.03f);
            var eye = body.transform.TransformPoint(new Vector3(e.x, e.y, 0f));
            float facing = Mathf.Sign(body.transform.lossyScale.x);
            float visible = Mathf.Clamp01((e.z + 0.002f) / 0.012f);          // hidden behind his head mid-flip
            float dt = Time.deltaTime;

            // Trailing: the tips lag behind his movement (but not when he turns around or teleports).
            if (_hasLast && dt > 0f)
            {
                var v = (Vector2)(eye - _lastEye) / dt;
                var want = Vector2.ClampMagnitude(-v * trailDrag, maxTrail);
                if (v.sqrMagnitude > 900f) want = Vector2.zero;
                _trail = Vector2.Lerp(_trail, want, 1f - Mathf.Exp(-14f * dt));
            }
            _lastEye = eye;
            _hasLast = true;

            float flicker = 0.82f + 0.18f * Mathf.PerlinNoise(Time.time * 18f, 0.3f);
            SetEnabled(visible > 0.01f);
            if (visible <= 0.01f) return;

            Flare(_halo, eye, haloSize * (0.9f + 0.15f * flicker), Fade(haloColor, visible * flicker));
            Flare(_dot, eye, dotSize, Fade(coreColor, visible));

            foreach (var b in _bolts)
            {
                b.timer -= dt;
                if (b.timer <= 0f)
                {
                    Reshape(b);
                    b.timer = Random.Range(redrawSeconds.x, redrawSeconds.y);
                }
                bool on = b.on;
                b.glow.enabled = b.blue.enabled = b.core.enabled = on;
                if (!on) continue;
                int n = b.shape.Length;
                for (int i = 0; i < n; i++)
                {
                    float t = i / (float)(n - 1);
                    var s = b.shape[i];
                    var p = eye + new Vector3(s.x * facing, s.y, 0f) + (Vector3)(_trail * (b.spark ? 0.3f * t : t * t));
                    b.glow.SetPosition(i, p);
                    b.blue.SetPosition(i, p);
                    b.core.SetPosition(i, p);
                }
                float a = visible * flicker * Random.Range(0.75f, 1f);
                SetColor(b.glow, glowColor, a);
                SetColor(b.blue, boltColor, a);
                SetColor(b.core, coreColor, a);
            }
        }

        private void SetEnabled(bool on)
        {
            if (_halo != null) _halo.enabled = on;
            if (_dot != null) _dot.enabled = on;
            if (on) return;
            foreach (var b in _bolts) b.glow.enabled = b.blue.enabled = b.core.enabled = false;
        }

        private static void SetColor(LineRenderer lr, Color c, float alpha)
        {
            lr.startColor = Fade(c, alpha);
            lr.endColor = Fade(c, alpha * 0.45f);          // fading out toward the tip
        }

        private static Color Fade(Color c, float k)
        {
            c.a *= Mathf.Clamp01(k);
            return c;
        }

        private static void Flare(SpriteRenderer sr, Vector3 at, float size, Color color)
        {
            if (sr.sprite == null) return;
            var s = sr.sprite.bounds.size;
            sr.transform.position = at;
            sr.transform.localScale = new Vector3(size / s.x, size / s.y, 1f);
            sr.color = color;
        }
    }
}
