using UnityEngine;
using UnityEngine.InputSystem;

namespace RogueProtocol.Gameplay
{
    /// <summary>
    /// Keyboard-controlled fighter for the training arena, drawn from pre-rendered side-view frames
    /// (facing right; mirrored to face left).
    ///   A / D (or arrows): run      W / Up / Space: jump (tap for a hop, hold for full height)
    ///   S / Down (hold): crouch
    ///   1 (hold): block. Pressing it just before a hit lands is a parry: no damage, the attacker is
    ///             stunned and your next attack is a counter (double damage).
    ///   2: attack. A fast jab; standing, crouching and jumping each have their own version.
    ///   3: special. SENTRY's dashing jab-cross: slower and stronger, costs energy, has a cooldown.
    /// The sprites' pivot is the ground point between the feet, so this object's position is where
    /// the fighter stands, and squash / stretch keeps the feet planted.
    /// </summary>
    public class TrainingFighter : MonoBehaviour, IHittable
    {
        private enum Action { None, Attack, CrouchAttack, AirAttack, Special }

        [Header("Frames (facing right)")]
        [SerializeField] private SpriteRenderer body;
        [SerializeField] private Sprite[] idle;
        [SerializeField] private Sprite[] run;
        [Tooltip("Standing (first frame) to crouched (last frame).")]
        [SerializeField] private Sprite[] crouch;
        [SerializeField] private Sprite[] attack;
        [SerializeField] private Sprite[] crouchAttack;
        [SerializeField] private Sprite[] airAttack;
        [SerializeField] private Sprite[] special;
        [Tooltip("Idle stance (first frame) to full guard (last frame).")]
        [SerializeField] private Sprite[] block;
        [SerializeField] private float idleFps = 12f;
        [SerializeField] private float runFps = 24f;
        [SerializeField] private float crouchFps = 30f;
        [SerializeField] private float attackFps = 36f;
        [SerializeField] private float specialFps = 30f;
        [SerializeField] private float blockFps = 30f;
        [Tooltip("Run frame shown while rising (knee driven up).")]
        [SerializeField] private int risingRunFrame = 4;
        [Tooltip("Run frame shown while falling (legs reaching for the floor).")]
        [SerializeField] private int fallingRunFrame = 13;
        [Tooltip("Crouch frame he lands in before straightening up.")]
        [SerializeField] private int landingCrouchFrame = 6;
        [SerializeField] private float landingRecoverFps = 45f;

        [Header("Scene references")]
        [Tooltip("Optional: soft shadow that stays on the floor.")]
        [SerializeField] private Transform shadow;
        [Tooltip("Optional: glow shown in front of him while blocking.")]
        [SerializeField] private SpriteRenderer shieldGlow;
        [SerializeField] private TrainingDummy opponent;
        [SerializeField] private TrainingHud hud;

        [Header("Running")]
        [SerializeField] private float moveSpeed = 5.5f;
        [SerializeField] private float groundAcceleration = 50f;
        [SerializeField] private float groundDeceleration = 65f;
        [SerializeField] private float airAcceleration = 32f;
        [Tooltip("Lowest and highest x the fighter can reach.")]
        [SerializeField] private Vector2 arenaBounds = new Vector2(-8f, 8f);
        [Tooltip("Closest he can stand to the opponent.")]
        [SerializeField] private float bodySpacing = 1.0f;

        [Header("Jumping")]
        [SerializeField] private float jumpVelocity = 12.5f;
        [SerializeField] private float riseGravity = 32f;
        [SerializeField] private float fallGravity = 58f;
        [SerializeField] private float apexGravityScale = 0.55f;
        [SerializeField] private float apexSpeed = 2.2f;
        [SerializeField] private float jumpCutMultiplier = 0.45f;
        [SerializeField] private float maxFallSpeed = 22f;
        [SerializeField] private float jumpBufferSeconds = 0.12f;

        [Header("Health")]
        [SerializeField] private float maxHealth = 100f;
        [Tooltip("Fraction of damage that still gets through a block.")]
        [SerializeField] private float blockDamageFactor = 0.2f;
        [Tooltip("Seconds after pressing block in which a hit is parried.")]
        [SerializeField] private float parryWindow = 0.18f;
        [SerializeField] private float hurtSeconds = 0.3f;

        [Header("Attack (2)")]
        [SerializeField] private float attackDamage = 6f;
        [SerializeField] private float crouchAttackDamage = 5f;
        [SerializeField] private float airAttackDamage = 7f;
        [Tooltip("How far in front of him the jab reaches.")]
        [SerializeField] private float attackReach = 1.9f;
        [Tooltip("Frame of the jab where the fist is out.")]
        [SerializeField] private int attackHitFrame = 8;
        [Tooltip("Seconds after a parry in which the next attack is a counter.")]
        [SerializeField] private float counterWindow = 1.5f;
        [SerializeField] private float counterMultiplier = 2f;

        [Header("Special (3)")]
        [SerializeField] private float specialDamage = 14f;
        [SerializeField] private float specialReach = 2.1f;
        [Tooltip("Frames where the jab and the cross land.")]
        [SerializeField] private int[] specialHitFrames = { 8, 16 };
        [Tooltip("He dashes forward between these frames.")]
        [SerializeField] private Vector2Int specialDashFrames = new Vector2Int(2, 16);
        [SerializeField] private float specialDashSpeed = 6f;
        [SerializeField] private float maxEnergy = 100f;
        [SerializeField] private float specialCost = 50f;
        [SerializeField] private float energyRegen = 10f;
        [Tooltip("Energy gained when a normal attack lands.")]
        [SerializeField] private float energyPerHit = 6f;
        [SerializeField] private float specialCooldown = 2.5f;
        [SerializeField] private Color afterimageColor = new Color(1f, 0.25f, 0.75f, 0.45f);

        [Header("Squash and stretch")]
        [SerializeField] private Vector2 takeoffStretch = new Vector2(0.88f, 1.14f);
        [SerializeField] private Vector2 landingSquash = new Vector2(1.14f, 0.86f);
        [SerializeField] private float squashRecovery = 14f;

        public Vector3 Position => transform.position;
        public bool FacingRight => _facingRight;
        public float Health01 => _health / maxHealth;
        public float Energy01 => _energy / maxEnergy;
        public float SpecialCost01 => specialCost / maxEnergy;
        public float SpecialCooldownLeft => _specialCooldown;

        private float _groundY, _vx, _vy, _jumpBuffer;
        private bool _grounded = true, _facingRight = true, _jumpHeld, _jumpCut;
        private float _idleFrame, _runFrame, _crouchFrame, _landingFrame = -1f, _blockFrame;
        private Vector2 _squash = Vector2.one;
        private Vector3 _shadowScale, _bodyScale;

        private Action _action;
        private float _actionFrame;
        private int _hitsDone;
        private bool _blocking;
        private float _blockPressedAt = -10f, _hurt, _counter, _flash, _afterimageTimer;
        private float _health, _energy, _specialCooldown;

        private void Start()
        {
            _groundY = transform.position.y;
            _health = maxHealth;
            _energy = maxEnergy;
            if (shadow != null) _shadowScale = shadow.localScale;
            if (body != null)
            {
                _bodyScale = body.transform.localScale;
                _bodyScale.x = Mathf.Abs(_bodyScale.x);
            }
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            var kb = Keyboard.current;
            float input = 0f;
            bool jumpPressed = false, crouchHeld = false, blockHeld = false, blockPressed = false;
            bool attackPressed = false, specialPressed = false;
            _jumpHeld = false;
            if (kb != null)
            {
                if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) input -= 1f;
                if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) input += 1f;
                jumpPressed = kb.wKey.wasPressedThisFrame || kb.upArrowKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame;
                _jumpHeld = kb.wKey.isPressed || kb.upArrowKey.isPressed || kb.spaceKey.isPressed;
                crouchHeld = kb.sKey.isPressed || kb.downArrowKey.isPressed;
                blockHeld = kb.digit1Key.isPressed || kb.numpad1Key.isPressed;
                blockPressed = kb.digit1Key.wasPressedThisFrame || kb.numpad1Key.wasPressedThisFrame;
                attackPressed = kb.digit2Key.wasPressedThisFrame || kb.numpad2Key.wasPressedThisFrame;
                specialPressed = kb.digit3Key.wasPressedThisFrame || kb.numpad3Key.wasPressedThisFrame;
            }

            _hurt = Mathf.Max(0f, _hurt - dt);
            _counter = Mathf.Max(0f, _counter - dt);
            _specialCooldown = Mathf.Max(0f, _specialCooldown - dt);
            _energy = Mathf.Min(maxEnergy, _energy + energyRegen * dt);
            bool canAct = _hurt <= 0f;

            // --- block (ground only, not mid-attack) ---
            _blocking = blockHeld && _grounded && canAct && _action == Action.None;
            if (blockPressed && _blocking) _blockPressedAt = Time.time;
            int lastBlock = Mathf.Max(0, (block?.Length ?? 1) - 1);
            _blockFrame = Mathf.MoveTowards(_blockFrame, _blocking ? lastBlock : 0f, blockFps * dt);

            // --- start attacks ---
            if (canAct && _action == Action.None && !_blocking)
            {
                if (specialPressed && _grounded)
                {
                    if (_specialCooldown <= 0f && _energy >= specialCost)
                    {
                        _energy -= specialCost;
                        _specialCooldown = specialCooldown;
                        StartAction(Action.Special);
                    }
                    else if (hud != null)
                    {
                        hud.Popup(_specialCooldown > 0f ? "COOLDOWN" : "LOW ENERGY", HeadPosition(), new Color(0.7f, 0.75f, 0.85f), 30);
                    }
                }
                else if (attackPressed)
                {
                    StartAction(!_grounded ? Action.AirAttack : (crouchHeld ? Action.CrouchAttack : Action.Attack));
                }
            }
            bool groundAction = _action != Action.None && _action != Action.AirAttack;

            // --- crouch: only on the ground; eases down while held, back up on release ---
            bool crouching = crouchHeld && _grounded && !_blocking && canAct &&
                             (_action == Action.None || _action == Action.CrouchAttack);
            int lastCrouch = Mathf.Max(0, (crouch?.Length ?? 1) - 1);
            _crouchFrame = Mathf.MoveTowards(_crouchFrame, crouching ? lastCrouch : 0f, crouchFps * dt);
            bool inCrouch = _crouchFrame > 0.01f;

            if (input != 0f && canAct && _action == Action.None) _facingRight = input > 0f;

            // --- horizontal ---
            float facing = _facingRight ? 1f : -1f;
            bool rooted = _grounded && (inCrouch || _blocking || groundAction || !canAct);
            float target = rooted ? 0f : input * moveSpeed;
            float rate = !_grounded ? airAcceleration : (input != 0f && !rooted ? groundAcceleration : groundDeceleration);
            if (_grounded && input != 0f && Mathf.Sign(input) != Mathf.Sign(_vx)) rate = groundDeceleration;
            if (_hurt <= 0f || !_grounded) _vx = Mathf.MoveTowards(_vx, target, rate * dt);
            else _vx = Mathf.MoveTowards(_vx, 0f, groundDeceleration * 0.5f * dt);   // knocked back: slide to a stop
            if (_action == Action.Special && _actionFrame >= specialDashFrames.x && _actionFrame < specialDashFrames.y)
                _vx = facing * specialDashSpeed;

            // --- jump ---
            _jumpBuffer = jumpPressed ? jumpBufferSeconds : Mathf.Max(0f, _jumpBuffer - dt);
            if (_jumpBuffer > 0f && _grounded && !crouchHeld && !_blocking && _action == Action.None && canAct)
            {
                _vy = jumpVelocity;
                _grounded = false;
                _jumpBuffer = 0f;
                _jumpCut = false;
                _landingFrame = -1f;
                _crouchFrame = 0f;
                _squash = takeoffStretch;
            }

            var pos = transform.position;
            pos.x = Mathf.Clamp(pos.x + _vx * dt, arenaBounds.x, arenaBounds.y);
            if (pos.x <= arenaBounds.x || pos.x >= arenaBounds.y) _vx = 0f;
            pos.x = KeepSpacing(pos.x, pos.y);
            if (!_grounded)
            {
                if (_vy > 0f && !_jumpHeld && !_jumpCut)
                {
                    _vy *= jumpCutMultiplier;
                    _jumpCut = true;
                }
                float g = _vy > 0f ? riseGravity : fallGravity;
                if (Mathf.Abs(_vy) < apexSpeed) g *= apexGravityScale;
                _vy = Mathf.Max(_vy - g * dt, -maxFallSpeed);
                pos.y += _vy * dt;
                if (pos.y <= _groundY)
                {
                    float impact = Mathf.Clamp01(-_vy / jumpVelocity);
                    pos.y = _groundY;
                    _vy = 0f;
                    _grounded = true;
                    _squash = Vector2.Lerp(Vector2.one, landingSquash, 0.4f + 0.6f * impact);
                    if (_action == Action.AirAttack) _action = Action.None;
                    if (input == 0f && Has(crouch)) _landingFrame = Mathf.Min(landingCrouchFrame, lastCrouch) * impact;
                }
            }
            transform.position = pos;

            // --- attacks play out and land their hits ---
            if (_action != Action.None) UpdateAction(dt);

            // --- frame ---
            Sprite frame;
            if (_action != Action.None && Has(ActionFrames(_action)))
            {
                var frames = ActionFrames(_action);
                frame = frames[Mathf.Clamp((int)_actionFrame, 0, frames.Length - 1)];
                _landingFrame = -1f;
            }
            else if (!_grounded && Has(run))
            {
                frame = run[Mathf.Clamp(_vy > 0f ? risingRunFrame : fallingRunFrame, 0, run.Length - 1)];
            }
            else if (_blockFrame > 0.01f && Has(block))
            {
                frame = block[Mathf.Clamp(Mathf.RoundToInt(_blockFrame), 0, lastBlock)];
                _landingFrame = -1f;
            }
            else if (inCrouch && Has(crouch))
            {
                _landingFrame = -1f;
                frame = crouch[Mathf.Clamp(Mathf.RoundToInt(_crouchFrame), 0, lastCrouch)];
            }
            else if (_landingFrame > 0f && input == 0f && Has(crouch))
            {
                _landingFrame = Mathf.MoveTowards(_landingFrame, 0f, landingRecoverFps * dt);
                frame = crouch[Mathf.Clamp(Mathf.RoundToInt(_landingFrame), 0, lastCrouch)];
            }
            else if (Mathf.Abs(_vx) > 0.3f && Has(run) && _hurt <= 0f)
            {
                _landingFrame = -1f;
                _runFrame = (_runFrame + runFps * dt * Mathf.Clamp(Mathf.Abs(_vx) / moveSpeed, 0.5f, 1f)) % run.Length;
                frame = run[(int)_runFrame];
            }
            else
            {
                _landingFrame = -1f;
                _runFrame = 0f;
                _idleFrame = Has(idle) ? (_idleFrame + idleFps * dt) % idle.Length : 0f;
                frame = Has(idle) ? idle[(int)_idleFrame] : null;
            }

            // --- squash / stretch, hit flash, facing (mirrored around the feet) ---
            _squash = Vector2.Lerp(_squash, Vector2.one, 1f - Mathf.Exp(-squashRecovery * dt));
            _flash = Mathf.Max(0f, _flash - dt);
            if (body != null)
            {
                if (frame != null) body.sprite = frame;
                body.transform.localScale = new Vector3(_bodyScale.x * _squash.x * facing, _bodyScale.y * _squash.y, _bodyScale.z);
                body.color = _flash > 0f ? new Color(1f, 0.45f, 0.45f) : Color.white;
            }

            // --- special: neon afterimages while dashing ---
            if (_action == Action.Special && Mathf.Abs(_vx) > 0.1f && body != null)
            {
                _afterimageTimer -= dt;
                if (_afterimageTimer <= 0f)
                {
                    _afterimageTimer = 0.04f;
                    Afterimage.Spawn(body, afterimageColor, 0.28f);
                }
            }

            // --- block shield ---
            if (shieldGlow != null)
            {
                float k = Has(block) ? _blockFrame / Mathf.Max(1, lastBlock) : (_blocking ? 1f : 0f);
                bool parryReady = _blocking && Time.time - _blockPressedAt <= parryWindow;
                var c = parryReady ? new Color(1f, 1f, 1f, 0.95f) : new Color(0.2f, 0.9f, 1f, 0.75f);
                c.a *= k * (0.85f + 0.15f * Mathf.Sin(Time.time * 30f));
                shieldGlow.color = c;
                var sp = shieldGlow.transform.localPosition;
                sp.x = Mathf.Abs(sp.x) * facing;
                shieldGlow.transform.localPosition = sp;
            }

            // --- ground shadow stays on the floor and shrinks as he rises ---
            if (shadow != null)
            {
                float height = pos.y - _groundY;
                shadow.position = new Vector3(pos.x, _groundY, shadow.position.z);
                shadow.localScale = _shadowScale * Mathf.Lerp(0.5f, 1f, Mathf.Clamp01(1f - height / 4f));
            }

            if (hud != null) hud.SetPlayer(Health01, Energy01, SpecialCost01, _specialCooldown, _counter > 0f);
        }

        // ---------- attacks ----------

        private void StartAction(Action action)
        {
            _action = action;
            _actionFrame = 0f;
            _hitsDone = 0;
            _landingFrame = -1f;
        }

        private Sprite[] ActionFrames(Action action)
        {
            switch (action)
            {
                case Action.Attack: return attack;
                case Action.CrouchAttack: return crouchAttack;
                case Action.AirAttack: return airAttack;
                case Action.Special: return special;
                default: return null;
            }
        }

        private void UpdateAction(float dt)
        {
            var frames = ActionFrames(_action);
            float fps = _action == Action.Special ? specialFps : attackFps;
            _actionFrame += fps * dt;

            if (_action == Action.Special)
            {
                if (_hitsDone < specialHitFrames.Length && _actionFrame >= specialHitFrames[_hitsDone])
                {
                    _hitsDone++;
                    TryHit(specialDamage, specialReach, true);
                }
            }
            else if (_hitsDone == 0 && _actionFrame >= attackHitFrame)
            {
                _hitsDone = 1;
                float dmg = _action == Action.CrouchAttack ? crouchAttackDamage
                          : _action == Action.AirAttack ? airAttackDamage : attackDamage;
                TryHit(dmg, attackReach, false);
            }

            if (!Has(frames) || _actionFrame >= frames.Length)
                _action = Action.None;
        }

        private void TryHit(float damage, float reach, bool isSpecial)
        {
            if (opponent == null) return;
            float facing = _facingRight ? 1f : -1f;
            var me = transform.position;
            var them = opponent.Position;
            float ahead = (them.x - me.x) * facing;
            bool inReach = ahead > -0.2f && ahead < reach && Mathf.Abs(me.y - them.y) < 2.6f;
            if (!inReach) return;

            bool counter = _counter > 0f;
            if (counter)
            {
                damage *= counterMultiplier;
                _counter = 0f;
            }
            var result = opponent.ReceiveHit(damage, facing);
            if (result == HitResult.Ignored) return;
            if (!isSpecial) _energy = Mathf.Min(maxEnergy, _energy + energyPerHit);
            if (hud != null)
            {
                if (counter) hud.Popup("COUNTER!", opponent.HeadPosition(), new Color(1f, 0.85f, 0.2f), 44);
                else if (isSpecial && _hitsDone == specialHitFrames.Length)
                    hud.Popup("OVERDRIVE!", opponent.HeadPosition(), new Color(1f, 0.3f, 0.8f), 40);
            }
        }

        private float KeepSpacing(float x, float y)
        {
            if (opponent == null || y - _groundY > 1.2f) return x;      // can jump over
            float ox = opponent.Position.x;
            if (Mathf.Abs(x - ox) < bodySpacing)
            {
                float side = transform.position.x <= ox ? -1f : 1f;
                x = ox + side * bodySpacing;
                if (_vx * side < 0f) _vx = 0f;
            }
            return Mathf.Clamp(x, arenaBounds.x, arenaBounds.y);
        }

        // ---------- getting hit ----------

        public HitResult ReceiveHit(float damage, float direction)
        {
            var head = HeadPosition();
            // Blocking only works facing the hit.
            bool facingHit = (_facingRight ? 1f : -1f) == -Mathf.Sign(direction);
            if (_blocking && facingHit)
            {
                if (Time.time - _blockPressedAt <= parryWindow)
                {
                    _counter = counterWindow;
                    _energy = Mathf.Min(maxEnergy, _energy + 20f);
                    if (hud != null) hud.Popup("PARRY!", head, new Color(0.3f, 1f, 1f), 48);
                    return HitResult.Parried;
                }
                Damage(damage * blockDamageFactor);
                _vx = direction * 2.5f;
                if (hud != null) hud.Popup("BLOCKED", head, new Color(0.5f, 0.8f, 1f), 32);
                return HitResult.Blocked;
            }

            Damage(damage);
            _action = Action.None;             // a hit interrupts attacks
            _hurt = hurtSeconds;
            _flash = 0.15f;
            _vx = direction * 6f;
            _squash = new Vector2(0.92f, 1.06f);
            if (hud != null) hud.Popup(Mathf.RoundToInt(damage).ToString(), head, new Color(1f, 0.35f, 0.35f), 36);
            return HitResult.Hit;
        }

        private void Damage(float amount)
        {
            _health -= amount;
            if (_health <= 0f)
            {
                _health = maxHealth;            // training: no knockouts, just a refill
                if (hud != null) hud.Popup("KO - HEALTH RESET", HeadPosition() + Vector3.up * 0.6f, Color.white, 34);
            }
        }

        public Vector3 HeadPosition() => transform.position + Vector3.up * 4.4f;

        private static bool Has(Sprite[] frames) => frames != null && frames.Length > 0;
    }
}
