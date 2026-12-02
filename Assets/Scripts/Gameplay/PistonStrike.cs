using System.Collections.Generic;
using UnityEngine;

namespace RogueProtocol.Gameplay
{
    /// <summary>
    /// LANKYLEGS' special (key L): Piston Strike. The fighter chambers his knee and holds it while the leg's hydraulics
    /// charge (the hip, knee and foot glow brighter, sparks are drawn into the knee, steam vents from the joints and
    /// rolls along the floor, and he trembles); then the leg locks out and a telescoping piston rams out of the sole in
    /// a fraction of a second, stops where it meets the target, holds with a shudder, and retracts.
    /// The hit lands the moment the piston is fully out. Runs on scaled time, so it freezes with hit-stop.
    /// The fighter's pose comes from his own Piston frames; this only draws the piston and its effects.
    /// </summary>
    public class PistonStrike : MonoBehaviour
    {
        [Header("Art")]
        [Tooltip("Plain white square, stretched into the piston's segments.")]
        [SerializeField] private Sprite square;
        [SerializeField] private Sprite glow;
        [SerializeField] private Sprite ring;
        [SerializeField] private Material material;
        [SerializeField] private int sortingOrder = 11;

        [Header("Placement")]
        [Tooltip("Middle of the sole when the leg is locked out (units from the fighter's feet, facing right).")]
        [SerializeField] private Vector2 footOffset = new Vector2(3f, 3f);
        [Tooltip("How far the piston telescopes out past the foot at full stroke.")]
        [SerializeField] private float extension = 6.5f;
        [Tooltip("The raised leg's joints and the standing foot in the held pose (units from the feet, facing right; " +
                 "measured on Piston frame poseHoldFrame).")]
        [SerializeField] private Vector2 chargeHip = new Vector2(0.85f, 3.1f);
        [SerializeField] private Vector2 chargeKnee = new Vector2(1.77f, 2.43f);
        [SerializeField] private Vector2 chargeFoot = new Vector2(1.78f, 1.21f);
        [SerializeField] private Vector2 standingFoot = new Vector2(0.8f, 0.2f);
        [Tooltip("The fighter's sprite: it trembles while charging. Optional.")]
        [SerializeField] private Transform body;

        [Header("Timing (seconds)")]
        [Tooltip("From pressing L until the piston launches.")]
        [SerializeField] private float chargeSeconds = 1.5f;
        [Tooltip("Piston frame held while charging (knee chambered), and the frame where the leg is locked out.")]
        [SerializeField] private int poseHoldFrame = 12;
        [SerializeField] private int poseHitFrame = 16;
        [SerializeField] private float extendSeconds = 0.06f;
        [SerializeField] private float holdSeconds = 0.16f;
        [SerializeField] private float retractSeconds = 0.12f;

        [Header("Look")]
        [SerializeField] private Color metal = new Color(0.5f, 0.56f, 0.68f);
        [SerializeField] private Color energy = new Color(0.1f, 0.85f, 1f);
        [Tooltip("Nested sleeves, thickest at the foot.")]
        [SerializeField] private int segments = 3;
        [SerializeField] private float baseWidth = 0.36f;
        [Tooltip("How far he shakes by the end of the charge.")]
        [SerializeField] private float tremble = 0.035f;

        [Header("Sound")]
        [SerializeField] private AudioClip chargeSound;
        [SerializeField] private AudioClip fireSound;

        private enum Phase { Idle, Charge, Extend, Hold, Retract }

        public bool Busy => _phase != Phase.Idle;
        public bool Charging => _phase == Phase.Charge;

        /// <summary>The Piston frame to show while charging: up to the chambered knee, held there, then out to the
        /// locked leg just in time for the launch.</summary>
        public float ChargePoseFrame(float fps)
        {
            _poseFps = Mathf.Max(1f, fps);
            return Mathf.Max(Mathf.Min(_t * fps, poseHoldFrame), poseHitFrame - Mathf.Max(0f, chargeSeconds - _t) * fps);
        }

        /// <summary>Furthest the piston reaches in front of the fighter's feet.</summary>
        public float Reach => footOffset.x + extension;

        private class Puff
        {
            public SpriteRenderer sr;
            public Vector2 velocity;
            public float life, maxLife, size;
            public bool spark;      // a charge spark (straight line, energy colour) rather than steam
        }

        private Phase _phase;
        private float _t;
        private float _facing = 1f;
        private float _stroke;              // full length this time (shorter when the target is close)
        private System.Func<bool> _onFire;
        private System.Func<Vector3, float, float> _stop;
        private bool _connected;

        private readonly List<SpriteRenderer> _sleeves = new List<SpriteRenderer>();
        private readonly List<SpriteRenderer> _cores = new List<SpriteRenderer>();
        private readonly List<SpriteRenderer> _collars = new List<SpriteRenderer>();
        private SpriteRenderer _plate, _plateGlow, _footGlow, _hipGlow, _kneeGlow, _ring;
        private Vector3 _bodyHome;
        private float _poseFps = 60f;
        private readonly List<Puff> _puffs = new List<Puff>();
        private float _puffTimer, _sparkTimer, _ringLife;

        private void Awake()
        {
            for (int i = 0; i < segments; i++)
            {
                _collars.Add(MakeRenderer($"Collar{i}", square, sortingOrder));
                _sleeves.Add(MakeRenderer($"Sleeve{i}", square, sortingOrder + 1));
                _cores.Add(MakeRenderer($"Core{i}", square, sortingOrder + 2));
            }
            _plateGlow = MakeRenderer("PlateGlow", glow, sortingOrder + 3);
            _plate = MakeRenderer("Plate", square, sortingOrder + 4);
            _footGlow = MakeRenderer("FootGlow", glow, sortingOrder + 3);
            _hipGlow = MakeRenderer("HipGlow", glow, sortingOrder + 3);
            _kneeGlow = MakeRenderer("KneeGlow", glow, sortingOrder + 3);
            _ring = MakeRenderer("Shockwave", ring, sortingOrder + 3);
            if (body != null) _bodyHome = body.localPosition;
            HideAll();
        }

        private SpriteRenderer MakeRenderer(string objectName, Sprite sprite, int order)
        {
            var sr = new GameObject(objectName).AddComponent<SpriteRenderer>();
            sr.transform.SetParent(transform, false);
            sr.sprite = sprite;
            sr.sortingOrder = order;
            if (material != null) sr.sharedMaterial = material;
            return sr;
        }

        private void HideAll()
        {
            foreach (var sr in _sleeves) sr.enabled = false;
            foreach (var sr in _cores) sr.enabled = false;
            foreach (var sr in _collars) sr.enabled = false;
            if (_plate != null) _plate.enabled = false;
            if (_plateGlow != null) _plateGlow.enabled = false;
            if (_footGlow != null) _footGlow.enabled = false;
            EndCharge();
        }

        private void EndCharge()
        {
            if (_hipGlow != null) _hipGlow.enabled = false;
            if (_kneeGlow != null) _kneeGlow.enabled = false;
            if (body != null) body.localPosition = _bodyHome;
        }

        /// <param name="facingRight">The fighter's facing.</param>
        /// <param name="onFire">Called once when the piston is fully out; returns true if it connected.</param>
        /// <param name="stop">Given the sole's position and the facing (+1 / -1), how far out the target's body is
        /// (the piston stops there), or infinity if nothing is in the way.</param>
        public void Fire(bool facingRight, System.Func<bool> onFire, System.Func<Vector3, float, float> stop = null)
        {
            _facing = facingRight ? 1f : -1f;
            _onFire = onFire;
            _stop = stop;
            _connected = false;
            _phase = Phase.Charge;
            _t = 0f;
            _puffTimer = _sparkTimer = 0.2f;      // once the knee is up
            Sfx(chargeSound, 0.6f, 0.75f);
        }

        /// <summary>Interrupted (the fighter was hit): pull the piston in and stop.</summary>
        public void Cancel()
        {
            _phase = Phase.Idle;
            HideAll();
        }

        private Vector3 Sole() => At(footOffset);

        /// <summary>A point given in units from the feet (facing right), in the world, for the current facing.</summary>
        private Vector3 At(Vector2 offset) => transform.position + new Vector3(offset.x * _facing, offset.y, 0f);

        private void Update()
        {
            float dt = Time.deltaTime;
            UpdatePuffs(dt);
            UpdateRing(dt);
            if (_phase == Phase.Idle) return;
            _t += dt;
            var sole = Sole();

            switch (_phase)
            {
                case Phase.Charge:
                {
                    UpdateCharge(dt);
                    if (_t >= chargeSeconds)
                    {
                        float room = _stop != null ? _stop(sole, _facing) : float.PositiveInfinity;
                        _stroke = Mathf.Clamp(room, 0.15f, extension);
                        _phase = Phase.Extend;
                        _t = 0f;
                        EndCharge();
                        Sfx(fireSound, 0.85f, 0.8f);
                        // Exhaust: all the built-up steam blasts backward out of the leg as it fires.
                        for (int i = 0; i < 18; i++)
                            SpawnPuff(Vector3.Lerp(At(chargeHip), sole, Random.value),
                                      new Vector2(-_facing * Random.Range(1.5f, 4.5f), Random.Range(-0.8f, 1.6f)), 0.7f, 0.7f);
                    }
                    break;
                }
                case Phase.Extend:
                {
                    float k = Mathf.Clamp01(_t / Mathf.Max(0.01f, extendSeconds));
                    float e = 1f - (1f - k) * (1f - k) * (1f - k);
                    DrawPiston(sole, _stroke * e, 0f);
                    ShowFootGlow(sole, 1.1f, 0.9f);
                    if (k >= 1f)
                    {
                        _connected = _onFire != null && _onFire();
                        // Air shockwave at the tip, bigger when it connects.
                        StartRing(sole + new Vector3(_facing * _stroke, 0f, 0f), _connected ? 2.6f : 1.6f);
                        _phase = Phase.Hold;
                        _t = 0f;
                    }
                    break;
                }
                case Phase.Hold:
                {
                    // Locked out under pressure: the rod shudders and the core flickers.
                    float k = Mathf.Clamp01(_t / Mathf.Max(0.01f, holdSeconds));
                    float shudder = (1f - k) * 0.035f * Mathf.Sin(_t * 140f);
                    DrawPiston(sole, _stroke, shudder);
                    ShowFootGlow(sole, Mathf.Lerp(1.1f, 0.6f, k), Mathf.Lerp(0.9f, 0.4f, k));
                    if (_t >= holdSeconds)
                    {
                        _phase = Phase.Retract;
                        _t = 0f;
                    }
                    break;
                }
                case Phase.Retract:
                {
                    float k = Mathf.Clamp01(_t / Mathf.Max(0.01f, retractSeconds));
                    DrawPiston(sole, _stroke * (1f - k * k), 0f);
                    ShowFootGlow(sole, 0.6f * (1f - k), 0.4f * (1f - k));
                    if (k >= 1f)
                    {
                        _phase = Phase.Idle;
                        HideAll();
                    }
                    break;
                }
            }
        }

        /// <summary>Pressure builds in the raised leg: glowing joints, sparks drawn in, steam, and a growing tremble.</summary>
        private void UpdateCharge(float dt)
        {
            float k = Mathf.Clamp01(_t / Mathf.Max(0.01f, chargeSeconds));
            float pulse = 0.8f + 0.2f * Mathf.Sin(_t * Mathf.Lerp(12f, 40f, k));
            // For the last few frames the leg snaps from the chamber out to the lock-out: the foot's glow goes with it.
            float lockSeconds = Mathf.Max(0.01f, (poseHitFrame - poseHoldFrame) / _poseFps);
            float snap = Mathf.Clamp01(1f - (chargeSeconds - _t) / lockSeconds);
            Vector3 hip = At(chargeHip), knee = At(chargeKnee), foot = Vector3.Lerp(At(chargeFoot), Sole(), snap);
            var c = new Color(energy.r, energy.g, energy.b, Mathf.Lerp(0f, 0.85f, k) * (1f - snap));
            Place(_hipGlow, hip, Vector2.one * Mathf.Lerp(0.4f, 1.1f, k) * pulse, c, c.a > 0.01f);
            Place(_kneeGlow, knee, Vector2.one * Mathf.Lerp(0.4f, 1.5f, k) * pulse, c, c.a > 0.01f);
            ShowFootGlow(foot, Mathf.Lerp(0.35f, 1.3f, k) * pulse, Mathf.Lerp(0f, 0.9f, k));

            if (body != null)
                body.localPosition = _bodyHome + new Vector3(Random.Range(-1f, 1f), Random.Range(-0.4f, 0.4f), 0f) * (tremble * k * k);

            _puffTimer -= dt;
            while (_puffTimer <= 0f)
            {
                _puffTimer += Mathf.Lerp(0.07f, 0.02f, k);
                float r = Random.value;
                if (r < 0.65f)
                {
                    // Vents: jets out of the back of a joint, rising as they spread.
                    var joint = r < 0.2f ? hip : r < 0.45f ? knee : foot;
                    SpawnPuff(joint, new Vector2(-_facing * Random.Range(0.6f, 1.2f + 1.8f * k), Random.Range(0.2f, 1.6f)),
                              Mathf.Lerp(0.5f, 0.8f, k), Mathf.Lerp(0.3f, 0.55f, k));
                }
                else
                {
                    // A cloud rolling out along the floor, both ways.
                    SpawnPuff(At(standingFoot), new Vector2((Random.value < 0.5f ? -1f : 1f) * Random.Range(0.8f, 1.5f + 2f * k),
                              Random.Range(0f, 0.3f)), Mathf.Lerp(0.6f, 1.0f, k), Mathf.Lerp(0.4f, 0.8f, k));
                }
            }

            _sparkTimer -= dt;
            while (_sparkTimer <= 0f)
            {
                _sparkTimer += Mathf.Lerp(0.09f, 0.025f, k);
                float angle = Random.Range(0f, Mathf.PI * 2f), life = Random.Range(0.25f, 0.4f);
                var from = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * Random.Range(1.0f, 1.8f);
                SpawnPuff(knee + (Vector3)from, -from / life, life, 0.16f, true);
            }
        }

        /// <summary>The rod at <paramref name="length"/> out of the sole: nested sleeves, thinnest at the tip.</summary>
        private void DrawPiston(Vector3 sole, float length, float shudder)
        {
            var dir = new Vector3(_facing, 0f, 0f);
            var origin = sole + new Vector3(0f, shudder, 0f);
            int n = _sleeves.Count;
            float flicker = 0.75f + 0.25f * Random.value;
            for (int i = 0; i < n; i++)
            {
                // Each sleeve covers its share of the stroke, overlapping the next a little so no gap shows.
                float a = length * i / n, b = length * (i + 1) / n + (i < n - 1 ? 0.06f : 0f);
                float w = baseWidth * (1f - 0.22f * i);
                bool on = b - a > 0.01f && length > 0.02f;
                Place(_sleeves[i], origin + dir * ((a + b) * 0.5f), new Vector2(b - a, w), metal, on);
                Place(_cores[i], origin + dir * ((a + b) * 0.5f), new Vector2(b - a, w * 0.28f),
                      new Color(energy.r, energy.g, energy.b, flicker), on);
                Place(_collars[i], origin + dir * a, new Vector2(0.09f, w * 1.25f), metal * 0.7f + Color.black * 0.3f, on);
            }
            // The striking plate on the end, with an energy glow behind it.
            var tip = origin + dir * length;
            Place(_plate, tip, new Vector2(0.14f, baseWidth * 1.9f), Color.Lerp(metal, Color.white, 0.25f), length > 0.02f);
            Place(_plateGlow, tip, Vector2.one * 1.1f, new Color(energy.r, energy.g, energy.b, 0.55f * flicker), length > 0.02f);
        }

        private static void Place(SpriteRenderer sr, Vector3 at, Vector2 size, Color color, bool on)
        {
            sr.enabled = on && sr.sprite != null;
            if (!sr.enabled) return;
            var s = sr.sprite.bounds.size;
            sr.transform.position = at;
            sr.transform.localScale = new Vector3(size.x / Mathf.Max(0.0001f, s.x), size.y / Mathf.Max(0.0001f, s.y), 1f);
            sr.color = color;
        }

        private void ShowFootGlow(Vector3 at, float size, float alpha) =>
            Place(_footGlow, at, Vector2.one * size, new Color(energy.r, energy.g, energy.b, alpha), alpha > 0.01f);

        private void StartRing(Vector3 at, float size)
        {
            if (_ring == null || _ring.sprite == null) return;
            _ring.transform.position = at;
            _ringLife = 0.22f;
            _ringSize = size;
        }

        private float _ringSize;

        private void UpdateRing(float dt)
        {
            if (_ring == null) return;
            _ringLife = Mathf.Max(0f, _ringLife - dt);
            float k = 1f - _ringLife / 0.22f;
            Place(_ring, _ring.transform.position, new Vector2(0.45f, 1f) * Mathf.Lerp(0.3f, _ringSize, 1f - (1f - k) * (1f - k)),
                  new Color(energy.r, energy.g, energy.b, (1f - k) * 0.9f), _ringLife > 0f);
        }

        private void SpawnPuff(Vector3 at, Vector2 velocity, float life, float size, bool spark = false)
        {
            if (glow == null) return;
            Puff puff = null;
            foreach (var p in _puffs)
                if (p.life <= 0f) { puff = p; break; }
            if (puff == null)
            {
                puff = new Puff { sr = MakeRenderer("Steam", glow, sortingOrder) };
                _puffs.Add(puff);
            }
            puff.sr.transform.position = at;
            puff.velocity = velocity;
            puff.spark = spark;
            puff.life = puff.maxLife = spark ? life : life * Random.Range(0.8f, 1.2f);   // a spark lives until it arrives
            puff.size = size * Random.Range(0.8f, 1.2f);
        }

        private void UpdatePuffs(float dt)
        {
            foreach (var p in _puffs)
            {
                if (p.life <= 0f) { p.sr.enabled = false; continue; }
                p.life -= dt;
                if (p.spark)
                {
                    float s = 1f - Mathf.Clamp01(p.life / p.maxLife);
                    p.sr.transform.position += (Vector3)(p.velocity * dt);
                    Place(p.sr, p.sr.transform.position, Vector2.one * p.size * Mathf.Lerp(1.4f, 0.6f, s),
                          new Color(energy.r, energy.g, energy.b, s), true);
                    continue;
                }
                p.velocity *= Mathf.Exp(-3f * dt);
                p.velocity.y += 1.2f * dt;                      // steam rises
                p.sr.transform.position += (Vector3)(p.velocity * dt);
                float k = 1f - Mathf.Clamp01(p.life / p.maxLife);
                Place(p.sr, p.sr.transform.position, Vector2.one * p.size * Mathf.Lerp(0.6f, 1.8f, k),
                      new Color(0.85f, 0.9f, 0.95f, 0.35f * (1f - k)), true);
            }
        }

        private static void Sfx(AudioClip clip, float volume, float pitch)
        {
            if (clip != null) RogueProtocol.Audio.UiAudio.Play(clip, volume, pitch * Random.Range(0.95f, 1.05f));
        }

        private void OnDisable() => Cancel();
    }
}
