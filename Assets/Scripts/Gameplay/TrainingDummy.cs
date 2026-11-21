using UnityEngine;

namespace RogueProtocol.Gameplay
{
    /// <summary>
    /// Holographic sparring partner for the training arena: a translucent neon copy of a fighter.
    /// It takes hits (with damage numbers), and every few seconds, when the player is close, it flashes
    /// red as a warning and throws a jab, so blocking and parrying can be practised.
    /// A parry stuns it; hitting it during the warning interrupts the jab. It resets when knocked out.
    /// </summary>
    public class TrainingDummy : MonoBehaviour, IHittable
    {
        private enum State { Idle, Warning, Attacking, Stunned, Resetting }

        [Header("Frames (facing right; mirrored to face the player)")]
        [SerializeField] private SpriteRenderer body;
        [SerializeField] private Sprite[] idle;
        [SerializeField] private Sprite[] attack;
        [SerializeField] private float idleFps = 12f;
        [SerializeField] private float attackFps = 30f;
        [Tooltip("Frame of the jab where the fist is out.")]
        [SerializeField] private int attackHitFrame = 8;

        [Header("Look")]
        [SerializeField] private Color holoColor = new Color(0.35f, 0.9f, 1f, 0.7f);
        [SerializeField] private Color warningColor = new Color(1f, 0.25f, 0.3f, 0.9f);
        [SerializeField] private Color hitColor = new Color(1f, 1f, 1f, 0.95f);

        [Header("Behaviour")]
        [SerializeField] private TrainingFighter target;
        [SerializeField] private TrainingHud hud;
        [SerializeField] private float maxHealth = 200f;
        [SerializeField] private float attackDamage = 10f;
        [SerializeField] private float attackReach = 2.0f;
        [Tooltip("It only attacks when the player is at least this close.")]
        [SerializeField] private float attackRange = 3.2f;
        [SerializeField] private Vector2 attackInterval = new Vector2(2.2f, 3.4f);
        [Tooltip("How long it glows red before the jab: the time you have to react.")]
        [SerializeField] private float warningSeconds = 0.55f;
        [SerializeField] private float stunSeconds = 1.4f;

        public Vector3 Position => transform.position;
        public float Health01 => _health / maxHealth;

        private State _state = State.Idle;
        private float _health, _timer, _frame, _flash, _shove, _shoveVelocity;
        private bool _facingRight, _hitDone;
        private Vector3 _home, _bodyScale;

        private void Start()
        {
            _home = transform.position;
            _health = maxHealth;
            _timer = Random.Range(attackInterval.x, attackInterval.y);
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

            // Knock-back shove springs back to its spot.
            _shoveVelocity += (-_shove * 120f - _shoveVelocity * 14f) * dt;
            _shove += _shoveVelocity * dt;
            transform.position = _home + Vector3.right * _shove;

            Sprite frame = null;
            switch (_state)
            {
                case State.Idle:
                    _timer -= dt;
                    if (_timer <= 0f)
                    {
                        if (PlayerInRange(attackRange)) { _state = State.Warning; _timer = warningSeconds; }
                        else _timer = 0.4f;
                    }
                    frame = IdleFrame(dt);
                    break;
                case State.Warning:
                    _timer -= dt;
                    if (_timer <= 0f) { _state = State.Attacking; _frame = 0f; _hitDone = false; }
                    frame = IdleFrame(dt);
                    break;
                case State.Attacking:
                    _frame += attackFps * dt;
                    if (!_hitDone && _frame >= attackHitFrame)
                    {
                        _hitDone = true;
                        if (PlayerInRange(attackReach) && target != null)
                        {
                            var result = target.ReceiveHit(attackDamage, _facingRight ? 1f : -1f);
                            if (result == HitResult.Parried) Stun();
                        }
                    }
                    if (attack == null || _frame >= attack.Length) Rest();
                    else frame = attack[(int)_frame];
                    break;
                case State.Stunned:
                    _timer -= dt;
                    if (_timer <= 0f) Rest();
                    frame = IdleFrame(0f);
                    break;
                case State.Resetting:
                    _timer -= dt;
                    if (_timer <= 0f)
                    {
                        _health = maxHealth;
                        if (hud != null) hud.Popup("DUMMY RESET", HeadPosition(), holoColor, 30);
                        Rest();
                    }
                    frame = IdleFrame(0f);
                    break;
            }

            if (body != null)
            {
                if (frame != null) body.sprite = frame;
                body.transform.localScale = new Vector3(_bodyScale.x * (_facingRight ? 1f : -1f), _bodyScale.y, _bodyScale.z);
                body.color = CurrentColor();
            }
            if (hud != null) hud.SetDummy(Health01);
        }

        private Color CurrentColor()
        {
            if (_flash > 0f) return hitColor;
            float t = Time.time;
            var c = holoColor;
            switch (_state)
            {
                case State.Warning:
                    c = Color.Lerp(holoColor, warningColor, 0.5f + 0.5f * Mathf.Sin(t * 40f));
                    break;
                case State.Stunned:
                    c.a *= Mathf.Sin(t * 50f) > 0f ? 1f : 0.35f;          // flickers while stunned
                    break;
                case State.Resetting:
                    c.a *= 0.25f;
                    break;
            }
            // Hologram shimmer.
            c.a *= 0.85f + 0.15f * Mathf.PerlinNoise(t * 6f, 0.3f);
            return c;
        }

        private Sprite IdleFrame(float dt)
        {
            if (idle == null || idle.Length == 0) return null;
            _frame = (_frame + idleFps * dt) % idle.Length;
            return idle[(int)_frame];
        }

        private bool PlayerInRange(float range) =>
            target != null && Mathf.Abs(target.Position.x - transform.position.x) <= range &&
            Mathf.Abs(target.Position.y - transform.position.y) < 1.5f;

        private void Rest()
        {
            _state = State.Idle;
            _frame = 0f;
            _timer = Random.Range(attackInterval.x, attackInterval.y);
        }

        private void Stun()
        {
            _state = State.Stunned;
            _timer = stunSeconds;
            if (hud != null) hud.Popup("STUNNED", HeadPosition() + Vector3.up * 0.5f, new Color(1f, 0.85f, 0.2f), 32);
        }

        public HitResult ReceiveHit(float damage, float direction)
        {
            if (_state == State.Resetting) return HitResult.Ignored;
            _health -= damage;
            _flash = 0.08f;
            _shoveVelocity += direction * 5f;
            if (hud != null) hud.Popup(Mathf.RoundToInt(damage).ToString(), HeadPosition(), Color.white, 36);
            if (_state == State.Warning)
            {
                if (hud != null) hud.Popup("INTERRUPTED", HeadPosition() + Vector3.up * 0.5f, new Color(1f, 0.85f, 0.2f), 28);
                Rest();
            }
            if (_health <= 0f)
            {
                _health = 0f;
                _state = State.Resetting;
                _timer = 1.5f;
                if (hud != null) hud.Popup("K.O.", HeadPosition() + Vector3.up * 0.6f, new Color(1f, 0.3f, 0.8f), 56);
            }
            return HitResult.Hit;
        }

        public Vector3 HeadPosition() => transform.position + Vector3.up * 4.4f;
    }
}
