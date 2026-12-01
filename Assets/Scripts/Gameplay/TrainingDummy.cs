using UnityEngine;

namespace RogueProtocol.Gameplay
{
    /// <summary>
    /// Holographic sparring partner for the training arena: a translucent neon copy of a fighter that faces the
    /// player and takes hits (with damage numbers, a white flash, a shove or lift, a flinch and a glitch). When
    /// knocked out it dims, then resets to full health.
    /// </summary>
    public class TrainingDummy : MonoBehaviour, IHittable
    {
        private enum State { Idle, Resetting }

        [Header("Frames (facing right; mirrored to face the player)")]
        [SerializeField] private SpriteRenderer body;
        [SerializeField] private Sprite[] idle;
        [SerializeField] private float idleFps = 12f;

        [Header("Look")]
        [SerializeField] private Color holoColor = new Color(0.35f, 0.9f, 1f, 0.7f);
        [SerializeField] private Color hitColor = new Color(1f, 1f, 1f, 0.95f);

        [Header("Behaviour")]
        [Tooltip("The player: the dummy turns to face them.")]
        [SerializeField] private TrainingFighter target;
        [SerializeField] private TrainingHud hud;
        [SerializeField] private float maxHealth = 100f;

        [Header("Sounds")]
        [SerializeField] private AudioClip koSound;
        [SerializeField] private AudioClip resetSound;

        public Vector3 Position => transform.position;

        /// <summary>Connects the arena's HUD (the kit is its own scene, loaded next to the arena).</summary>
        public void SetHud(TrainingHud arenaHud) => hud = arenaHud;

        private float _materialized = 1f;

        /// <summary>0 = not there yet, 1 = fully built: it builds up from its pad, flickering (arena intro).</summary>
        public void SetMaterialized(float amount) => _materialized = Mathf.Clamp01(amount);
        public float Health01 => _health / maxHealth;

        private State _state = State.Idle;
        private float _health, _timer, _frame, _flash, _shove, _shoveVelocity;
        private float _lift, _liftVelocity, _tilt, _tiltVelocity, _glitch;
        private bool _facingRight;
        private Vector3 _home, _bodyScale;

        private void Start()
        {
            _home = transform.position;
            _health = maxHealth;
            if (body != null)
            {
                _bodyScale = body.transform.localScale;
                _bodyScale.x = Mathf.Abs(_bodyScale.x);
            }
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            _flash = Mathf.Max(0f, _flash - dt);
            if (target != null) _facingRight = target.Position.x > transform.position.x;

            // Knock-back shove springs back to its spot; a lift (uppercut) falls back to the floor.
            _shoveVelocity += (-_shove * 60f - _shoveVelocity * 9f) * dt;
            _shove += _shoveVelocity * dt;
            if (_lift > 0f || _liftVelocity > 0f)
            {
                _liftVelocity -= 32f * dt;
                _lift += _liftVelocity * dt;
                if (_lift <= 0f) { _lift = 0f; _liftVelocity = 0f; }
            }
            transform.position = _home + Vector3.right * _shove + Vector3.up * _lift;
            // Flinch: leans back on its feet and springs upright.
            _tiltVelocity += (-_tilt * 160f - _tiltVelocity * 12f) * dt;
            _tilt += _tiltVelocity * dt;
            _glitch = Mathf.Max(0f, _glitch - dt);

            Sprite frame;
            if (_state == State.Resetting)
            {
                _timer -= dt;
                if (_timer <= 0f)
                {
                    _health = maxHealth;
                    _state = State.Idle;
                    _frame = 0f;
                    if (resetSound != null) RogueProtocol.Audio.UiAudio.Play(resetSound, 0.5f);
                    if (hud != null) hud.Popup("DUMMY RESET", HeadPosition(), holoColor, 30);
                }
                frame = IdleFrame(0f);
            }
            else frame = IdleFrame(dt);

            if (body != null)
            {
                if (frame != null) body.sprite = frame;
                float build = _materialized * _materialized * (3f - 2f * _materialized);
                body.transform.localScale = new Vector3(_bodyScale.x * (_facingRight ? 1f : -1f),
                                                        _bodyScale.y * Mathf.Lerp(0.02f, 1f, build), _bodyScale.z);
                body.transform.localRotation = Quaternion.Euler(0f, 0f, _tilt);
                // Hologram glitch after a hit: it jitters sideways and flickers.
                body.transform.localPosition = new Vector3(_glitch > 0f ? Random.Range(-0.09f, 0.09f) : 0f, 0f, 0f);
                var c = CurrentColor();
                if (_materialized < 1f) c.a *= _materialized * (Random.value < 0.3f ? 0.35f : 1f);
                if (_glitch > 0f && Random.value < 0.35f) c.a *= 0.4f;
                body.color = c;
            }
            if (hud != null) hud.SetDummy(Health01);
        }

        private Color CurrentColor()
        {
            if (_flash > 0f) return hitColor;
            var c = holoColor;
            if (_state == State.Resetting) c.a *= 0.25f;
            // Hologram shimmer.
            c.a *= 0.85f + 0.15f * Mathf.PerlinNoise(Time.time * 6f, 0.3f);
            return c;
        }

        private Sprite IdleFrame(float dt)
        {
            if (idle == null || idle.Length == 0) return null;
            _frame = (_frame + idleFps * dt) % idle.Length;
            return idle[(int)_frame];
        }

        /// <summary>
        /// The reaction to a landed hit: <paramref name="impulse"/>.x shoves it (signed, world units per second),
        /// .y lifts it off the floor; it flinches away from the hit and glitches.
        /// </summary>
        public void Knock(Vector2 impulse)
        {
            if (_state == State.Resetting) return;
            _shoveVelocity += impulse.x;
            if (impulse.y > 0f) _liftVelocity = Mathf.Max(_liftVelocity, impulse.y);
            // Lean away from the hit: the top of the body goes the way it's pushed.
            _tiltVelocity += -Mathf.Sign(impulse.x) * Mathf.Lerp(120f, 320f, Mathf.Clamp01(Mathf.Abs(impulse.x) / 12f));
            _glitch = 0.25f;
        }

        public HitResult ReceiveHit(float damage, float direction)
        {
            if (_state == State.Resetting) return HitResult.Ignored;
            _health -= damage;
            _flash = 0.08f;
            if (hud != null) hud.Popup(Mathf.RoundToInt(damage).ToString(), HeadPosition(), Color.white, 36);
            if (_health <= 0f)
            {
                _health = 0f;
                _state = State.Resetting;
                _timer = 1.5f;
                if (hud != null) hud.Popup("K.O.", HeadPosition() + Vector3.up * 0.6f, new Color(1f, 0.3f, 0.8f), 56);
                if (koSound != null) RogueProtocol.Audio.UiAudio.Play(koSound, 0.8f);
            }
            return HitResult.Hit;
        }

        public Vector3 HeadPosition() => transform.position + Vector3.up * 4.4f;
    }
}
