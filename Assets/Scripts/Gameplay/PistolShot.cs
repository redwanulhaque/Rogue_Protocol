using UnityEngine;

namespace RogueProtocol.Gameplay
{
    /// <summary>
    /// AQUASTAR's special (key L): Pistol Shot. She raises the pistol (a short windup with a charging glow at the
    /// muzzle), fires, and a bullet streaks along the floor-parallel line to the target. It stops where it meets the
    /// target's body and lands the hit there (so a target that has moved away in the meantime is missed), or flies to
    /// its maximum range and vanishes. Runs on scaled time, so it freezes with hit-stop.
    /// Modelled on PistonStrike: TrainingFighter calls <see cref="Fire"/>, waits while <see cref="Busy"/>, and
    /// <see cref="Cancel"/>s it when the fighter is hit. The fighter's own pose comes from her frames; this only draws
    /// the bullet and its effects.
    /// </summary>
    public class PistolShot : MonoBehaviour
    {
        [Header("Art")]
        [Tooltip("Plain white square, stretched into the bullet and its trail.")]
        [SerializeField] private Sprite square;
        [SerializeField] private Sprite glow;
        [SerializeField] private Sprite ring;
        [SerializeField] private Material material;
        [SerializeField] private int sortingOrder = 11;

        [Header("Placement")]
        [Tooltip("Muzzle of the pistol (units from the fighter's feet, facing right). Move it to match her hand.")]
        [SerializeField] private Vector2 muzzleOffset = new Vector2(1.6f, 3f);

        [Header("Shot")]
        [Tooltip("Raise the pistol: from pressing L until the bullet leaves. Match it to her shooting pose.")]
        [SerializeField] private float windupSeconds = 0.25f;
        [Tooltip("How far past the muzzle the bullet flies if nothing is in the way.")]
        [SerializeField] private float range = 14f;
        [SerializeField] private float bulletSpeed = 48f;
        [SerializeField] private float bulletLength = 1.1f;
        [SerializeField] private float bulletWidth = 0.09f;
        [SerializeField] private float trailLength = 3.5f;
        [SerializeField] private float fadeSeconds = 0.14f;

        [Header("Look")]
        [SerializeField] private Color core = new Color(1f, 0.97f, 0.85f);
        [SerializeField] private Color energy = new Color(0.1f, 0.9f, 0.85f);

        [Header("Sound")]
        [SerializeField] private AudioClip fireSound;
        [SerializeField] private AudioClip impactSound;

        private enum Phase { Idle, Windup, Flight, Fade }

        public bool Busy => _phase != Phase.Idle;
        /// <summary>Furthest the bullet reaches in front of the fighter's feet.</summary>
        public float Reach => muzzleOffset.x + range;

        private Phase _phase;
        private float _t;
        private float _facing = 1f;
        private float _dist;                 // how far the bullet's head is from the muzzle
        private float _stopAt;               // where it ends: the target's body, or the end of its range
        private bool _willHit;
        private bool _connected;
        private System.Func<bool> _onImpact;
        private System.Func<Vector3, float, float> _room;

        private SpriteRenderer _trail, _bullet, _bulletGlow, _head, _muzzleGlow, _ring;
        private float _flashLife, _ringLife, _ringSize;

        private const float FlashSeconds = 0.07f;
        private const float RingSeconds = 0.2f;

        private void Awake()
        {
            _trail = MakeRenderer("Trail", square, sortingOrder);
            _bulletGlow = MakeRenderer("BulletGlow", square, sortingOrder + 1);
            _bullet = MakeRenderer("Bullet", square, sortingOrder + 2);
            _head = MakeRenderer("Head", glow, sortingOrder + 3);
            _muzzleGlow = MakeRenderer("MuzzleGlow", glow, sortingOrder + 3);
            _ring = MakeRenderer("Impact", ring, sortingOrder + 3);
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
            foreach (var sr in new[] { _trail, _bullet, _bulletGlow, _head, _muzzleGlow })
                if (sr != null) sr.enabled = false;
        }

        /// <param name="facingRight">The fighter's facing.</param>
        /// <param name="onImpact">Called once when the bullet reaches the target's body; returns true if it connected.</param>
        /// <param name="room">Given the muzzle's position and the facing (+1 / -1), how far out the target's body is
        /// (the bullet stops there), or infinity if nothing is in the way.</param>
        public void Fire(bool facingRight, System.Func<bool> onImpact, System.Func<Vector3, float, float> room = null)
        {
            _facing = facingRight ? 1f : -1f;
            _onImpact = onImpact;
            _room = room;
            _connected = false;
            _phase = Phase.Windup;
            _t = 0f;
        }

        /// <summary>Interrupted (the fighter was hit): drop the shot.</summary>
        public void Cancel()
        {
            _phase = Phase.Idle;
            HideAll();
        }

        private Vector3 Muzzle() => transform.position + new Vector3(muzzleOffset.x * _facing, muzzleOffset.y, 0f);

        private void Update()
        {
            float dt = Time.deltaTime;
            UpdateRing(dt);
            UpdateFlash(dt);
            if (_phase == Phase.Idle) return;
            _t += dt;
            var muzzle = Muzzle();

            switch (_phase)
            {
                case Phase.Windup:
                {
                    // The glow at the muzzle swells and brightens as she takes aim.
                    float k = Mathf.Clamp01(_t / Mathf.Max(0.01f, windupSeconds));
                    Place(_muzzleGlow, muzzle, Vector2.one * Mathf.Lerp(0.2f, 0.7f, k),
                          new Color(energy.r, energy.g, energy.b, Mathf.Lerp(0.2f, 0.8f, k)), true);
                    if (_t >= windupSeconds)
                    {
                        float room = _room != null ? _room(muzzle, _facing) : float.PositiveInfinity;
                        _willHit = room <= range;
                        _stopAt = Mathf.Clamp(room, 0f, range);
                        _dist = 0f;
                        _phase = Phase.Flight;
                        _t = 0f;
                        _flashLife = FlashSeconds;
                        Sfx(fireSound, 0.7f, 1.35f);
                    }
                    break;
                }
                case Phase.Flight:
                {
                    _dist += bulletSpeed * dt;
                    if (_dist >= _stopAt)
                    {
                        _dist = _stopAt;
                        if (_willHit)
                        {
                            _connected = _onImpact != null && _onImpact();
                            StartRing(muzzle + new Vector3(_facing * _dist, 0f, 0f), _connected ? 2.2f : 1.2f);
                            Sfx(impactSound, 0.6f, 1.1f);
                        }
                        _phase = Phase.Fade;
                        _t = 0f;
                    }
                    Draw(muzzle, _dist, 1f);
                    break;
                }
                case Phase.Fade:
                {
                    float k = Mathf.Clamp01(_t / Mathf.Max(0.01f, fadeSeconds));
                    Draw(muzzle, _dist, 1f - k);
                    if (k >= 1f)
                    {
                        _phase = Phase.Idle;
                        HideAll();
                    }
                    break;
                }
            }
        }

        /// <summary>The bullet with its head <paramref name="headDist"/> out from the muzzle, and a fading trail behind it.</summary>
        private void Draw(Vector3 muzzle, float headDist, float alpha)
        {
            var dir = new Vector3(_facing, 0f, 0f);
            float tail = Mathf.Max(0f, headDist - bulletLength);
            float trailStart = Mathf.Max(0f, headDist - trailLength);
            bool moving = headDist > 0.02f;
            // Trail: thin and faint, behind the bullet.
            Place(_trail, muzzle + dir * ((trailStart + tail) * 0.5f), new Vector2(Mathf.Max(0f, tail - trailStart), bulletWidth * 0.6f),
                  new Color(energy.r, energy.g, energy.b, 0.35f * alpha), moving && tail - trailStart > 0.02f);
            // Bullet: bright core inside a wider coloured sleeve.
            Place(_bulletGlow, muzzle + dir * ((tail + headDist) * 0.5f), new Vector2(headDist - tail, bulletWidth * 2.6f),
                  new Color(energy.r, energy.g, energy.b, 0.5f * alpha), moving);
            Place(_bullet, muzzle + dir * ((tail + headDist) * 0.5f), new Vector2(headDist - tail, bulletWidth),
                  new Color(core.r, core.g, core.b, alpha), moving);
            Place(_head, muzzle + dir * headDist, Vector2.one * 0.55f,
                  new Color(energy.r, energy.g, energy.b, 0.7f * alpha), moving);
        }

        private void UpdateFlash(float dt)
        {
            // A bright pop at the muzzle for a moment when she fires (the windup glow is replaced by it).
            if (_muzzleGlow == null || _phase == Phase.Windup) return;
            _flashLife = Mathf.Max(0f, _flashLife - dt);
            float k = _flashLife / FlashSeconds;
            Place(_muzzleGlow, Muzzle(), Vector2.one * Mathf.Lerp(0.7f, 1.5f, 1f - k),
                  new Color(core.r, core.g, core.b, k), _flashLife > 0f);
        }

        private void StartRing(Vector3 at, float size)
        {
            if (_ring == null || _ring.sprite == null) return;
            _ring.transform.position = at;
            _ringLife = RingSeconds;
            _ringSize = size;
        }

        private void UpdateRing(float dt)
        {
            if (_ring == null) return;
            _ringLife = Mathf.Max(0f, _ringLife - dt);
            float k = 1f - _ringLife / RingSeconds;
            Place(_ring, _ring.transform.position, new Vector2(0.45f, 1f) * Mathf.Lerp(0.3f, _ringSize, 1f - (1f - k) * (1f - k)),
                  new Color(energy.r, energy.g, energy.b, (1f - k) * 0.9f), _ringLife > 0f);
        }

        private static void Place(SpriteRenderer sr, Vector3 at, Vector2 size, Color color, bool on)
        {
            if (sr == null) return;
            sr.enabled = on && sr.sprite != null;
            if (!sr.enabled) return;
            var s = sr.sprite.bounds.size;
            sr.transform.position = at;
            sr.transform.localScale = new Vector3(size.x / Mathf.Max(0.0001f, s.x), size.y / Mathf.Max(0.0001f, s.y), 1f);
            sr.color = color;
        }

        private static void Sfx(AudioClip clip, float volume, float pitch)
        {
            if (clip != null) RogueProtocol.Audio.UiAudio.Play(clip, volume, pitch * Random.Range(0.95f, 1.05f));
        }

        private void OnDisable() => Cancel();
    }
}
