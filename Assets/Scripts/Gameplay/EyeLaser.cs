using System.Collections.Generic;
using RogueProtocol.Audio;
using UnityEngine;

namespace RogueProtocol.Gameplay
{
    /// <summary>
    /// SENTRY's special (key 3): a blue laser from his eye. Charge (the eye glows brighter and sparks of energy pull
    /// into it), fire (a flickering beam with a white-hot core shoots down at an angle into the floor in front of him,
    /// a burning flare where it strikes, sparks bursting off the floor and a light camera shake), then fade. While it
    /// fires: a violet aura around the beam, energy pulses racing down it, crackling lightning arcs along it, a lens
    /// streak across the eye, shockwave rings on the floor where it first strikes and a glowing scorch that lingers
    /// after. Built in code from a glow sprite, a beam strip and a ring; the eye position is an offset from the
    /// fighter's feet when facing right.
    /// </summary>
    public class EyeLaser : MonoBehaviour
    {
        [Header("Art")]
        [Tooltip("Horizontal band, bright in the middle (Tools/make_laser_art.py).")]
        [SerializeField] private Sprite beamSprite;
        [Tooltip("Soft round glow (eye flare, impact flare, sparks).")]
        [SerializeField] private Sprite glowSprite;
        [Tooltip("Soft ring (shockwave on the floor).")]
        [SerializeField] private Sprite ringSprite;
        [SerializeField] private Material material;
        [SerializeField] private int sortingOrder = 12;

        [Header("Placement")]
        [Tooltip("Eye position relative to the fighter's feet, facing right (world units).")]
        [SerializeField] private Vector2 eyeOffset = new Vector2(0.1f, 3.8f);
        [Tooltip("Degrees below horizontal the beam points (0 = straight ahead).")]
        [SerializeField] private float downAngle = 22f;
        [Tooltip("If the floor point is off screen, the beam stops this far inside the edge of the camera's view.")]
        [SerializeField] private float edgeInset = 0.4f;

        [Header("Timing")]
        [SerializeField] private float chargeSeconds = 0.35f;
        [SerializeField] private float fireSeconds = 0.55f;
        [SerializeField] private float fadeSeconds = 0.2f;
        [Tooltip("Seconds for the beam to shoot out to its full length.")]
        [SerializeField] private float extendSeconds = 0.07f;

        [Header("Look")]
        [SerializeField] private Color beamColor = new Color(0.2f, 0.6f, 1f, 0.95f);
        [SerializeField] private Color coreColor = new Color(0.85f, 0.97f, 1f, 1f);
        [SerializeField] private float beamWidth = 0.75f;
        [SerializeField] private float coreWidth = 0.2f;
        [SerializeField] private float shake = 0.06f;
        [SerializeField] private Color auraColor = new Color(0.45f, 0.4f, 1f, 0.28f);
        [SerializeField] private Color arcColor = new Color(0.8f, 0.95f, 1f, 0.9f);
        [Tooltip("Seconds the scorch on the floor glows after the beam stops.")]
        [SerializeField] private float scorchSeconds = 1.2f;

        [Header("Sound")]
        [SerializeField] private AudioClip chargeSound;
        [SerializeField] private AudioClip fireSound;

        public bool Busy => _phase != Phase.Idle;
        /// <summary>Length of the last beam.</summary>
        public float Range { get; private set; } = 12f;
        /// <summary>How far ahead of him (horizontally) the last beam reached, for hit checks.</summary>
        public float Reach => Range * Mathf.Cos(downAngle * Mathf.Deg2Rad) + Mathf.Abs(eyeOffset.x);
        /// <summary>Where the beam starts (his eye) for the current facing.</summary>
        public Vector3 EyePosition => EyeWorld();
        /// <summary>Unit direction of the beam for the current facing.</summary>
        public Vector3 Direction => BeamDirection();

        private enum Phase { Idle, Charge, Fire, Fade }

        private class Spark
        {
            public SpriteRenderer sr;
            public Vector2 velocity;
            public float life, maxLife, size;
            public bool inward;               // charge sparks pull into the eye
            public bool gravity;              // impact sparks fall; energy pulses fly straight down the beam
        }

        private Phase _phase;
        private float _t;
        private bool _facingRight = true;
        private System.Func<bool> _onFire;
        private System.Func<Vector3, Vector3, float> _blocker;
        private bool _blocked;            // the hit connected: the beam stops on the target's body
        private bool _onBody;             // this frame the beam ends on the body (not the floor)
        private SpriteRenderer _glow, _core, _eyeFlare, _impact, _aura, _streak, _scorch;
        private SpriteRenderer[] _rings;
        private LineRenderer[] _arcs;
        private float _scorchLeft, _ringT = -1f, _arcTimer, _pulseTimer;
        private bool _struck;
        private Vector3 _hitPoint;
        private readonly List<Spark> _sparks = new List<Spark>();
        private Transform _camera;
        private Vector3 _cameraHome;
        private float _sparkTimer;

        private void Awake()
        {
            _scorch = Part("Scorch", glowSprite, 6);                           // on the floor, behind him
            _aura = Part("BeamAura", beamSprite, sortingOrder - 1);
            _glow = Part("BeamGlow", beamSprite, sortingOrder);
            _core = Part("BeamCore", beamSprite, sortingOrder + 1);
            _eyeFlare = Part("EyeFlare", glowSprite, sortingOrder + 2);
            _impact = Part("ImpactFlare", glowSprite, sortingOrder + 2);
            _streak = Part("EyeStreak", glowSprite, sortingOrder + 3);
            _rings = new[] { Part("ShockRingA", ringSprite, sortingOrder - 1), Part("ShockRingB", ringSprite, sortingOrder - 1) };
            _arcs = new LineRenderer[2];
            for (int i = 0; i < _arcs.Length; i++)
            {
                var lr = new GameObject($"Arc_{i}").AddComponent<LineRenderer>();
                lr.transform.SetParent(transform, false);
                lr.useWorldSpace = true;
                lr.positionCount = 16;
                lr.widthMultiplier = 0.04f;
                lr.numCapVertices = 2;
                if (material != null) lr.sharedMaterial = material;
                lr.sortingOrder = sortingOrder + 2;
                lr.enabled = false;
                _arcs[i] = lr;
            }
            _scorch.enabled = false;
            foreach (var r in _rings) r.enabled = false;
            SetVisible(false);
        }

        private SpriteRenderer Part(string name, Sprite sprite, int order)
        {
            var sr = new GameObject(name).AddComponent<SpriteRenderer>();
            sr.transform.SetParent(transform, false);
            sr.sprite = sprite;
            sr.sortingOrder = order;
            if (material != null) sr.sharedMaterial = material;
            return sr;
        }

        private void SetVisible(bool on)
        {
            _glow.enabled = _core.enabled = _impact.enabled = on;
            _eyeFlare.enabled = on;
            _aura.enabled = _streak.enabled = on;
            if (_arcs != null) foreach (var a in _arcs) a.enabled = on;
        }

        /// <summary>
        /// Charges and fires. <paramref name="onFire"/> runs the moment the beam goes out (for the hit) and returns
        /// whether it connected; if so, <paramref name="blocker"/> (distance along the beam from the eye to the
        /// target's body, or infinity) stops the beam on the target every frame, following it as it is knocked back.
        /// </summary>
        public void Fire(bool facingRight, System.Func<bool> onFire, System.Func<Vector3, Vector3, float> blocker = null)
        {
            if (Busy) return;
            _facingRight = facingRight;
            _onFire = onFire;
            _blocker = blocker;
            _blocked = _onBody = false;
            _phase = Phase.Charge;
            _t = 0f;
            _sparkTimer = 0f;
            _struck = false;
            if (chargeSound != null) UiAudio.Play(chargeSound, 0.6f, 1f);
            _eyeFlare.enabled = true;
        }

        private Vector3 EyeWorld()
        {
            var root = transform.parent != null ? transform.parent.position : transform.position;
            return root + new Vector3(eyeOffset.x * (_facingRight ? 1f : -1f), eyeOffset.y, 0f);
        }

        /// <summary>Unit direction of the beam: ahead and down by <see cref="downAngle"/>.</summary>
        private Vector3 BeamDirection()
        {
            float a = downAngle * Mathf.Deg2Rad;
            return new Vector3(Mathf.Cos(a) * (_facingRight ? 1f : -1f), -Mathf.Sin(a), 0f);
        }

        /// <summary>From the eye to the floor (his feet's height) along the beam, or to the screen edge if nearer.</summary>
        private float BeamLength(Vector3 eye)
        {
            var dirV = BeamDirection();
            float floorY = transform.parent != null ? transform.parent.position.y : eye.y - 4f;
            float toFloor = dirV.y < -0.01f ? (eye.y - floorY) / -dirV.y : 30f;
            var cam = Camera.main;
            if (cam == null || !cam.orthographic) return Mathf.Max(1f, toFloor);
            float half = cam.orthographicSize * cam.aspect;
            float edge = cam.transform.position.x + (_facingRight ? half - edgeInset : -half + edgeInset);
            float toEdge = Mathf.Abs(edge - eye.x) / Mathf.Max(0.05f, Mathf.Abs(dirV.x));
            return Mathf.Max(1f, Mathf.Min(toFloor, toEdge));
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            UpdateSparks(dt);
            UpdateAfterglow(dt);
            if (_phase == Phase.Idle) return;
            _t += dt;
            var eye = EyeWorld();
            float dir = _facingRight ? 1f : -1f;
            var beamDir = BeamDirection();
            float flicker = 0.85f + 0.15f * Mathf.Sin(Time.time * 70f) * Mathf.Sin(Time.time * 23f);

            switch (_phase)
            {
                case Phase.Charge:
                {
                    float k = Mathf.Clamp01(_t / chargeSeconds);
                    Flare(_eyeFlare, eye, Mathf.Lerp(0.15f, 0.75f, k * k), new Color(0.5f, 0.85f, 1f, 0.4f + 0.6f * k));
                    _sparkTimer -= dt;
                    if (_sparkTimer <= 0f)
                    {
                        _sparkTimer = 0.025f;
                        float a = Random.Range(0f, Mathf.PI * 2f), r = Random.Range(0.5f, 1.0f);
                        SpawnSpark(eye + new Vector3(Mathf.Cos(a), Mathf.Sin(a)) * r, Vector2.zero, 0.25f, 0.07f, true, false);
                    }
                    if (_t >= chargeSeconds)
                    {
                        _phase = Phase.Fire;
                        _t = 0f;
                        Range = BeamLength(eye);
                        if (fireSound != null) UiAudio.Play(fireSound, 0.7f, 1f);
                        SetVisible(true);
                        StartShake();
                        _blocked = _onFire != null && _onFire() && _blocker != null;
                    }
                    break;
                }
                case Phase.Fire:
                case Phase.Fade:
                {
                    float fade = _phase == Phase.Fade ? 1f - Mathf.Clamp01(_t / fadeSeconds) : 1f;
                    float extend = Mathf.Clamp01(_t / extendSeconds);
                    if (_phase == Phase.Fade) extend = 1f;
                    // Stops on the target's body when the hit connected (and while the target is still in its path).
                    float fullLength = Range;
                    _onBody = false;
                    if (_blocked)
                    {
                        float d = _blocker(eye, beamDir);
                        if (d < fullLength) { fullLength = Mathf.Max(0.3f, d); _onBody = true; }
                    }
                    float length = fullLength * (1f - (1f - extend) * (1f - extend));
                    float widthPulse = (1f + 0.12f * Mathf.Sin(Time.time * 45f)) * fade;
                    Beam(_aura, eye, beamDir, length, beamWidth * 2.4f * (1f + 0.2f * Mathf.Sin(Time.time * 9f)) * fade,
                         Fade(auraColor, fade));
                    Beam(_glow, eye, beamDir, length, beamWidth * widthPulse, Fade(beamColor, flicker * fade));
                    Beam(_core, eye, beamDir, length, coreWidth * (0.7f + 0.3f * fade), Fade(coreColor, fade));
                    Flare(_eyeFlare, eye, 1.0f * (0.9f + 0.1f * flicker) * (0.5f + 0.5f * fade), Fade(new Color(0.75f, 0.95f, 1f, 1f), fade));
                    var hit = eye + beamDir * length;
                    // Lens streak across the eye.
                    StretchFlare(_streak, eye, new Vector2(2.6f * (0.85f + 0.15f * flicker), 0.13f) * (0.4f + 0.6f * fade),
                                 Fade(new Color(0.7f, 0.92f, 1f, 0.9f), fade));
                    UpdateArcs(eye, beamDir, length, fade, dt);
                    if (_phase == Phase.Fire)
                    {
                        // Energy pulses racing from the eye down the beam.
                        _pulseTimer -= dt;
                        if (_pulseTimer <= 0f && extend >= 1f)
                        {
                            _pulseTimer = 0.045f;
                            const float speed = 34f;
                            SpawnSpark(eye, beamDir * speed, length / speed, Random.Range(0.22f, 0.34f), false, false);
                        }
                        // First strike on the floor: shockwave rings and the scorch (not when it ends on the body).
                        if (!_onBody)
                        {
                            if (extend >= 1f && !_struck)
                            {
                                _struck = true;
                                _ringT = 0f;
                            }
                            _hitPoint = hit;
                            _scorchLeft = scorchSeconds;
                        }
                    }
                    // On the body the flare is bigger and hotter (white core bleeding into blue).
                    float flareSize = _onBody ? 2.1f + 0.5f * Mathf.Sin(Time.time * 60f) : 1.5f + 0.35f * Mathf.Sin(Time.time * 50f);
                    var flareColor = _onBody ? new Color(0.8f, 0.95f, 1f, 1f) : new Color(0.55f, 0.85f, 1f, 1f);
                    Flare(_impact, hit, flareSize * extend * fade, Fade(flareColor, extend * fade));
                    if (_phase == Phase.Fire && extend >= 1f)
                    {
                        _sparkTimer -= dt;
                        if (_sparkTimer <= 0f)
                        {
                            _sparkTimer = _onBody ? 0.012f : 0.018f;
                            if (_onBody)
                            {
                                // Splash back off the body toward him, fanning up and down, then falling.
                                var v = new Vector2(-Random.Range(2f, 7f) * dir, Random.Range(-2.5f, 5f));
                                SpawnSpark(hit, v, Random.Range(0.2f, 0.45f), Random.Range(0.06f, 0.14f), false, true);
                            }
                            else
                            {
                                // Burst up and back off the floor where it strikes.
                                var v = new Vector2(Random.Range(-4f, 2f) * dir, Random.Range(1.5f, 6f));
                                SpawnSpark(hit, v, Random.Range(0.25f, 0.5f), Random.Range(0.06f, 0.13f), false, true);
                            }
                        }
                    }
                    UpdateShake(_phase == Phase.Fire ? 1f : fade);
                    if (_phase == Phase.Fire && _t >= fireSeconds) { _phase = Phase.Fade; _t = 0f; }
                    else if (_phase == Phase.Fade && _t >= fadeSeconds)
                    {
                        _phase = Phase.Idle;
                        SetVisible(false);
                        StopShake();
                    }
                    break;
                }
            }
        }

        private static Color Fade(Color c, float k)
        {
            c.a *= Mathf.Clamp01(k);
            return c;
        }

        /// <summary>Stretches a beam sprite from <paramref name="from"/> along <paramref name="direction"/>.</summary>
        private void Beam(SpriteRenderer sr, Vector3 from, Vector3 direction, float length, float width, Color color)
        {
            if (sr.sprite == null) return;
            var size = sr.sprite.bounds.size;
            sr.transform.position = from + direction * (length * 0.5f);
            sr.transform.rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg);
            sr.transform.localScale = new Vector3(length / size.x, Mathf.Max(0.001f, width) / size.y, 1f);
            sr.color = color;
        }

        private static void Flare(SpriteRenderer sr, Vector3 at, float size, Color color)
        {
            if (sr.sprite == null) return;
            var s = sr.sprite.bounds.size;
            sr.transform.position = at;
            sr.transform.localScale = new Vector3(size / s.x, size / s.y, 1f);
            sr.color = color;
        }

        private static void StretchFlare(SpriteRenderer sr, Vector3 at, Vector2 size, Color color)
        {
            if (sr.sprite == null) return;
            var s = sr.sprite.bounds.size;
            sr.transform.position = at;
            sr.transform.localScale = new Vector3(size.x / s.x, size.y / s.y, 1f);
            sr.color = color;
        }

        /// <summary>Two jagged lightning arcs crackling along the beam, re-drawn every few hundredths of a second.</summary>
        private void UpdateArcs(Vector3 eye, Vector3 dir, float length, float fade, float dt)
        {
            if (_arcs == null) return;
            _arcTimer -= dt;
            bool redraw = _arcTimer <= 0f;
            if (redraw) _arcTimer = 0.035f;
            var normal = new Vector3(-dir.y, dir.x, 0f);
            foreach (var lr in _arcs)
            {
                lr.enabled = fade > 0.02f;
                var c = Fade(arcColor, fade * Random.Range(0.6f, 1f));
                lr.startColor = c;
                lr.endColor = Fade(arcColor, fade * 0.4f);
                if (!redraw) continue;
                int n = lr.positionCount;
                for (int i = 0; i < n; i++)
                {
                    float t = i / (float)(n - 1);
                    float jitter = (i == 0 || i == n - 1) ? 0f : Random.Range(-1f, 1f) * beamWidth * 0.38f;
                    lr.SetPosition(i, eye + dir * (length * t) + normal * jitter);
                }
            }
        }

        /// <summary>Shockwave rings and the scorch on the floor, which outlive the beam.</summary>
        private void UpdateAfterglow(float dt)
        {
            if (_ringT >= 0f)
            {
                _ringT += dt;
                for (int i = 0; i < _rings.Length; i++)
                {
                    float t = (_ringT - i * 0.09f) / 0.4f;
                    var r = _rings[i];
                    r.enabled = t > 0f && t < 1f;
                    if (!r.enabled) continue;
                    float e = 1f - (1f - t) * (1f - t);
                    StretchFlare(r, _hitPoint, new Vector2(Mathf.Lerp(0.4f, 3.2f, e), Mathf.Lerp(0.12f, 0.9f, e)),
                                 new Color(0.6f, 0.9f, 1f, 1f - t));
                }
                if (_ringT > 0.6f) _ringT = -1f;
            }
            if (_scorchLeft > 0f)
            {
                _scorchLeft -= _phase == Phase.Fire ? 0f : dt;
                float k = Mathf.Clamp01(_scorchLeft / scorchSeconds);
                _scorch.enabled = k > 0f;
                float flick = 0.9f + 0.1f * Mathf.Sin(Time.time * 30f);
                StretchFlare(_scorch, _hitPoint, new Vector2(1.9f, 0.4f) * (0.7f + 0.3f * k),
                             new Color(0.45f, 0.75f, 1f, 0.75f * k * flick));
            }
            else if (_scorch != null && _scorch.enabled) _scorch.enabled = false;
        }

        // ---------- sparks ----------

        private void SpawnSpark(Vector3 at, Vector2 velocity, float life, float size, bool inward, bool gravity)
        {
            Spark spark = null;
            foreach (var s in _sparks)
                if (s.life <= 0f) { spark = s; break; }
            if (spark == null)
            {
                spark = new Spark { sr = Part("Spark", glowSprite, sortingOrder + 2) };
                _sparks.Add(spark);
            }
            spark.sr.enabled = true;
            spark.sr.transform.position = at;
            spark.velocity = velocity;
            spark.life = spark.maxLife = life;
            spark.size = size;
            spark.inward = inward;
            spark.gravity = gravity;
        }

        private void UpdateSparks(float dt)
        {
            var eye = EyeWorld();
            foreach (var s in _sparks)
            {
                if (s.life <= 0f) continue;
                s.life -= dt;
                if (s.life <= 0f) { s.sr.enabled = false; continue; }
                var p = s.sr.transform.position;
                if (s.inward) p = Vector3.Lerp(p, eye, 1f - Mathf.Exp(-14f * dt));     // pulled into the eye
                else
                {
                    if (s.gravity) s.velocity += Vector2.down * 9f * dt;                 // flung off and falling
                    p += (Vector3)(s.velocity * dt);
                }
                s.sr.transform.position = p;
                float k = s.life / s.maxLife;
                Flare(s.sr, p, s.size * (0.5f + 0.5f * k), new Color(0.6f, 0.9f, 1f, k));
            }
        }

        // ---------- camera shake ----------

        private void StartShake()
        {
            var cam = Camera.main;
            if (cam == null) return;
            _camera = cam.transform;
            _cameraHome = _camera.position;
        }

        private void UpdateShake(float k)
        {
            if (_camera == null) return;
            _camera.position = _cameraHome + (Vector3)(Random.insideUnitCircle * shake * k);
        }

        private void StopShake()
        {
            if (_camera != null) _camera.position = _cameraHome;
            _camera = null;
        }

        private void OnDisable() => StopShake();
    }
}
