using RogueProtocol.Core;
using UnityEngine;
using UnityEngine.InputSystem;

namespace RogueProtocol.Gameplay
{
    /// <summary>
    /// Keyboard-controlled fighter for the training arena, drawn from pre-rendered side-view frames
    /// (facing right; mirrored to face left).
    ///   A / D (or arrows): run      W / Up / Space: jump (tap for a hop, hold for full height)
    ///   S / Down (hold): crouch; with A / D: crouch-walk
    ///   J (hold): block. Pressing it just before a hit lands is a parry: no damage, the attacker is
    ///             stunned and your next attack is a counter (double damage).
    ///   K: punch.   W + K: uppercut.   A / D + K: MMA kick.   S + K: backflip (a dodge backward; can't be hit mid-flip).
    ///   L: special. SENTRY's eye laser (see EyeLaser): he holds his stance and fires a blue beam from his eye;
    ///      costs energy, has a cooldown.
    ///   (K / L only work when the attack frames exist. J always blocks: he raises his forearms to cover up.)
    /// Other fighters fill the optional slots instead: LANKYLEGS' K chain is kick 1, kick 2, kick 3 (attack, chain2,
    /// chain3), W + K an up kick, A / D + K a forward kick, S + K a leg sweep (no backflip), and L the Piston Strike.
    /// The sprites' pivot is the ground point between the feet, so this object's position is where
    /// the fighter stands, and squash / stretch keeps the feet planted.
    /// </summary>
    public class TrainingFighter : MonoBehaviour, IHittable
    {
        private enum Action { None, Attack, Uppercut, Kick, Backflip, Sweep, Special }

        [Header("Frames (facing right)")]
        [SerializeField] private SpriteRenderer body;
        [SerializeField] private Sprite[] idle;
        [SerializeField] private Sprite[] run;
        [Tooltip("Airborne frames: take-off (first) to touching down (last), picked by vertical speed.")]
        [SerializeField] private Sprite[] jump;
        [Tooltip("Standing (first frame) to crouched (last frame).")]
        [SerializeField] private Sprite[] crouch;
        [Tooltip("Crouched walking cycle. Optional; without it he can't move while crouched.")]
        [SerializeField] private Sprite[] crouchWalk;
        [Tooltip("Punch (K).")]
        [SerializeField] private Sprite[] attack;
        [Tooltip("Uppercut (W + K).")]
        [SerializeField] private Sprite[] uppercut;
        [Tooltip("MMA kick (A / D + K).")]
        [SerializeField] private Sprite[] kick;
        [Tooltip("Backflip (S + K).")]
        [SerializeField] private Sprite[] backflip;
        [Tooltip("Optional second and third hits of the K chain (e.g. LANKYLEGS' kick 2 and kick 3). " +
                 "Empty: the chain is attack, attack, then the A / D + K kick as the finisher.")]
        [SerializeField] private Sprite[] chain2;
        [SerializeField] private Sprite[] chain3;
        [Tooltip("Optional leg sweep (S + K) for fighters without a backflip.")]
        [SerializeField] private Sprite[] sweep;
        [Tooltip("Optional pose played while the special runs (e.g. the Piston Strike leg lock-out).")]
        [SerializeField] private Sprite[] special;
        [SerializeField] private float sweepFps = 48f;
        [SerializeField] private float specialFps = 48f;
        [Tooltip("Idle stance (first frame) to full guard (last frame).")]
        [SerializeField] private Sprite[] block;
        [Tooltip("From the full guard, rocked back by a blocked hit and back. Optional.")]
        [SerializeField] private Sprite[] blockHit;
        [Tooltip("Campaign knockout: falling over backward, the last frame lying still (held). Optional.")]
        [SerializeField] private Sprite[] death;
        [SerializeField] private float deathFps = 30f;
        [SerializeField] private float idleFps = 12f;
        [SerializeField] private float runFps = 24f;
        [SerializeField] private float crouchFps = 30f;
        [SerializeField] private float crouchWalkFps = 24f;
        [Tooltip("Crouch frame as low as the crouch-walk: he rises to it before crouch-walking and eases down from it when he stops.")]
        [SerializeField] private int crouchWalkMatch = 6;
        [SerializeField] private float attackFps = 36f;
        [SerializeField] private float uppercutFps = 60f;
        [SerializeField] private float kickFps = 60f;
        [SerializeField] private float backflipFps = 48f;
        [SerializeField] private float blockFps = 30f;
        [Tooltip("Crouch frame he lands in before straightening up.")]
        [SerializeField] private int landingCrouchFrame = 6;
        [SerializeField] private float landingRecoverFps = 45f;

        [Header("Scene references")]
        [Tooltip("Optional: soft shadow that stays on the floor.")]
        [SerializeField] private Transform shadow;
        [SerializeField] private TrainingDummy opponent;
        [SerializeField] private TrainingHud hud;
        [Tooltip("The fighter's special (key L), if it is SENTRY's eye laser. Without a special, L does nothing.")]
        [SerializeField] private EyeLaser eyeLaser;
        [Tooltip("The fighter's special (key L), if it is LANKYLEGS' Piston Strike.")]
        [SerializeField] private PistonStrike pistonStrike;
        [Tooltip("The fighter's special (key L), if it is AQUASTAR's Pistol Shot (a bullet).")]
        [SerializeField] private PistolShot pistolShot;
        [Tooltip("The fighter's special (key L), if it is SOUL's Soul Rush (a dash through the target).")]
        [SerializeField] private SoulRush soulRush;

        [Header("Running")]
        [Tooltip("Running speed. Matches the run frames' stride.")]
        [SerializeField] private float moveSpeed = 5.5f;
        [Tooltip("Crouch-walking speed. Matches the crouch-walk frames' stride.")]
        [SerializeField] private float crouchWalkSpeed = 2.5f;
        [SerializeField] private float groundAcceleration = 80f;
        [SerializeField] private float groundDeceleration = 100f;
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
        [Tooltip("A jump waits this long after W, so W + K can be an uppercut instead.")]
        [SerializeField] private float jumpDelay = 0.08f;

        [Header("Health")]
        [SerializeField] private float maxHealth = 100f;
        [Tooltip("Fraction of damage that still gets through a block.")]
        [SerializeField] private float blockDamageFactor = 0.2f;
        [Tooltip("Seconds after pressing block in which a hit is parried.")]
        [SerializeField] private float parryWindow = 0.18f;
        [Header("Guard meter (blocking can't last forever)")]
        [SerializeField] private float maxGuard = 100f;
        [Tooltip("A blocked hit wears the guard down by its damage x this (GRUNT's 11-damage kick: 33).")]
        [SerializeField] private float guardPerDamage = 3f;
        [Tooltip("Holding block wears it down too (per second).")]
        [SerializeField] private float guardHoldDrain = 8f;
        [Tooltip("Refill per second, once the guard has been down for guardRegenDelay.")]
        [SerializeField] private float guardRegen = 25f;
        [SerializeField] private float guardRegenDelay = 0.8f;
        [Tooltip("Guard break: stunned this long, open to full damage.")]
        [SerializeField] private float guardBreakStun = 1.1f;
        [Tooltip("After a guard break, the guard comes back at this much (0..1) once the stun wears off (full: each break takes the whole sequence of hits again).")]
        [Range(0f, 1f)] [SerializeField] private float guardAfterBreak = 1f;
        [Tooltip("A parry wins back this much guard.")]
        [SerializeField] private float parryGuardRefund = 20f;
        [SerializeField] private float hurtSeconds = 0.3f;

        [Header("Attacks (K)")]
        [SerializeField] private float attackDamage = 6f;
        [Tooltip("How far in front of him the punch reaches.")]
        [SerializeField] private float attackReach = 1.9f;
        [Tooltip("Frame of the punch where the fist is out.")]
        [SerializeField] private int attackHitFrame = 8;
        [SerializeField] private float uppercutDamage = 9f;
        [SerializeField] private float uppercutReach = 1.6f;
        [SerializeField] private int uppercutHitFrame = 30;
        [SerializeField] private float kickDamage = 10f;
        [SerializeField] private float kickReach = 2.8f;
        [SerializeField] private int kickHitFrame = 36;
        [Tooltip("Backflip frames where he is in the air (he travels backward between them).")]
        [SerializeField] private Vector2Int backflipAirFrames = new Vector2Int(38, 80);
        [Tooltip("How far back the backflip carries him.")]
        [SerializeField] private float backflipDistance = 2.6f;
        [Tooltip("Chain hits 2 and 3 (only used with chain2 / chain3 frames).")]
        [SerializeField] private int chain2HitFrame = 10;
        [SerializeField] private int chain3HitFrame = 17;
        [SerializeField] private float sweepDamage = 7f;
        [SerializeField] private float sweepReach = 3.2f;
        [SerializeField] private int sweepHitFrame = 15;
        [Tooltip("Seconds after a parry in which the next attack is a counter.")]
        [SerializeField] private float counterWindow = 1.5f;
        [SerializeField] private float counterMultiplier = 2f;

        [Header("Special (L)")]
        [SerializeField] private float specialDamage = 30f;
        [SerializeField] private float maxEnergy = 100f;
        [Tooltip("Energy the special uses. 100 = it needs a full bar and empties it.")]
        [SerializeField] private float specialCost = 100f;
        [Tooltip("Energy per second that charges by itself (hits charge it much faster). Not on Hard: there only attacks charge it.")]
        [SerializeField] private float energyRegen = 4f;
        [Tooltip("Energy gained per point of damage a normal attack deals.")]
        [SerializeField] private float energyPerDamage = 1.5f;
        [SerializeField] private float specialCooldown = 2.5f;

        [Header("Hit feel")]
        [Tooltip("Freeze when a hit lands (seconds): punch, uppercut / kick, laser.")]
        [SerializeField] private Vector3 hitStop = new Vector3(0.055f, 0.09f, 0.12f);
        [Tooltip("Knockback on the target (x shove, y lift): punch, uppercut, kick, laser.")]
        [SerializeField] private Vector2 punchKnock = new Vector2(3.5f, 0f);
        [SerializeField] private Vector2 uppercutKnock = new Vector2(1.5f, 9f);
        [SerializeField] private Vector2 kickKnock = new Vector2(12f, 0f);
        [SerializeField] private Vector2 laserKnock = new Vector2(9f, 2.5f);
        [Tooltip("Knockback from the sweep (trips the target up) and from chain3's finisher.")]
        [SerializeField] private Vector2 sweepKnock = new Vector2(2f, 7f);
        [SerializeField] private Vector2 finisherKnock = new Vector2(9f, 3f);
        [Tooltip("Height of the sweep's contact point above the target's feet.")]
        [SerializeField] private float sweepImpactHeight = 0.5f;
        [Tooltip("Height of the contact point above the target's feet: punch, uppercut, kick, laser.")]
        [SerializeField] private Vector4 impactHeights = new Vector4(3.7f, 4.1f, 2.9f, 2.6f);
        [Tooltip("The target's body for the laser (half width, height above the feet): the beam stops where it meets it.")]
        [SerializeField] private Vector2 laserBody = new Vector2(0.45f, 4.8f);

        [Header("Combo (punch, punch, kick)")]
        [Tooltip("Press K after a punch lands (from this many frames after the hit) to chain the next hit.")]
        [SerializeField] private int comboWindowAfterHit = 1;
        [Tooltip("The chained hit comes out this many frames after the punch's hit (the punch's recovery is cut).")]
        [SerializeField] private int comboCancelAfterHit = 5;
        [SerializeField] private float comboFinisherBonus = 1.3f;

        [Header("Sounds (Tools/make_combat_sfx.py)")]
        [SerializeField] private AudioClip[] footsteps;
        [SerializeField] private AudioClip jumpSound;
        [SerializeField] private AudioClip landSound;
        [SerializeField] private AudioClip crouchSound;
        [SerializeField] private AudioClip whooshLight;
        [SerializeField] private AudioClip whooshHeavy;
        [SerializeField] private AudioClip backflipSound;
        [SerializeField] private AudioClip hitLight;
        [SerializeField] private AudioClip hitHeavy;
        [Tooltip("Played on top of the impact when the target is a hologram.")]
        [SerializeField] private AudioClip holoHit;
        [SerializeField] private AudioClip blockRaise;
        [SerializeField] private AudioClip blockImpact;
        [Tooltip("Run / crouch-walk cycle positions (0..1) where a foot lands.")]
        [SerializeField] private Vector2 stepPhases = new Vector2(0.02f, 0.52f);

        [Header("Smoothing")]
        [Tooltip("When he switches from one animation to another, the old pose fades out over this long on top.")]
        [SerializeField] private float crossfadeSeconds = 0.08f;
        [Tooltip("Faint afterimages behind the fast part of each strike (the frames just before the hit).")]
        [SerializeField] private Color strikeTrailColor = new Color(0.85f, 0.95f, 1f, 0.28f);
        [SerializeField] private int strikeTrailFrames = 5;

        [Header("Squash and stretch")]
        [SerializeField] private Vector2 takeoffStretch = new Vector2(0.88f, 1.14f);
        [SerializeField] private Vector2 landingSquash = new Vector2(1.14f, 0.86f);
        [SerializeField] private float squashRecovery = 14f;

        public Vector3 Position => transform.position;
        public float Health01 => _health / maxHealth;
        public float Energy01 => _energy / maxEnergy;
        public float SpecialCost01 => specialCost / maxEnergy;
        /// <summary>While true (e.g. during the arena intro) the keyboard is ignored.</summary>
        public bool InputLocked { get; set; }
        /// <summary>Knocked out in the campaign: playing (or lying at the end of) the death fall.</summary>
        public bool Dying => _deathFrame >= 0f;
        /// <summary>How long the death fall takes to play (0 without death frames).</summary>
        public float DeathSeconds => Has(death) ? death.Length / Mathf.Max(1f, deathFps) : 0f;

        /// <summary>Connects the arena's HUD (the fighter's kit is its own scene, loaded next to the arena).</summary>
        public void SetHud(TrainingHud arenaHud) => hud = arenaHud;
        public bool Grounded => _grounded;
        /// <summary>The right end of the floor he can walk to (the campaign's CONTINUE exit is there).</summary>
        public float ArenaRight => arenaBounds.y;

        // What an AI opponent can read (TrainingDummy's campaign AI).
        /// <summary>Swinging an attack (any but the backflip dodge).</summary>
        public bool Attacking => _action != Action.None && _action != Action.Backflip;
        /// <summary>The attack's hit has gone out: he is in its recovery, open to a counter.</summary>
        public bool Recovering => Attacking && _hitsDone > 0 && !_comboQueued;
        /// <summary>Recovering from an attack that missed or was blocked: the only kind an AI should punish.</summary>
        public bool Punishable => Recovering && !_landed;
        /// <summary>Mid-backflip: hits pass through him.</summary>
        public bool Evading => _action == Action.Backflip || (soulRush != null && soulRush.Dashing);
        public bool Blocking => _blocking;
        /// <summary>Down in the crouch (or nearly): high shots pass overhead.</summary>
        public bool Crouching => _grounded && Has(crouch) && _crouchFrame >= Mathf.Min(crouchWalkMatch, crouch.Length - 1) * 0.6f;
        /// <summary>The guard meter, 0..1 (blocked hits and holding block wear it down; empty breaks the guard).</summary>
        public float Guard01 => maxGuard > 0f ? _guard / maxGuard : 1f;
        /// <summary>Guard just broke: stunned and open.</summary>
        public bool GuardBroken => _guardBroken > 0f;
        public bool FacingRight => _facingRight;
        public float VelocityX => _vx;
        /// <summary>His longest normal attack's reach.</summary>
        public float Reach => Mathf.Max(attackReach, Has(kick) ? kickReach : 0f, Has(sweep) ? sweepReach : 0f);

        private bool _held, _entrance, _wasRushing;

        private void Awake() => _groundY = transform.position.y;   // the floor; set before anything can move him

        /// <summary>Entrance: hidden <paramref name="height"/> units above his spot, waiting to drop in.</summary>
        public void HoldAbove(float height)
        {
            var p = transform.position;
            transform.position = new Vector3(p.x, _groundY + height, p.z);
            _grounded = false;
            _held = true;
            _vy = 0f;
        }

        /// <summary>Entrance: falls from where he is held and lands with a heavy impact.</summary>
        public void DropIn()
        {
            if (!_held) return;
            _held = false;
            _entrance = true;
            _vy = -4f;
        }

        /// <summary>
        /// Entrance: steps back <paramref name="distance"/> units behind himself (off the screen) and walks in to his
        /// spot, on his run cycle at <paramref name="pace"/> of his running speed. <see cref="WalkingIn"/> until there.
        /// </summary>
        public void WalkIn(float distance, float pace = 0.8f)
        {
            var p = transform.position;
            _walkTargetX = p.x;
            _walkDir = _facingRight ? 1f : -1f;
            _walkPace = Mathf.Clamp(pace, 0.1f, 1f);
            transform.position = new Vector3(p.x - _walkDir * distance, _groundY, p.z);
            _held = _entrance = false;
            _grounded = true;
            _vy = 0f;
            _walkIn = true;
        }

        /// <summary>True while walking in to his spot (<see cref="WalkIn"/>).</summary>
        public bool WalkingIn => _walkIn;

        private bool _walkIn;
        private float _walkTargetX, _walkDir = 1f, _walkPace = 0.8f;

        /// <summary>Entrance skipped: straight onto the floor (and onto his spot, if he was walking in).</summary>
        public void LandNow()
        {
            _held = _entrance = false;
            var p = transform.position;
            if (_walkIn)
            {
                _walkIn = false;
                p.x = _walkTargetX;
                _vx = 0f;
            }
            transform.position = new Vector3(p.x, _groundY, p.z);
            _grounded = true;
            _vy = 0f;
        }

        private float _groundY, _vx, _vy, _jumpBuffer;
        private bool _grounded = true, _facingRight = true, _jumpHeld, _jumpCut;
        private float _idleFrame, _runFrame, _crouchWalkFrame, _crouchFrame, _landingFrame = -1f, _blockFrame;
        private Vector2 _squash = Vector2.one;
        private Vector3 _shadowScale, _bodyScale;
        private float _blockHitFrame = -1f;   // >= 0 while the blocked-hit reaction plays
        private SpriteRenderer _ghost;        // the previous animation's last pose, fading out after a switch
        private float _ghostLeft;
        private Sprite[] _lastSet;
        private Sprite _lastFrame;
        private bool _lastFacingRight = true;
        private bool _wasBlocking, _wasCrouching, _whooshDone, _flipLanded;
        private int _stepIndex;
        private int _comboStep, _chainHits;     // 0 first punch, 1 second punch, 2 finishing kick
        private bool _comboQueued, _forceCrossfade;

        private Action _action;
        private float _actionFrame;
        private int _hitsDone;
        private bool _landed;           // this attack's hit connected (not blocked, parried or missed)
        private bool _blocking;
        private float _jumpPressedAt = -10f;
        private float _blockPressedAt = -10f, _hurt, _counter, _flash, _afterimageTimer;
        private float _health, _energy, _specialCooldown;
        private float _guard, _guardRegenWait, _guardBroken;
        private float _deathFrame = -1f;      // >= 0 once knocked out in the campaign (the death fall)
        private float _deathMinX = float.MinValue, _deathMaxX = float.MaxValue;   // where he can lie fully on screen

        private void Start()
        {
            _health = maxHealth;
            // Training starts with the special ready to try; a campaign fight starts with it empty (earned by fighting).
            _energy = RogueProtocol.Core.GameSession.GameType == RogueProtocol.Core.GameType.Campaign ? 0f : maxEnergy;
            _guard = maxGuard;
            if (shadow != null) _shadowScale = shadow.localScale;
            if (body != null)
            {
                _bodyScale = body.transform.localScale;
                _bodyScale.x = Mathf.Abs(_bodyScale.x);
                _ghost = new GameObject("Crossfade").AddComponent<SpriteRenderer>();
                _ghost.transform.SetParent(body.transform.parent, false);
                _ghost.transform.localPosition = body.transform.localPosition;
                _ghost.sharedMaterial = body.sharedMaterial;
                _ghost.sortingOrder = body.sortingOrder + 1;
                _ghost.enabled = false;
            }
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (_deathFrame >= 0f) { UpdateDeath(dt); return; }
            float input = 0f;
            _jumpHeld = false;
            // Keys come from the player's layout in Settings (ControlBindings); a gamepad works too.
            if (ControlBindings.Held(ControlAction.Left)) input -= 1f;
            if (ControlBindings.Held(ControlAction.Right)) input += 1f;
            bool jumpPressed = ControlBindings.Pressed(ControlAction.Jump);
            _jumpHeld = ControlBindings.Held(ControlAction.Jump);
            bool crouchHeld = ControlBindings.Held(ControlAction.Crouch);
            bool blockHeld = ControlBindings.Held(ControlAction.Block);
            bool blockPressed = ControlBindings.Pressed(ControlAction.Block);
            bool attackPressed = ControlBindings.Pressed(ControlAction.Attack);
            bool specialPressed = ControlBindings.Pressed(ControlAction.Special);
            if (InputLocked)
            {
                input = 0f;
                jumpPressed = _jumpHeld = crouchHeld = blockHeld = blockPressed = attackPressed = specialPressed = false;
            }
            if (_walkIn)
            {
                // The entrance walk: on toward his spot, and a clean stop on it.
                float left = (_walkTargetX - transform.position.x) * _walkDir;
                if (left <= Mathf.Abs(_vx) * dt)
                {
                    _walkIn = false;
                    _vx = 0f;
                    var p = transform.position;
                    transform.position = new Vector3(_walkTargetX, p.y, p.z);
                }
                else input = _walkDir * _walkPace;
            }
            if (!Has(attack)) attackPressed = false;      // no attack frames yet: blocking still works
            if (eyeLaser == null && pistonStrike == null && pistolShot == null && soulRush == null) specialPressed = false;
            if (jumpPressed) _jumpPressedAt = Time.time;
            bool upHeld = !InputLocked && ControlBindings.UpHeld();

            _hurt = Mathf.Max(0f, _hurt - dt);
            _counter = Mathf.Max(0f, _counter - dt);
            _specialCooldown = Mathf.Max(0f, _specialCooldown - dt);
            // The pistol reloads by itself on every difficulty (that is her gun-heavy playstyle); no charging during the intro.
            if ((PassiveCharge || pistolShot != null) && IntroOver())
                _energy = Mathf.Min(maxEnergy, _energy + energyRegen * dt);
            bool canAct = _hurt <= 0f;

            // --- block (ground only, not mid-attack) ---
            _blocking = blockHeld && _grounded && canAct && _action == Action.None;
            if (blockPressed && _blocking) _blockPressedAt = Time.time;
            // Guard meter: holding block wears it down (empty breaks it); it refills a moment after letting go.
            if (_guardBroken > 0f)
            {
                _guardBroken -= dt;
                // Recovered: the guard comes back part way (else blocking again would break it at once).
                if (_guardBroken <= 0f) { _guardBroken = 0f; _guard = Mathf.Max(_guard, maxGuard * guardAfterBreak); }
            }
            if (_blocking)
            {
                _guard -= guardHoldDrain * dt;
                _guardRegenWait = guardRegenDelay;
                if (_guard <= 0f) GuardBreak();
            }
            else if (_guardBroken <= 0f)
            {
                _guardRegenWait -= dt;
                if (_guardRegenWait <= 0f) _guard = Mathf.Min(maxGuard, _guard + guardRegen * dt);
            }
            if (_blocking && !_wasBlocking) Sfx(blockRaise, 0.55f);
            _wasBlocking = _blocking;
            int lastBlock = Mathf.Max(0, (block?.Length ?? 1) - 1);
            _blockFrame = Mathf.MoveTowards(_blockFrame, _blocking ? lastBlock : 0f, blockFps * dt);

            // --- combo: K pressed (alone) after a hit has landed queues the next hit of the chain
            // (punch, punch, kick; or attack, chain2, chain3 for fighters with their own chain) ---
            if (attackPressed && _action == Action.Attack && _comboStep < 2 && !crouchHeld && !upHeld && input == 0f &&
                _actionFrame >= AttackHitFrame + comboWindowAfterHit)
                _comboQueued = true;

            // --- start attacks ---
            if (canAct && _action == Action.None && !_blocking)
            {
                if (specialPressed && _grounded)
                {
                    if (_specialCooldown <= 0f && _energy >= specialCost - 0.01f)
                    {
                        _energy -= specialCost;
                        _specialCooldown = specialCooldown;
                        StartAction(Action.Special);
                        if (eyeLaser != null)
                            eyeLaser.Fire(_facingRight, () => TryHit(specialDamage, eyeLaser.Reach, true), LaserBodyDistance);
                        else if (pistonStrike != null)
                            pistonStrike.Fire(_facingRight, () => TryHit(specialDamage, pistonStrike.Reach, true), PistonRoom);
                        else if (pistolShot != null)
                            pistolShot.Fire(_facingRight, () => TryHit(specialDamage, pistolShot.Reach, true), PistonRoom);
                        else if (soulRush != null)
                        {
                            float rushFacing = _facingRight ? 1f : -1f;
                            soulRush.Fire(_facingRight, () => TryHit(specialDamage, soulRush.Reach, true, reached: true),
                                () => opponent == null ? float.PositiveInfinity
                                                       : (opponent.Position.x - transform.position.x) * rushFacing);
                        }
                    }
                    else if (hud != null)
                    {
                        hud.Popup(_specialCooldown > 0f ? "COOLDOWN" : "LOW ENERGY", HeadPosition(), new Color(0.7f, 0.75f, 0.85f), 30);
                    }
                }
                else if (attackPressed && _grounded)
                {
                    // S + K backflip (or sweep), W + K uppercut (the jump waits jumpDelay, so this wins),
                    // A / D + K kick, K punch.
                    bool wJustPressed = Time.time - _jumpPressedAt < jumpDelay;
                    if (crouchHeld && Has(backflip)) StartAction(Action.Backflip);
                    else if (crouchHeld && Has(sweep)) StartAction(Action.Sweep);
                    else if ((upHeld || wJustPressed) && Has(uppercut)) { StartAction(Action.Uppercut); _jumpBuffer = 0f; }
                    else if (input != 0f && Has(kick)) { _facingRight = input > 0f; StartAction(Action.Kick); }
                    else StartAction(Action.Attack);
                }
            }
            bool groundAction = _action != Action.None;

            // --- crouch: only on the ground; eases down while held, back up on release ---
            bool crouching = crouchHeld && _grounded && !_blocking && canAct && _action == Action.None;
            int lastCrouch = Mathf.Max(0, (crouch?.Length ?? 1) - 1);
            bool wantsCrouchWalk = crouching && Has(crouchWalk) && input != 0f;
            float crouchTarget = !crouching ? 0f : wantsCrouchWalk ? Mathf.Min(crouchWalkMatch, lastCrouch) : lastCrouch;
            _crouchFrame = Mathf.MoveTowards(_crouchFrame, crouchTarget, crouchFps * dt);
            bool inCrouch = _crouchFrame > 0.01f;
            if (crouching && !_wasCrouching) Sfx(crouchSound, 0.5f);
            _wasCrouching = crouching;

            if (input != 0f && canAct && _action == Action.None) _facingRight = input > 0f;

            // --- horizontal ---
            float facing = _facingRight ? 1f : -1f;
            // Crouch-walk once risen (or sunk) to the crouch-walk's height; until then he stays put.
            bool crouchWalking = wantsCrouchWalk && Mathf.Abs(_crouchFrame - crouchTarget) < 0.5f;
            bool rooted = _grounded && ((inCrouch && !crouchWalking) || _blocking || groundAction || !canAct);
            float target = rooted ? 0f : input * (crouchWalking ? crouchWalkSpeed : moveSpeed);
            float rate = !_grounded ? airAcceleration : (input != 0f && !rooted ? groundAcceleration : groundDeceleration);
            if (_grounded && input != 0f && Mathf.Sign(input) != Mathf.Sign(_vx)) rate = groundDeceleration;
            if (_hurt <= 0f || !_grounded) _vx = Mathf.MoveTowards(_vx, target, rate * dt);
            else _vx = Mathf.MoveTowards(_vx, 0f, groundDeceleration * 0.5f * dt);   // knocked back: slide to a stop
            if (_action == Action.Backflip)
            {
                // Carried backward while in the air, then he lands where he is.
                bool airborne = _actionFrame >= backflipAirFrames.x && _actionFrame < backflipAirFrames.y;
                float airSeconds = Mathf.Max(1, backflipAirFrames.y - backflipAirFrames.x) / Mathf.Max(1f, backflipFps);
                _vx = airborne ? -facing * backflipDistance / airSeconds : 0f;
            }
            bool rushing = soulRush != null && soulRush.Dashing;
            if (rushing) _vx = soulRush.Velocity;                 // Soul Rush: the dash carries him (through the target)
            else if (_wasRushing) _vx = 0f;                       // and stops dead where it ends (no sliding on)
            _wasRushing = rushing;
            if (soulRush != null && soulRush.TakeTurnAround()) _facingRight = !_facingRight;   // out the far side

            // --- jump ---
            _jumpBuffer = jumpPressed ? jumpBufferSeconds : Mathf.Max(0f, _jumpBuffer - dt);
            if (_jumpBuffer > 0f && Time.time - _jumpPressedAt >= jumpDelay &&
                _grounded && !crouchHeld && !_blocking && _action == Action.None && canAct)
            {
                _vy = jumpVelocity;
                _grounded = false;
                Sfx(jumpSound, 0.6f);
                _jumpBuffer = 0f;
                _jumpCut = false;
                _landingFrame = -1f;
                _crouchFrame = 0f;
                _squash = takeoffStretch;
            }

            var pos = transform.position;
            if (_walkIn)
            {
                pos.x += _vx * dt;                        // walking in from off the screen: outside the arena's walls
            }
            else
            {
                pos.x = Mathf.Clamp(pos.x + _vx * dt, arenaBounds.x, arenaBounds.y);
                if (pos.x <= arenaBounds.x || pos.x >= arenaBounds.y) _vx = 0f;
                if (!rushing) pos.x = KeepSpacing(pos.x, pos.y);   // mid-rush he passes through the target
            }
            if (!_grounded && !_held)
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
                    Sfx(landSound, _entrance ? 1f : Mathf.Lerp(0.35f, 0.8f, impact), _entrance ? 0.8f : 1f);
                    if (_entrance)
                    {
                        // Superhero landing: dust ring, puffs, flash, a beat of hit-stop and a big shake.
                        _entrance = false;
                        _landingFrame = Mathf.Max(0, (crouch?.Length ?? 1) - 1) * 0.75f;
                        _squash = new Vector2(1.25f, 0.72f);
                        ImpactFx.Landing(new Vector3(pos.x, _groundY, 0f));
                        HitStop.Trigger(0.07f);
                    }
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
            else if (!_grounded && Has(jump))
            {
                // Take-off pose going up fast, tuck at the top, legs reaching down as he falls.
                float t = Mathf.InverseLerp(jumpVelocity, -jumpVelocity * 0.9f, _vy);
                frame = jump[Mathf.Clamp(Mathf.RoundToInt(t * (jump.Length - 1)), 0, jump.Length - 1)];
            }
            else if (_blocking && _blockHitFrame >= 0f && Has(blockHit))
            {
                // Rocked back by a blocked hit, then back into the guard.
                _blockHitFrame += blockFps * dt;
                int i = Mathf.FloorToInt(_blockHitFrame);
                if (i >= blockHit.Length) _blockHitFrame = -1f;
                frame = blockHit[Mathf.Clamp(i, 0, blockHit.Length - 1)];
                _landingFrame = -1f;
            }
            else if (_blockFrame > 0.01f && Has(block))
            {
                frame = block[Mathf.Clamp(Mathf.RoundToInt(_blockFrame), 0, lastBlock)];
                _landingFrame = -1f;
            }
            else if (crouching && Has(crouchWalk) && Mathf.Abs(_vx) > 0.3f)
            {
                _landingFrame = -1f;
                float before = _crouchWalkFrame;
                _crouchWalkFrame = (_crouchWalkFrame + crouchWalkFps * dt *
                                    Mathf.Clamp(Mathf.Abs(_vx) / crouchWalkSpeed, 0.1f, 1f)) % crouchWalk.Length;
                Footstep(before, _crouchWalkFrame, crouchWalk.Length, 0.3f);
                frame = crouchWalk[(int)_crouchWalkFrame];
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
                float before = _runFrame;
                _runFrame = (_runFrame + runFps * dt * Mathf.Clamp(Mathf.Abs(_vx) / moveSpeed, 0.1f, 1f)) % run.Length;
                Footstep(before, _runFrame, run.Length, 0.5f);
                frame = run[(int)_runFrame];
            }
            else
            {
                _landingFrame = -1f;
                _runFrame = 0f;
                _idleFrame = Has(idle) ? (_idleFrame + idleFps * dt) % idle.Length : 0f;
                frame = Has(idle) ? idle[(int)_idleFrame] : null;
            }

            // --- crossfade: going into or out of an attack or the block, the old pose fades out on top of the new
            // one. Not for movement (idle / run / jump / crouch switch all the time and their frames already flow
            // into each other), and not when he turns around (the faded copy would face the wrong way).
            var set = CurrentSet(frame);
            bool combatSwitch = IsCombatSet(set) || IsCombatSet(_lastSet);
            bool sameFacing = _facingRight == _lastFacingRight;
            _lastFacingRight = _facingRight;
            bool switched = (set != _lastSet && combatSwitch) || _forceCrossfade;
            _forceCrossfade = false;
            if (_ghost != null && frame != null && _lastFrame != null && switched && sameFacing &&
                crossfadeSeconds > 0f)
            {
                _ghost.sprite = _lastFrame;
                _ghost.transform.localScale = body.transform.localScale;
                _ghostLeft = crossfadeSeconds;
            }
            if (frame != null)
            {
                _lastSet = set;
                _lastFrame = frame;
            }
            if (_ghost != null)
            {
                _ghostLeft = Mathf.Max(0f, _ghostLeft - dt);
                _ghost.enabled = _ghostLeft > 0f;
                if (_ghost.enabled) _ghost.color = new Color(1f, 1f, 1f, 0.85f * _ghostLeft / crossfadeSeconds);
            }

            // --- strike trail: faint afterimages behind the fast part of each strike ---
            if (body != null && (_action == Action.Attack || _action == Action.Uppercut || _action == Action.Kick ||
                                 _action == Action.Sweep))
            {
                int hitFrame = HitFrame(_action);
                if (_actionFrame >= hitFrame - strikeTrailFrames && _actionFrame <= hitFrame + 1f)
                {
                    _afterimageTimer -= dt;
                    if (_afterimageTimer <= 0f)
                    {
                        _afterimageTimer = 0.025f;
                        Afterimage.Spawn(body, strikeTrailColor, 0.14f);
                    }
                }
            }

            // --- squash / stretch, hit flash, facing (mirrored around the feet) ---
            _squash = Vector2.Lerp(_squash, Vector2.one, 1f - Mathf.Exp(-squashRecovery * dt));
            _flash = Mathf.Max(0f, _flash - dt);
            if (body != null)
            {
                if (frame != null) body.sprite = frame;
                body.transform.localScale = new Vector3(_bodyScale.x * _squash.x * facing, _bodyScale.y * _squash.y, _bodyScale.z);
                // Guard broken: dazed, flickering amber.
                body.color = _flash > 0f ? new Color(1f, 0.45f, 0.45f)
                           : _guardBroken > 0f ? Color.Lerp(Color.white, new Color(1f, 0.6f, 0.2f), 0.5f + 0.5f * Mathf.Sin(Time.time * 30f))
                           : Color.white;
            }

            // --- ground shadow stays on the floor and shrinks as he rises ---
            if (shadow != null)
            {
                float height = pos.y - _groundY;
                shadow.position = new Vector3(pos.x, _groundY, shadow.position.z);
                // Grows as he comes down; hidden while he is held above the screen for his entrance.
                shadow.localScale = _held ? Vector3.zero : _shadowScale * Mathf.Lerp(0.15f, 1f, Mathf.Clamp01(1f - height / 6f));
            }

            if (hud != null) hud.SetPlayer(Health01, Energy01, SpecialCost01, _specialCooldown, _counter > 0f);
        }

        private bool IsCombatSet(Sprite[] set) =>
            set != null && (set == attack || set == uppercut || set == kick || set == backflip ||
                            set == chain2 || set == chain3 || set == sweep || set == special ||
                            set == block || set == blockHit);

        /// <summary>Which animation a frame belongs to (to spot a switch for the crossfade).</summary>
        private Sprite[] CurrentSet(Sprite frame)
        {
            if (frame == null) return null;
            foreach (var set in new[] { idle, run, crouch, crouchWalk, jump, block, blockHit, attack, uppercut, kick, backflip,
                                        chain2, chain3, sweep, special })
                if (set != null && System.Array.IndexOf(set, frame) >= 0) return set;
            return null;
        }

        // ---------- attacks ----------

        private void StartAction(Action action, bool comboChain = false)
        {
            if (!comboChain)
            {
                _comboStep = 0;
                _chainHits = 0;
            }
            _comboQueued = false;
            _forceCrossfade = comboChain;
            _action = action;
            _actionFrame = 0f;
            _hitsDone = 0;
            _landed = false;
            _landingFrame = -1f;
            _whooshDone = false;
            _flipLanded = false;
        }

        /// <summary>A sound effect, with a little random pitch so repeats don't sound identical.</summary>
        private static void Sfx(AudioClip clip, float volume, float pitch = 1f)
        {
            if (clip != null) RogueProtocol.Audio.UiAudio.Play(clip, volume, pitch * Random.Range(0.93f, 1.07f));
        }

        /// <summary>A footstep when the cycle passes a point where a foot lands.</summary>
        private void Footstep(float before, float after, int length, float volume)
        {
            if (footsteps == null || footsteps.Length == 0 || length <= 0) return;
            float a = before / length, b = after / length;
            foreach (float phase in new[] { stepPhases.x, stepPhases.y })
            {
                bool crossed = a <= b ? (phase > a && phase <= b) : (phase > a || phase <= b);   // wrapped round
                if (!crossed) continue;
                _stepIndex = (_stepIndex + 1 + Random.Range(0, footsteps.Length - 1)) % footsteps.Length;
                Sfx(footsteps[_stepIndex], volume);
            }
        }

        private Sprite[] ActionFrames(Action action)
        {
            switch (action)
            {
                case Action.Attack: return AttackFrames;
                case Action.Uppercut: return uppercut;
                case Action.Kick: return kick;
                case Action.Backflip: return backflip;
                case Action.Sweep: return sweep;
                case Action.Special: return special;
                default: return null;
            }
        }

        /// <summary>True while the chain's third hit is the fighter's own finisher (chain3), not the A / D + K kick.</summary>
        private bool ChainFinisher => _action == Action.Attack && _comboStep >= 2 && Has(chain3);

        /// <summary>The current hit of the K chain: attack, then chain2 and chain3 when the fighter has them.</summary>
        private Sprite[] AttackFrames =>
            _comboStep == 1 && Has(chain2) ? chain2 : _comboStep >= 2 && Has(chain3) ? chain3 : attack;

        private int AttackHitFrame =>
            _comboStep == 1 && Has(chain2) ? chain2HitFrame : _comboStep >= 2 && Has(chain3) ? chain3HitFrame : attackHitFrame;

        private int HitFrame(Action action) =>
            action == Action.Uppercut ? uppercutHitFrame
            : action == Action.Kick ? kickHitFrame
            : action == Action.Sweep ? sweepHitFrame
            : action == Action.Backflip ? backflipAirFrames.x
            : AttackHitFrame;

        private void UpdateAction(float dt)
        {
            var frames = ActionFrames(_action);
            float fps = _action == Action.Uppercut ? uppercutFps
                      : _action == Action.Kick ? kickFps
                      : _action == Action.Backflip ? backflipFps
                      : _action == Action.Sweep ? sweepFps
                      : _action == Action.Special ? specialFps : attackFps;
            _actionFrame += fps * dt;
            // The Piston Strike holds its wind-up pose while it charges.
            if (_action == Action.Special && pistonStrike != null && pistonStrike.Charging)
                _actionFrame = pistonStrike.ChargePoseFrame(fps);

            // Whoosh just before the strike lands (the backflip: as he leaves the floor; then he lands).
            if (!_whooshDone && _action != Action.Special)
            {
                int strike = HitFrame(_action);
                int lead = _action == Action.Attack ? 7 : 10;                  // frames of swing before the hit
                if (_actionFrame >= strike - lead)
                {
                    _whooshDone = true;
                    if (_action == Action.Backflip) Sfx(backflipSound, 0.7f);
                    else Sfx(_action == Action.Attack && !ChainFinisher ? whooshLight : whooshHeavy, 0.6f);
                }
            }
            if (_action == Action.Backflip && !_flipLanded && _actionFrame >= backflipAirFrames.y)
            {
                _flipLanded = true;
                Sfx(landSound, 0.65f);
            }

            // Combo: the queued hit comes out once the punch is a few frames past its hit.
            if (_action == Action.Attack && _comboQueued && _actionFrame >= AttackHitFrame + comboCancelAfterHit)
            {
                int next = _comboStep + 1;
                // Fighters with their own chain finish on chain3; the rest finish with the A / D + K kick.
                StartAction(next >= 2 && !Has(chain3) && Has(kick) ? Action.Kick : Action.Attack, true);
                _comboStep = next;
                return;
            }

            if (_action == Action.Special)
            {
                // The special runs itself (and lands its hit when it fires); he holds his stance (or plays the
                // special's own pose) until both are done.
                bool busy = (eyeLaser != null && eyeLaser.Busy) || (pistonStrike != null && pistonStrike.Busy) ||
                           (pistolShot != null && pistolShot.Busy) || (soulRush != null && soulRush.Busy);
                if (!busy && (!Has(special) || _actionFrame >= special.Length)) _action = Action.None;
                return;
            }
            if (_action != Action.Backflip && _hitsDone == 0)
            {
                if (_actionFrame >= HitFrame(_action))
                {
                    _hitsDone = 1;
                    if (_action == Action.Uppercut) TryHit(uppercutDamage, uppercutReach, false);
                    else if (_action == Action.Kick) TryHit(kickDamage, kickReach, false);
                    else if (_action == Action.Sweep) TryHit(sweepDamage, sweepReach, false);
                    else TryHit(attackDamage, attackReach, false);
                }
            }

            if (!Has(frames) || _actionFrame >= frames.Length)
                _action = Action.None;
        }

        /// <summary>
        /// How far along the laser (from the eye, along the unit direction) it meets the target's body, or infinity if
        /// it misses (passes under its feet, i.e. strikes the floor first, or the target is behind him).
        /// </summary>
        private float LaserBodyDistance(Vector3 eye, Vector3 dir)
        {
            if (opponent == null || Mathf.Abs(dir.x) < 0.01f) return float.PositiveInfinity;
            float facing = Mathf.Sign(dir.x);
            var them = opponent.Position;
            float bottom = them.y - 0.1f, top = them.y + laserBody.y;
            // Eye already inside the body's width (point blank): stop right in front of the eye.
            float centre = (them.x - eye.x) * facing;
            if (centre < -laserBody.x) return float.PositiveInfinity;                     // behind him
            if (centre <= laserBody.x) return eye.y >= bottom && eye.y <= top ? 0.3f : float.PositiveInfinity;
            // Front face of the body.
            float t = (centre - laserBody.x) / Mathf.Abs(dir.x);
            float y = eye.y + dir.y * t;
            if (y >= bottom && y <= top) return t;
            // Coming down over the top of the head.
            if (y > top && dir.y < -0.01f)
            {
                float tt = (top - eye.y) / dir.y;
                float x = (eye.x + dir.x * tt - them.x) * facing;
                if (x >= -laserBody.x && x <= laserBody.x) return tt;
            }
            return float.PositiveInfinity;
        }

        /// <summary>
        /// How far the piston can ram out of the sole (at <paramref name="sole"/>, pointing along <paramref name="facing"/>)
        /// before it meets the target's body, or infinity if the target is behind him or out of its line.
        /// </summary>
        private float PistonRoom(Vector3 sole, float facing)
        {
            if (opponent == null) return float.PositiveInfinity;
            var them = opponent.Position;
            if (sole.y < them.y - 0.1f || sole.y > them.y + laserBody.y) return float.PositiveInfinity;
            float centre = (them.x - sole.x) * facing;
            if (centre >= -laserBody.x) return Mathf.Max(0f, centre - laserBody.x);
            // The foot is already past them: point blank if they are in front of him (no stroke), else behind him.
            return (them.x - transform.position.x) * facing > -0.2f ? 0f : float.PositiveInfinity;
        }

        private TrainingIntro _intro;
        private bool _introLooked;

        /// <summary>The special bar charges over time and on a parry, except on Hard: there only landing attacks charge it.</summary>
        private static bool PassiveCharge => RogueProtocol.Core.GameSession.Difficulty != RogueProtocol.Core.Difficulty.Hard;

        /// <summary>The arena's intro has played (or there is none): the fight is on.</summary>
        private bool IntroOver()
        {
            if (!_introLooked) { _intro = FindAnyObjectByType<TrainingIntro>(); _introLooked = true; }
            return _intro == null || _intro.Finished;
        }

        /// <summary>Lands a hit if the target is in reach; true if it connected (hit, blocked or parried).
        /// <paramref name="reached"/>: the move has already reached the target (Soul Rush passing through it), so only
        /// check that they are level.</summary>
        private bool TryHit(float damage, float reach, bool isSpecial, bool reached = false)
        {
            if (opponent == null) return false;
            float facing = _facingRight ? 1f : -1f;
            var me = transform.position;
            var them = opponent.Position;
            float ahead = (them.x - me.x) * facing;
            // The laser connects only where the beam actually meets the body (before it strikes the floor).
            // Other specials (the piston) use plain reach like a normal attack.
            bool laserSpecial = isSpecial && eyeLaser != null;
            float laserAt = laserSpecial ? LaserBodyDistance(eyeLaser.EyePosition, eyeLaser.Direction)
                                         : float.PositiveInfinity;
            bool inReach = laserSpecial ? laserAt <= eyeLaser.Range + 0.05f
                         : reached ? Mathf.Abs(me.y - them.y) < 2.6f
                         : ahead > -0.2f && ahead < reach && Mathf.Abs(me.y - them.y) < 2.6f;
            if (!inReach) return false;

            if (_comboStep >= 2) damage *= comboFinisherBonus;               // the combo's finishing hit
            bool counter = _counter > 0f;
            if (counter)
            {
                damage *= counterMultiplier;
                _counter = 0f;
            }
            var result = opponent.ReceiveHit(damage, facing);
            if (result == HitResult.Ignored) return false;
            if (result == HitResult.Hit)
            {
                _landed = true;
                Sfx(damage >= 9f || isSpecial ? hitHeavy : hitLight, 0.85f);
                if (opponent is TrainingDummy) Sfx(holoHit, 0.45f);
            }
            else Sfx(blockImpact, 0.8f, result == HitResult.Parried ? 1.3f : 1f);
            if (!isSpecial) _energy = Mathf.Min(maxEnergy, _energy + damage * energyPerDamage);
            if (result == HitResult.Hit)
            {
                // Hit feel: freeze, a burst at the contact point, and the target reacts to the move.
                bool laser = _action == Action.Special;     // any special (laser or piston)
                bool heavy = laser || _action == Action.Kick || _action == Action.Uppercut || _action == Action.Sweep ||
                             ChainFinisher;
                HitStop.Trigger(laser ? hitStop.z : heavy ? hitStop.y : hitStop.x + (_comboStep >= 2 ? 0.03f : 0f));
                float height = laser ? impactHeights.w : _action == Action.Uppercut ? impactHeights.y
                             : _action == Action.Kick ? impactHeights.z
                             : _action == Action.Sweep ? sweepImpactHeight : impactHeights.x;
                // The laser's burst goes where the beam meets the body.
                var contact = laser && !float.IsInfinity(laserAt)
                    ? eyeLaser.EyePosition + eyeLaser.Direction * laserAt
                    : them + new Vector3(-facing * 0.45f, height, 0f);
                ImpactFx.Spawn(contact, facing, heavy);
                if (opponent is TrainingDummy dummy)
                {
                    var knock = laser ? laserKnock : _action == Action.Uppercut ? uppercutKnock
                              : _action == Action.Kick ? kickKnock
                              : _action == Action.Sweep ? sweepKnock
                              : ChainFinisher ? finisherKnock : punchKnock;
                    dummy.Knock(new Vector2(knock.x * facing, knock.y));
                }
                if (_comboStep > 0)
                {
                    _chainHits++;
                    if (hud != null && _chainHits >= 1)
                        hud.Popup(_comboStep >= 2 ? "3 HIT COMBO" : "2 HIT", opponent.HeadPosition() + Vector3.up * 0.7f,
                                  new Color(1f, 0.85f, 0.25f), _comboStep >= 2 ? 44 : 34);
                }
            }
            if (hud != null)
            {
                if (counter) hud.Popup("COUNTER!", opponent.HeadPosition(), new Color(1f, 0.85f, 0.2f), 44);
            }
            return true;
        }

        private float KeepSpacing(float x, float y)
        {
            if (opponent == null || opponent.Down || opponent.Airborne || y - _groundY > 1.2f) return x;   // can jump over (or walk past him, down)
            float ox = opponent.Position.x;
            if (Mathf.Abs(x - ox) < bodySpacing)
            {
                float side = transform.position.x <= ox ? -1f : 1f;
                // No room on that side (the opponent is against a wall): step out on the open side instead.
                if (ox + side * bodySpacing < arenaBounds.x || ox + side * bodySpacing > arenaBounds.y) side = -side;
                x = ox + side * bodySpacing;
                if (_vx * side < 0f) _vx = 0f;
            }
            return Mathf.Clamp(x, arenaBounds.x, arenaBounds.y);
        }

        // ---------- getting hit ----------

        public HitResult ReceiveHit(float damage, float direction)
        {
            if (Dying) return HitResult.Ignored;                          // already down
            if (_action == Action.Backflip) return HitResult.Ignored;     // flipping out of the way
            if (soulRush != null && soulRush.Dashing) return HitResult.Ignored;   // rushing through
            var head = HeadPosition();
            // Blocking only works facing the hit.
            bool facingHit = (_facingRight ? 1f : -1f) == -Mathf.Sign(direction);
            if (_blocking && facingHit)
            {
                if (Time.time - _blockPressedAt <= parryWindow)
                {
                    _counter = counterWindow;
                    if (PassiveCharge) _energy = Mathf.Min(maxEnergy, _energy + 20f);
                    _guard = Mathf.Min(maxGuard, _guard + parryGuardRefund);
                    if (hud != null) hud.Popup("PARRY!", head, new Color(0.3f, 1f, 1f), 48);
                    Sfx(blockImpact, 0.8f, 1.3f);
                    return HitResult.Parried;
                }
                _guard -= damage * guardPerDamage;
                _guardRegenWait = guardRegenDelay;
                if (_guard > 0f)
                {
                    Damage(damage * blockDamageFactor);
                    _vx = direction * 2.5f;
                    if (_blockFrame >= Mathf.Max(0, (block?.Length ?? 1) - 1) - 0.5f) _blockHitFrame = 0f;   // fully covered
                    if (hud != null) hud.Popup("BLOCKED", head, new Color(0.5f, 0.8f, 1f), 32);
                    Sfx(blockImpact, 0.8f);
                    return HitResult.Blocked;
                }
                GuardBreak();                           // the guard gives way: this hit lands in full
            }

            Damage(damage);
            _action = Action.None;             // a hit interrupts attacks
            if (pistonStrike != null) pistonStrike.Cancel();
            if (pistolShot != null) pistolShot.Cancel();
            if (soulRush != null) soulRush.Cancel();
            _hurt = Mathf.Max(_hurt, hurtSeconds);    // (a guard break's stun outlasts the flinch)
            _flash = 0.15f;
            _vx = direction * 6f;
            _squash = new Vector2(0.92f, 1.06f);
            Sfx(damage >= 9f ? hitHeavy : hitLight, 0.85f);
            if (hud != null) hud.Popup(Mathf.RoundToInt(damage).ToString(), head, new Color(1f, 0.35f, 0.35f), 36);
            return HitResult.Hit;
        }

        /// <summary>
        /// The guard gives way: the block drops, he is stunned (open to full damage) and the guard refills from empty
        /// once he recovers.
        /// </summary>
        private void GuardBreak()
        {
            _guard = 0f;
            _blocking = false;
            _blockHitFrame = -1f;
            _hurt = Mathf.Max(_hurt, guardBreakStun);
            _guardBroken = guardBreakStun;
            _guardRegenWait = guardRegenDelay;
            _squash = new Vector2(1.08f, 0.9f);
            HitStop.Trigger(0.1f);
            Sfx(blockImpact, 1f, 0.6f);
            if (hud != null) hud.Popup("GUARD BREAK!", HeadPosition() + Vector3.up * 0.4f, new Color(1f, 0.6f, 0.2f), 50);
        }

        private void Damage(float amount)
        {
            _health -= amount;
            if (_health <= 0f)
            {
                if (KnockedOut != null)
                {
                    _health = 0f;               // campaign: a real knockout (the stage ends the fight)
                    StartDeath();
                    KnockedOut();
                    return;
                }
                _health = maxHealth;            // training: no knockouts, just a refill
                if (hud != null) hud.Popup("KO - HEALTH RESET", HeadPosition() + Vector3.up * 0.6f, Color.white, 34);
            }
        }

        /// <summary>A new round: full health and guard again (the energy is kept).</summary>
        public void Refill()
        {
            if (Dying) return;
            _health = maxHealth;
            _guard = maxGuard;
        }

        /// <summary>Knocked out: controls off, the attack / block dropped, and the death fall starts.</summary>
        private void StartDeath()
        {
            InputLocked = true;
            if (!Has(death)) return;
            _deathFrame = 0f;
            _action = Action.None;
            _blocking = false;
            _blockHitFrame = -1f;
            _guardBroken = 0f;
            _hurt = 0f;
            _squash = Vector2.one;
            if (_ghost != null) _ghost.enabled = false;
            // He falls backward and lies there at full length: by a screen edge, he slides in so all of him shows.
            var cam = Camera.main;
            if (cam != null && cam.orthographic)
            {
                float halfWidth = cam.orthographicSize * cam.aspect;
                var bounds = death[death.Length - 1].bounds;              // relative to the feet (the pivot)
                float behind = -bounds.min.x * _bodyScale.x + 0.3f, ahead = bounds.max.x * _bodyScale.x + 0.3f;
                float left = cam.transform.position.x - halfWidth, right = cam.transform.position.x + halfWidth;
                _deathMinX = _facingRight ? left + behind : left + ahead;
                _deathMaxX = _facingRight ? right - ahead : right - behind;
            }
        }

        /// <summary>
        /// The death fall: lands first if he was in the air (holding its first, standing frame), slides to a stop,
        /// then plays the fall once and lies still on its last frame.
        /// </summary>
        private void UpdateDeath(float dt)
        {
            var pos = transform.position;
            if (!_grounded)
            {
                _vy = Mathf.Max(_vy - fallGravity * dt, -maxFallSpeed);
                pos.y += _vy * dt;
                if (pos.y <= _groundY) { pos.y = _groundY; _vy = 0f; _grounded = true; }
            }
            else
            {
                _deathFrame += deathFps * dt;
            }
            _vx = Mathf.MoveTowards(_vx, 0f, groundDeceleration * dt);
            pos.x = Mathf.Clamp(pos.x + _vx * dt, arenaBounds.x, arenaBounds.y);
            if (_deathMinX <= _deathMaxX)
                pos.x = Mathf.MoveTowards(pos.x, Mathf.Clamp(pos.x, _deathMinX, _deathMaxX), 4f * dt);
            transform.position = pos;

            _flash = Mathf.Max(0f, _flash - dt);
            if (body != null)
            {
                body.sprite = death[Mathf.Clamp((int)_deathFrame, 0, death.Length - 1)];
                body.transform.localScale = new Vector3(_bodyScale.x * (_facingRight ? 1f : -1f), _bodyScale.y, _bodyScale.z);
                body.color = _flash > 0f ? new Color(1f, 0.45f, 0.45f) : Color.white;
            }
            if (shadow != null)
            {
                shadow.position = new Vector3(pos.x, _groundY, shadow.position.z);
                shadow.localScale = _shadowScale * Mathf.Lerp(0.15f, 1f, Mathf.Clamp01(1f - (pos.y - _groundY) / 6f));
            }
            if (hud != null) hud.SetPlayer(0f, Energy01, SpecialCost01, _specialCooldown, false);
        }

        /// <summary>Health ran out. With a listener (a campaign stage) it's a knockout; without, health refills.</summary>
        public event System.Action KnockedOut;

        public Vector3 HeadPosition() => transform.position + Vector3.up * 4.4f;

        private static bool Has(Sprite[] frames) => frames != null && frames.Length > 0;
    }
}
