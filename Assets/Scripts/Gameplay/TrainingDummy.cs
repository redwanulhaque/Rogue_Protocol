using UnityEngine;

namespace RogueProtocol.Gameplay
{
    /// <summary>
    /// Holographic sparring partner for the training arena: a translucent neon copy of a fighter that faces the
    /// player and takes hits (with damage numbers, a white flash, a shove or lift, a flinch and a glitch). When
    /// knocked out it dims, then resets to full health.
    /// In the campaign it becomes the enemy (<see cref="BecomeEnemy"/>); given <see cref="EnemyMoves"/> it gets the
    /// player's moveset (run, jump, crouch, crouch-walk: the same physics and frame logic as TrainingFighter), driven
    /// by an AI pressing its own "W A S D" (see <see cref="Think"/>); with attacks it also fights: normal attacks
    /// when the player is in reach, and now and then its special (telegraphed by a crouch and a glow). How well it
    /// fights follows the difficulty picked for the campaign (see Brain).
    /// ELECTRO's special is the sky strike instead (EnemyMoves.skyStrike): he crouches with a crackling glow, leaps off
    /// the top of the screen, and from up there hurls a ball of lightning at where the player stood (ElectroStrike:
    /// a target ring and a half-second warning to get out of it, or block), then drops back down.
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

        [Header("Moving (campaign enemy with EnemyMoves)")]
        [SerializeField] private Vector2 arenaBounds = new Vector2(-8f, 8f);
        [Tooltip("Closest it stands to the player (TrainingFighter.bodySpacing).")]
        [SerializeField] private float bodySpacing = 1.0f;
        [SerializeField] private float groundAcceleration = 80f;
        [SerializeField] private float groundDeceleration = 100f;
        [SerializeField] private float airAcceleration = 32f;
        [SerializeField] private float jumpVelocity = 12.5f;
        [SerializeField] private float riseGravity = 32f;
        [SerializeField] private float fallGravity = 58f;
        [SerializeField] private float apexGravityScale = 0.55f;
        [SerializeField] private float apexSpeed = 2.2f;
        [SerializeField] private float maxFallSpeed = 22f;
        [Tooltip("Crouch frame at the crouch-walk's height (TrainingFighter.crouchWalkMatch).")]
        [SerializeField] private int crouchWalkMatch = 20;
        [SerializeField] private float landingRecoverFps = 45f;
        [Tooltip("Where it likes to stand from the player (min, max). How smart it is comes from the difficulty (Brain).")]
        [SerializeField] private Vector2 preferredRange = new Vector2(2.2f, 4.5f);

        public Vector3 Position => transform.position;

        // Campaign: a real enemy in place of the hologram (see BecomeEnemy).
        private bool _solid;
        private static readonly Color SolidColor = Color.white;
        private static readonly Color SolidHitColor = new Color(1f, 0.45f, 0.45f, 1f);
        private static readonly Color SolidDownColor = new Color(0.45f, 0.45f, 0.5f, 1f);

        /// <summary>
        /// Campaign: play <paramref name="frames"/> (facing right) as a solid enemy instead of the hologram: no shimmer
        /// or glitch, a red hit flash, and a knockout is final (no reset).
        /// </summary>
        public void BecomeEnemy(Sprite[] frames, float fps, EnemyMoves moves = null)
        {
            _moves = moves != null && moves.Usable ? moves : null;
            _brain = Brain.For(RogueProtocol.Core.GameSession.Difficulty);
            if (_moves != null) _specialRest = _brain.specialRest.x;
            if (frames != null && frames.Length > 0)
            {
                idle = frames;
                idleFps = fps;
            }
            _solid = true;
            _frame = 0f;
            var pad = transform.Find("Projector");            // the hologram's glowing floor pad
            if (pad != null) pad.gameObject.SetActive(false);
        }

        /// <summary>
        /// Campaign: the enemy's KO fall (facing right, the feet point as pivot), played once when knocked out; the
        /// last frame holds (lying still). Without it a knocked-out enemy just dims.
        /// </summary>
        public void SetDeath(Sprite[] frames, float fps)
        {
            _death = frames;
            _deathFps = fps;
        }

        /// <summary>Campaign: knocked out (falling, or lying still). The player can walk past (and over) him.</summary>
        public bool Down => _solid && _state == State.Resetting;
        /// <summary>How long the KO fall takes to play (0 without death frames).</summary>
        public float DeathSeconds => Has(_death) ? _death.Length / Mathf.Max(1f, _deathFps) : 0f;
        /// <summary>High in the air (jumping, or up off the screen): the player walks under it.</summary>
        public bool Airborne => _jumpY > 1.2f;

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

        // Campaign KO fall (see SetDeath).
        private Sprite[] _death;
        private float _deathFps = 30f, _deathFrame = -1f;
        private float _deathMinX = float.MinValue, _deathMaxX = float.MaxValue;   // where he can lie fully on screen

        // Moving enemy: its own "keys" (set by Think), physics and animation, as TrainingFighter's.
        private EnemyMoves _moves;
        private float _input;                       // A / D: -1, 0, 1
        private bool _crouchHeld, _jumpPressed;     // S, W
        private float _vx, _vy, _jumpY, _crouchFrame, _crouchWalkFrame, _runFrame, _landingFrame = -1f;
        private bool _grounded = true;
        private float _thinkTimer;
        /// <summary>Seconds left reeling from a hit: no attacking or moving (each hit of a combo starts it again).</summary>
        private float _stun;
        private EnemyAttack _attack;                // the attack playing, or null
        private float _attackFrame, _attackRest, _specialRest, _attackStartX, _pathScale = 1f;
        private int _nextHit;
        private bool _attackFacingRight;
        private enum Plan { Wait, Approach, Hover, BackOff, Crouch, CrouchWalk, Jump }

        // The sky strike (EnemyMoves.skyStrike): crouch, leap off the screen, the ball (ElectroStrike), drop back down.
        private enum Sky { None, Windup, Rise, Aim, Return }
        private Sky _sky;
        private float _skyTimer;
        private bool _strikeDone;
        private const float SkyWindup = 0.4f, SkyLaunchSpeed = 30f, SkyReturnDelay = 0.35f;
        private Plan _plan;
        private float _planDir;

        /// <summary>Moving and fighting: the fight is on (the intro is over and the player can move).</summary>
        private bool Active => _moves != null && _state == State.Idle && target != null && !target.InputLocked;
        public bool Attacking => _attack != null;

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
            _stun = Mathf.Max(0f, _stun - dt);
            if (_moves != null && _sky != Sky.None)
            {
                _input = 0f; _crouchHeld = false; _jumpPressed = false;
                UpdateSky(dt);
            }
            else if (_moves != null)
            {
                if (Active) Think(dt);
                else { _input = 0f; _crouchHeld = false; _jumpPressed = false; }
                if (_state != State.Idle) _attack = null;
                Move(dt);
                if (_attack != null) UpdateAttack(dt);
            }
            // (Falling / lying after a KO, he keeps the way he faced when he went down.)
            if (_attack != null) _facingRight = _attackFacingRight;
            else if (_deathFrame < 0f && target != null && (_moves == null || (_input == 0f && _grounded)))
                _facingRight = target.Position.x > transform.position.x;

            // Knock-back shove springs back to its spot; a lift (uppercut) falls back to the floor.
            _shoveVelocity += (-_shove * 60f - _shoveVelocity * 9f) * dt;
            _shove += _shoveVelocity * dt;
            if (_lift > 0f || _liftVelocity > 0f)
            {
                _liftVelocity -= 32f * dt;
                _lift += _liftVelocity * dt;
                if (_lift <= 0f) { _lift = 0f; _liftVelocity = 0f; }
            }
            transform.position = _home + Vector3.right * _shove + Vector3.up * (_lift + _jumpY);
            // Flinch: leans back on its feet and springs upright.
            _tiltVelocity += (-_tilt * 160f - _tiltVelocity * 12f) * dt;
            _tilt += _tiltVelocity * dt;
            _glitch = Mathf.Max(0f, _glitch - dt);

            Sprite frame;
            if (_state == State.Resetting)
            {
                _timer -= dt;
                if (_timer <= 0f && !_solid)       // an enemy's knockout is final
                {
                    _health = maxHealth;
                    _state = State.Idle;
                    _frame = 0f;
                    if (resetSound != null) RogueProtocol.Audio.UiAudio.Play(resetSound, 0.5f);
                    if (hud != null) hud.Popup("DUMMY RESET", HeadPosition(), holoColor, 30);
                }
                frame = _deathFrame >= 0f ? DeathFrame(dt) : IdleFrame(0f);
            }
            else frame = (_moves != null ? MoveFrame(dt) : null) ?? IdleFrame(dt);

            if (body != null)
            {
                if (frame != null) body.sprite = frame;
                float build = _materialized * _materialized * (3f - 2f * _materialized);
                body.transform.localScale = new Vector3(_bodyScale.x * (_facingRight ? 1f : -1f),
                                                        _bodyScale.y * Mathf.Lerp(0.02f, 1f, build), _bodyScale.z);
                body.transform.localRotation = Quaternion.Euler(0f, 0f, _tilt);
                // Hologram glitch after a hit: it jitters sideways and flickers.
                body.transform.localPosition = new Vector3(_glitch > 0f && !_solid ? Random.Range(-0.09f, 0.09f) : 0f, 0f, 0f);
                var c = CurrentColor();
                if (_materialized < 1f) c.a *= _materialized * (Random.value < 0.3f ? 0.35f : 1f);
                if (_glitch > 0f && !_solid && Random.value < 0.35f) c.a *= 0.4f;
                body.color = c;
            }
            UpdateAura(dt);
            if (hud != null) hud.SetDummy(Health01);
        }

        // ---------- special aura (VOID CAESAR's Psycho Crusher) ----------

        private SpriteRenderer _auraHalo, _auraCore;
        private float _ghostTimer;
        private readonly System.Collections.Generic.List<AuraGhost> _ghosts = new System.Collections.Generic.List<AuraGhost>();

        private sealed class AuraGhost { public SpriteRenderer renderer; public float life, maxLife; public Color color; }

        private SpriteRenderer MakeAuraRenderer(string objectName, int orderOffset)
        {
            var go = new GameObject(objectName);
            go.transform.SetParent(body.transform, false);
            var r = go.AddComponent<SpriteRenderer>();
            r.sprite = ImpactFx.GlowSprite;
            if (ImpactFx.SpriteMaterial != null) r.sharedMaterial = ImpactFx.SpriteMaterial;
            r.sortingLayerID = body.sortingLayerID;
            r.sortingOrder = body.sortingOrder + orderOffset;
            r.enabled = false;
            return r;
        }

        /// <summary>The last frame of the attack's path where he is still travelling (the charge's end).</summary>
        private static float PathEnd(EnemyAttack a)
        {
            var c = a.travelCurve;
            if (c == null || c.Length < 2) return a.frames.Length;
            for (int i = c.Length - 2; i >= 0; i--)
                if (c[i + 1] - c[i] > 0.01f) return i + 1;
            return a.travelFrames.x;
        }

        /// <summary>
        /// A special with <see cref="EnemyAttack.aura"/>: a glowing halo around him that builds through the wind-up,
        /// flares and flickers through the charge with purple afterimages trailing behind him, and fades as he lands.
        /// </summary>
        private void UpdateAura(float dt)
        {
            for (int i = _ghosts.Count - 1; i >= 0; i--)
            {
                var g = _ghosts[i];
                g.life -= dt;
                if (g.life <= 0f || g.renderer == null)
                {
                    if (g.renderer != null) Destroy(g.renderer.gameObject);
                    _ghosts.RemoveAt(i);
                    continue;
                }
                var c = g.color; c.a *= g.life / g.maxLife; g.renderer.color = c;
            }
            var a = _attack;
            bool on = body != null && body.sprite != null && ImpactFx.GlowSprite != null && a != null && a.aura &&
                      _moves != null && _state == State.Idle && a.Usable;
            float power = 0f;
            if (on)
            {
                float f = _attackFrame;
                if (a == _moves.special)
                {
                    float lift = a.travelFrames.x, end = PathEnd(a);
                    power = f < lift ? Mathf.Clamp01((f - (lift - 16f)) / 16f) * 0.6f
                          : f <= end ? 1f
                          : Mathf.Clamp01(1f - (f - end) / 10f);
                }
                else        // every other attack: the aura flares as it starts and dies away as he recovers
                    power = Mathf.Clamp01(f / 8f) * Mathf.Clamp01((a.frames.Length - f) / 12f) * 0.85f;
            }
            if (power <= 0.01f)
            {
                if (_auraHalo != null) _auraHalo.enabled = false;
                if (_auraCore != null) _auraCore.enabled = false;
                _ghostTimer = 0f;
                return;
            }
            if (_auraHalo == null) { _auraHalo = MakeAuraRenderer("AuraHalo", -1); _auraCore = MakeAuraRenderer("AuraCore", -1); }
            var b = body.sprite.bounds;
            var glowSize = ImpactFx.GlowSprite.bounds.size;
            float flicker = 1f + 0.10f * Mathf.Sin(Time.time * 45f) + Random.Range(-0.06f, 0.06f);
            void Place(SpriteRenderer r, float scale, Color color)
            {
                r.enabled = true;
                r.transform.localPosition = b.center;
                r.transform.localScale = new Vector3(b.size.x * scale * flicker / glowSize.x,
                                                     b.size.y * scale * flicker / glowSize.y, 1f);
                r.color = color;
            }
            var halo = a.auraColor; halo.a = Mathf.Clamp01(0.75f * power);
            Place(_auraHalo, 1.55f, halo);
            var core = Color.Lerp(a.auraColor, Color.white, 0.55f); core.a = Mathf.Clamp01(0.55f * power);
            Place(_auraCore, 0.95f, core);
            // Afterimages: a purple copy of the sprite left behind every few hundredths of a second while he charges.
            _ghostTimer -= dt;
            if ((power > 0.9f || (a != _moves.special && power > 0.45f)) && _ghostTimer <= 0f)
            {
                _ghostTimer = 0.035f;
                var go = new GameObject("AuraGhost");
                go.transform.SetPositionAndRotation(body.transform.position, body.transform.rotation);
                go.transform.localScale = body.transform.lossyScale;
                var r = go.AddComponent<SpriteRenderer>();
                r.sprite = body.sprite;
                if (body.sharedMaterial != null) r.sharedMaterial = body.sharedMaterial;
                r.sortingLayerID = body.sortingLayerID;
                r.sortingOrder = body.sortingOrder - 2;
                var gc = Color.Lerp(a.auraColor, Color.white, 0.25f); gc.a = 0.5f;
                r.color = gc;
                _ghosts.Add(new AuraGhost { renderer = r, life = 0.28f, maxLife = 0.28f, color = gc });
            }
        }

        private void OnDestroy()
        {
            foreach (var g in _ghosts) if (g.renderer != null) Destroy(g.renderer.gameObject);
            _ghosts.Clear();
        }

        private Color CurrentColor()
        {
            if (_solid)
            {
                if (_flash > 0f) return SolidHitColor;
                if (_state == State.Resetting) return _deathFrame >= 0f ? SolidColor : SolidDownColor;
                // The sky strike's wind-up: an electric-blue glow flickers while he crouches to leap.
                if (_sky == Sky.Windup)
                {
                    float pulse = Random.value < 0.25f ? 1f : 0.5f + 0.5f * Mathf.Sin(Time.time * 50f);
                    return Color.Lerp(SolidColor, new Color(0.35f, 0.85f, 1f, 1f), 0.3f + 0.45f * pulse);
                }
                // The special's wind-up: an orange glow pulses while he crouches to spring (purple for an aura special).
                if (_attack != null && _moves != null && _attack == _moves.special && _attackFrame < _attack.travelFrames.x)
                {
                    float pulse = 0.5f + 0.5f * Mathf.Sin(Time.time * 40f);
                    var glow = _attack.aura ? _attack.auraColor : new Color(1f, 0.6f, 0.25f, 1f);
                    return Color.Lerp(SolidColor, glow, 0.35f + 0.35f * pulse);
                }
                return SolidColor;
            }
            if (_flash > 0f) return hitColor;
            var c = holoColor;
            if (_state == State.Resetting) c.a *= 0.25f;
            // Hologram shimmer.
            c.a *= 0.85f + 0.15f * Mathf.PerlinNoise(Time.time * 6f, 0.3f);
            return c;
        }

        // ---------- moving enemy ----------

        /// <summary>
        /// How the enemy fights at each difficulty (GameSession.Difficulty, picked before the campaign). Every level reads
        /// the player: it reacts to their attacks, makes them miss and punishes the whiff, knocks them out of the air,
        /// chains hits, and works their guard meter down with heavy hits to break it, then punishes the break. Easy does
        /// all of this sometimes; Medium and Hard react faster, rest less between attacks, take nearly every opening,
        /// and hit harder.
        /// </summary>
        private struct Brain
        {
            public float reaction;          // seconds before it reacts to what the player does
            public Vector2 think;           // how often it re-plans its movement
            public Vector2 attackRest;      // pause after its own attack
            public Vector2 specialRest;     // time between specials
            public float aggression;        // chance to take an opening when the player is in reach
            public float punish;            // chance to counter-attack a player stuck in an attack's recovery
            public float dodge;             // chance to step out of reach of an incoming attack
            public float antiAir;           // chance to kick a player jumping in
            public float respectGuard;      // chance to hold off (not hit the block) while the player guards
            public float guardPressure;     // chance to attack the guard instead, with heavy hits, to break it
            public float spacing;           // chance to hover just outside the player's reach (footsies)
            public float combo;             // chance to follow a landed attack straight into another
            public bool readsRange;         // picks the attack that fits the distance (else at random)
            public float damage;            // x the attacks' damage
            public float hitStun;           // seconds it reels from each hit (the player flinches 0.3); 0: none, it acts at once

            public static Brain For(RogueProtocol.Core.Difficulty d)
            {
                switch (d)
                {
                    case RogueProtocol.Core.Difficulty.Easy:
                        return new Brain { reaction = 0.12f, think = new Vector2(0.3f, 0.8f), attackRest = new Vector2(0.35f, 0.9f),
                            specialRest = new Vector2(7f, 11f), aggression = 0.95f, punish = 0.9f, dodge = 0.6f, antiAir = 0.7f,
                            respectGuard = 0.3f, guardPressure = 0.85f, spacing = 0.7f, combo = 0.6f, readsRange = true, damage = 1.25f,
                            hitStun = 0.2f };
                    case RogueProtocol.Core.Difficulty.Hard:
                        return new Brain { reaction = 0.06f, think = new Vector2(0.15f, 0.4f), attackRest = new Vector2(0.15f, 0.45f),
                            specialRest = new Vector2(4f, 7f), aggression = 1f, punish = 1f, dodge = 0.85f, antiAir = 0.92f,
                            respectGuard = 0.2f, guardPressure = 0.95f, spacing = 0.88f, combo = 0.9f, readsRange = true, damage = 1.5f,
                            hitStun = 0f };
                    default:    // Medium
                        return new Brain { reaction = 0.09f, think = new Vector2(0.22f, 0.6f), attackRest = new Vector2(0.25f, 0.65f),
                            specialRest = new Vector2(5.5f, 9f), aggression = 0.97f, punish = 0.95f, dodge = 0.72f, antiAir = 0.82f,
                            respectGuard = 0.25f, guardPressure = 0.9f, spacing = 0.8f, combo = 0.75f, readsRange = true, damage = 1.35f,
                            hitStun = 0f };
                }
            }
        }

        private Brain _brain = Brain.For(RogueProtocol.Core.Difficulty.Medium);
        // What it has noticed about the player (each read once per attack / jump / guard, after its reaction time).
        private float _playerAttackAt = -1f, _playerRecoverAt = -1f, _playerJumpAt = -1f, _playerGuardAt = -1f;
        private bool _readAttack, _readRecovery, _readJump, _readGuard, _holdingOff, _pressing, _readBreak;
        private bool _lastAttackLanded;
        private EnemyAttack _followUp;
        private float _guardTimer, _guardFrame, _scissorRest;

        /// <summary>
        /// The AI. First it reads the player (with its difficulty's reaction time): steps out of an incoming attack,
        /// punishes one that missed, kicks a player jumping in, holds off while they guard. Otherwise it takes its
        /// openings to attack, and between them re-plans its movement every so often from the distance: close in,
        /// hover at the edge of the player's reach, back off, crouch or crouch-walk, jump.
        /// </summary>
        private void Think(float dt)
        {
            float toPlayer = target.Position.x - _home.x;
            float dist = Mathf.Abs(toPlayer), towards = Mathf.Sign(toPlayer);
            _attackRest -= dt;
            _specialRest -= dt;
            _scissorRest -= dt;
            if (_attack != null || _stun > 0f) { _guardTimer = 0f; _input = 0f; _crouchHeld = false; _jumpPressed = false; return; }   // busy or reeling
            if (_guardTimer > 0f) { _guardTimer -= dt; _input = 0f; _crouchHeld = false; _jumpPressed = false; return; }   // guarding
            if (!_grounded) { _jumpPressed = false; return; }       // committed to the jump

            float now = Time.time, react = _brain.reaction * Random.Range(0.8f, 1.25f);
            bool facesMe = target.FacingRight == (toPlayer < 0f);

            // --- notice what the player starts doing ---
            if (target.Attacking) { if (_playerAttackAt < 0f) { _playerAttackAt = now; _readAttack = false; } }
            else _playerAttackAt = -1f;
            if (target.Punishable) { if (_playerRecoverAt < 0f) { _playerRecoverAt = now; _readRecovery = false; } }
            else _playerRecoverAt = -1f;
            if (!target.Grounded) { if (_playerJumpAt < 0f) { _playerJumpAt = now; _readJump = false; } }
            else _playerJumpAt = -1f;
            if (target.Blocking) { if (_playerGuardAt < 0f) { _playerGuardAt = now; _readGuard = false; } }
            else { _playerGuardAt = -1f; _holdingOff = false; _pressing = false; }
            if (!target.GuardBroken) _readBreak = false;

            // Their guard broke: they're stunned and open. Go in with the heaviest hit that reaches.
            if (target.GuardBroken && !_readBreak)
            {
                _readBreak = true;
                if (Random.value < Mathf.Max(_brain.punish, _brain.guardPressure))
                {
                    var heavy = PickHeavy(dist);
                    if (heavy != null) { StartAttack(heavy, towards); return; }
                    SetPlan(Plan.Approach, towards, 0.5f);
                    _attackRest = 0f;
                }
            }

            // A missed (or blocked) attack: counter while they recover.
            if (_playerRecoverAt >= 0f && !_readRecovery && now - _playerRecoverAt >= react)
            {
                _readRecovery = true;
                if (Random.value < _brain.punish)
                {
                    var counter = PickAttack(dist, true);
                    if (counter != null) { StartAttack(counter, towards); return; }
                    if (CanSpecial(dist)) { StartSpecial(towards); return; }
                    SetPlan(Plan.Approach, towards, 0.4f);           // too far: rush in for the next opening
                }
            }
            // An attack coming its way: step out of reach.
            if (_playerAttackAt >= 0f && !_readAttack && now - _playerAttackAt >= react)
            {
                _readAttack = true;
                if (facesMe && !target.Recovering && dist < target.Reach + 0.4f && Random.value < _brain.dodge && RoomBehind(towards))
                    SetPlan(Plan.BackOff, -towards, 0.3f);
                else if (Has(_moves.guard) && facesMe && dist < target.Reach + 0.8f && Random.value < 0.45f)
                {
                    _guardTimer = 0.6f; _guardFrame = 0f;           // raises his guard: blocks some of what lands
                    _input = 0f; _plan = Plan.Wait;
                }
            }
            // Jumping in at it: the head-high kick catches them in the air.
            if (_playerJumpAt >= 0f && !_readJump && now - _playerJumpAt >= react)
            {
                _readJump = true;
                bool comingIn = target.VelocityX * towards < -0.5f || dist < 2.5f;
                var kick = _moves.kick;
                if (comingIn && kick != null && kick.Usable && dist < kick.reach + 1.2f && Random.value < _brain.antiAir)
                {
                    StartAttack(kick, towards);
                    return;
                }
            }
            // Guarding: either work the guard down with heavy hits until it breaks, or don't hit it at all (no chip
            // for them to parry) and wait a step outside its reach for it to drop. A guard already worn low is
            // always worth pressing.
            if (_playerGuardAt >= 0f && !_readGuard && now - _playerGuardAt >= react)
            {
                _readGuard = true;
                float r = Random.value;
                _pressing = r < _brain.guardPressure || (_brain.guardPressure > 0f && target.Guard01 < 0.45f);
                _holdingOff = !_pressing && r < _brain.guardPressure + _brain.respectGuard;
                if (_holdingOff && dist < target.Reach + 0.3f && RoomBehind(towards)) SetPlan(Plan.BackOff, -towards, 0.25f);
            }
            bool pressing = _pressing && target.Blocking;

            // --- its own openings ---
            if (_attackRest <= 0f && !target.Evading && !_holdingOff)
            {
                if (_followUp != null)                               // chaining off a hit that landed
                {
                    var next = _followUp; _followUp = null;
                    if (dist <= next.reach * 0.95f) { StartAttack(next, towards); return; }
                }
                if (CanSpecial(dist) && Random.value < 0.02f + dt)
                {
                    StartSpecial(towards);
                    return;
                }
                var sc = _moves.scissor;
                if (sc != null && sc.Usable && _scissorRest <= 0f && Random.value < 0.015f + dt * 0.5f)
                {
                    var range = sc.useRange.y > 0f ? sc.useRange : new Vector2(2.2f, 5.5f);
                    if (dist > range.x && dist < range.y)
                    {
                        _scissorRest = Random.Range(3.5f, 6f);
                        StartAttack(sc, towards);
                        if (hud != null) hud.Popup(string.IsNullOrEmpty(sc.callout) ? "SCISSOR KICK!" : sc.callout,
                                                   HeadPosition() + Vector3.up * 0.5f, new Color(0.8f, 0.5f, 1f), 38);
                        return;
                    }
                }
                var pick = pressing ? PickHeavy(dist) : PickAttack(dist, false);
                if (pick != null)
                {
                    if (pressing || Random.value < _brain.aggression) { StartAttack(pick, towards); return; }
                    _attackRest = Random.Range(0.25f, 0.6f);         // let this opening go
                }
            }

            // --- movement ---
            _thinkTimer -= dt;
            if (_thinkTimer <= 0f)
            {
                _thinkTimer = Random.Range(_brain.think.x, _brain.think.y);
                float r = Random.value;
                float edge = target.Reach + 0.5f;                    // just outside the player's reach
                if (pressing)
                    _plan = Plan.Approach;                           // stay on them, in reach
                else if (_holdingOff)
                    _plan = dist < target.Reach + 0.3f ? Plan.BackOff : r < 0.7f ? Plan.Wait : Plan.Crouch;
                else if (Random.value < _brain.spacing && dist > edge - 0.6f && dist < edge + 2f)
                    _plan = Plan.Hover;
                else if (dist > preferredRange.y) _plan = r < 0.8f ? Plan.Approach : r < 0.9f ? Plan.Jump : Plan.CrouchWalk;
                else if (dist < preferredRange.x)
                    _plan = r < 0.4f ? Plan.BackOff : r < 0.6f ? Plan.Jump : r < 0.8f ? Plan.Crouch : Plan.Wait;
                else
                    _plan = r < 0.3f ? Plan.Wait : r < 0.5f ? Plan.Approach : r < 0.65f ? Plan.CrouchWalk
                          : r < 0.8f ? Plan.Crouch : r < 0.9f ? Plan.Jump : Plan.BackOff;
                if (_plan == Plan.BackOff && !RoomBehind(towards)) _plan = Plan.Jump;   // hemmed in by a wall
                _planDir = _plan == Plan.BackOff ? -towards : _plan == Plan.Jump ? (Random.value < 0.6f ? towards : 0f) : towards;
                if (_plan == Plan.Crouch) _thinkTimer *= 0.7f;
                if (_plan == Plan.BackOff) _thinkTimer = Random.Range(0.25f, 0.5f);
            }

            _jumpPressed = false;
            switch (_plan)
            {
                case Plan.Approach:
                    _crouchHeld = false;
                    _input = dist > preferredRange.x ? towards : 0f;
                    if (_input == 0f) _plan = Plan.Wait;
                    break;
                case Plan.Hover:
                {
                    // Footsies: dance at the edge of the player's reach, ready to step in when they whiff.
                    _crouchHeld = false;
                    float edge = target.Reach + 0.5f;
                    _input = dist < edge - 0.25f && RoomBehind(towards) ? -towards : dist > edge + 0.35f ? towards : 0f;
                    break;
                }
                case Plan.BackOff:
                    _crouchHeld = false;
                    _input = _planDir;
                    break;
                case Plan.Crouch:
                    _crouchHeld = true; _input = 0f;
                    break;
                case Plan.CrouchWalk:
                    _crouchHeld = true;
                    _input = dist > bodySpacing + 0.4f ? _planDir : 0f;
                    break;
                case Plan.Jump:
                    _crouchHeld = false;
                    _jumpPressed = true; _input = _planDir; _plan = Plan.Wait;
                    break;
                default:
                    _crouchHeld = false; _input = 0f;
                    break;
            }
        }

        private void SetPlan(Plan plan, float dir, float seconds)
        {
            _plan = plan;
            _planDir = dir;
            _thinkTimer = seconds;
        }

        private bool RoomBehind(float towards) =>
            _home.x - towards * 1.5f >= arenaBounds.x && _home.x - towards * 1.5f <= arenaBounds.y;

        /// <summary>Running, crouching and jumping from the AI's keys: TrainingFighter's movement.</summary>
        private void Move(float dt)
        {
            var m = _moves;
            bool crouching = _crouchHeld && _grounded;
            int lastCrouch = Mathf.Max(0, (m.crouch?.Length ?? 1) - 1);
            bool wantsCrouchWalk = crouching && Has(m.crouchWalk) && _input != 0f;
            float crouchTarget = !crouching ? 0f : wantsCrouchWalk ? Mathf.Min(crouchWalkMatch, lastCrouch) : lastCrouch;
            _crouchFrame = Mathf.MoveTowards(_crouchFrame, crouchTarget, m.crouchFps * dt);
            bool inCrouch = _crouchFrame > 0.01f;
            if (_input != 0f && _grounded) _facingRight = _input > 0f;

            bool crouchWalking = wantsCrouchWalk && Mathf.Abs(_crouchFrame - crouchTarget) < 0.5f;
            bool rooted = _grounded && ((inCrouch && !crouchWalking) || _state != State.Idle || _attack != null);
            float targetSpeed = rooted ? 0f : _input * (crouchWalking ? m.crouchWalkSpeed : m.runSpeed);
            float rate = !_grounded ? airAcceleration : (_input != 0f && !rooted ? groundAcceleration : groundDeceleration);
            if (_grounded && _input != 0f && Mathf.Sign(_input) != Mathf.Sign(_vx)) rate = groundDeceleration;
            _vx = Mathf.MoveTowards(_vx, targetSpeed, rate * dt);

            if (_jumpPressed && _grounded && !_crouchHeld && Has(m.jump))
            {
                _vy = jumpVelocity;
                _grounded = false;
                _landingFrame = -1f;
                _crouchFrame = 0f;
            }
            _jumpPressed = false;

            float x = Mathf.Clamp(_home.x + _vx * dt, arenaBounds.x, arenaBounds.y);
            if (x <= arenaBounds.x || x >= arenaBounds.y) _vx = 0f;
            // Knocked out by a screen edge: slides in while he falls, so all of him lies on screen.
            if (_deathFrame >= 0f && _deathMinX <= _deathMaxX)
                x = Mathf.MoveTowards(x, Mathf.Clamp(x, _deathMinX, _deathMaxX), 4f * dt);
            bool down = Down;                           // the player walks past a knocked-out enemy
            // Keeps its distance from the player, unless one of them is jumping over the other.
            if (!down && target != null && !Airborne && target.Grounded)
            {
                float ox = target.Position.x;
                if (Mathf.Abs(x - ox) < bodySpacing)
                {
                    float side = _home.x <= ox ? -1f : 1f;
                    // No room on that side (the player is against a wall): step out on the open side instead.
                    if (ox + side * bodySpacing < arenaBounds.x || ox + side * bodySpacing > arenaBounds.y) side = -side;
                    x = Mathf.Clamp(ox + side * bodySpacing, arenaBounds.x, arenaBounds.y);
                    if (_vx * side < 0f) _vx = 0f;
                }
            }
            // A special with its own path (SERGEANT's leap): he is where the animation has carried him by this frame,
            // so the sprite (rendered in place) and the movement match the original clip exactly.
            var curve = _attack?.travelCurve;
            bool onPath = curve != null && curve.Length > 0;
            if (onPath)
            {
                int i = Mathf.Clamp((int)_attackFrame, 0, curve.Length - 1);
                float offset = Mathf.Lerp(curve[i], curve[Mathf.Min(i + 1, curve.Length - 1)], _attackFrame - Mathf.Floor(_attackFrame));
                x = Mathf.Clamp(_attackStartX + (_attackFacingRight ? 1f : -1f) * offset * _pathScale, arenaBounds.x, arenaBounds.y);
            }
            // Otherwise the special carries him forward at a steady speed (GRUNT's spin).
            else if (_attack != null && _attack.travel > 0f && _attackFrame >= _attack.travelFrames.x && _attackFrame < _attack.travelFrames.y)
            {
                float seconds = Mathf.Max(1, _attack.travelFrames.y - _attack.travelFrames.x) / Mathf.Max(1f, _attack.fps);
                x = Mathf.Clamp(x + (_attackFacingRight ? 1f : -1f) * _attack.travel / seconds * dt, arenaBounds.x, arenaBounds.y);
            }
            // (Not on a path: it was scaled when he set off to land just short of the player.)
            if (!down && !onPath && target != null && !Airborne && target.Grounded && Mathf.Abs(x - target.Position.x) < bodySpacing)
            {
                float ox = target.Position.x, side = _home.x <= ox ? -1f : 1f;
                if (ox + side * bodySpacing < arenaBounds.x || ox + side * bodySpacing > arenaBounds.y) side = -side;
                x = Mathf.Clamp(ox + side * bodySpacing, arenaBounds.x, arenaBounds.y);
            }
            _home.x = x;

            if (!_grounded)
            {
                float g = _vy > 0f ? riseGravity : fallGravity;
                if (Mathf.Abs(_vy) < apexSpeed) g *= apexGravityScale;
                _vy = Mathf.Max(_vy - g * dt, -maxFallSpeed);
                _jumpY += _vy * dt;
                if (_jumpY <= 0f)
                {
                    float impact = Mathf.Clamp01(-_vy / jumpVelocity);
                    _jumpY = 0f; _vy = 0f; _grounded = true;
                    if (_input == 0f && Has(m.crouch)) _landingFrame = Mathf.Min(6, lastCrouch) * impact;
                }
            }
        }

        /// <summary>The moving enemy's frame (as TrainingFighter's), or null for the idle loop.</summary>
        private Sprite MoveFrame(float dt)
        {
            var m = _moves;
            int lastCrouch = Mathf.Max(0, (m.crouch?.Length ?? 1) - 1);
            if (_attack != null)
            {
                _landingFrame = -1f;
                return _attack.frames[Mathf.Clamp((int)_attackFrame, 0, _attack.frames.Length - 1)];
            }
            if (_guardTimer > 0f && Has(m.guard))
            {
                _landingFrame = -1f;
                _guardFrame = Mathf.MoveTowards(_guardFrame, Mathf.Min(m.guardHold, m.guard.Length - 1), m.guardFps * dt);
                return m.guard[Mathf.Clamp((int)_guardFrame, 0, m.guard.Length - 1)];
            }
            if (!_grounded && Has(m.jump))
            {
                float t = Mathf.InverseLerp(jumpVelocity, -jumpVelocity * 0.9f, _vy);
                return m.jump[Mathf.Clamp(Mathf.RoundToInt(t * (m.jump.Length - 1)), 0, m.jump.Length - 1)];
            }
            if (_crouchHeld && Has(m.crouchWalk) && Mathf.Abs(_vx) > 0.3f)
            {
                _landingFrame = -1f;
                _crouchWalkFrame = (_crouchWalkFrame + m.crouchWalkFps * dt *
                                    Mathf.Clamp(Mathf.Abs(_vx) / m.crouchWalkSpeed, 0.1f, 1f)) % m.crouchWalk.Length;
                return m.crouchWalk[(int)_crouchWalkFrame];
            }
            if (_crouchFrame > 0.01f && Has(m.crouch))
            {
                _landingFrame = -1f;
                return m.crouch[Mathf.Clamp(Mathf.RoundToInt(_crouchFrame), 0, lastCrouch)];
            }
            if (_landingFrame > 0f && _input == 0f && Has(m.crouch))
            {
                _landingFrame = Mathf.MoveTowards(_landingFrame, 0f, landingRecoverFps * dt);
                return m.crouch[Mathf.Clamp(Mathf.RoundToInt(_landingFrame), 0, lastCrouch)];
            }
            _landingFrame = -1f;
            if (Mathf.Abs(_vx) > 0.3f && Has(m.run))
            {
                _runFrame = (_runFrame + m.runFps * dt * Mathf.Clamp(Mathf.Abs(_vx) / m.runSpeed, 0.1f, 1f)) % m.run.Length;
                return m.run[(int)_runFrame];
            }
            _runFrame = 0f;
            return null;
        }

        private static bool Has(Sprite[] frames) => frames != null && frames.Length > 0;

        private bool CanSpecial(float dist)
        {
            if (_specialRest > 0f) return false;
            if (_moves.skyStrike) return dist > 2f;                  // from anywhere: it comes down where they stand
            var sp = _moves.special;
            if (sp == null || !sp.Usable) return false;
            // Each special has its own range (a shot is fired from afar); unset: GRUNT's rush, 2.5 to 7.
            var range = sp.useRange.y > 0f ? sp.useRange : new Vector2(2.5f, 7f);
            return dist > range.x && dist < range.y;
        }

        private void StartSpecial(float towards)
        {
            if (_moves.skyStrike)
            {
                _sky = Sky.Windup;
                _skyTimer = 0f;
                _strikeDone = false;
                _attack = null;
                _vx = 0f;
                _facingRight = towards > 0f;
                _specialRest = Random.Range(_brain.specialRest.x, _brain.specialRest.y);
                if (hud != null) hud.Popup("ELECTRO STRIKE!", HeadPosition() + Vector3.up * 0.5f, new Color(0.35f, 0.85f, 1f), 40);
                return;
            }
            var sp = _moves.special;
            StartAttack(sp, towards);
            _specialRest = Random.Range(_brain.specialRest.x, _brain.specialRest.y);
            string callout = string.IsNullOrEmpty(sp.callout) ? "HURRICANE KICK!" : sp.callout;
            if (hud != null) hud.Popup(callout, HeadPosition() + Vector3.up * 0.5f,
                sp.aura ? sp.auraColor : new Color(1f, 0.55f, 0.15f), 40);
        }

        /// <summary>
        /// A normal attack that reaches the player from here, or null. Reading the range: the jab up close (fast),
        /// the elbow's lunge in the middle, the kick at the edge (longest); a counter takes the fastest that reaches.
        /// Otherwise: at random (the jab most often), falling back to the jab.
        /// </summary>
        /// <summary>The hardest-hitting normal attack that reaches (most guard damage, most punishment), or null.</summary>
        private EnemyAttack PickHeavy(float dist)
        {
            EnemyAttack best = null;
            foreach (var a in new[] { _moves.heavy, _moves.uppercut, _moves.kick, _moves.elbow, _moves.jab })
                if (a != null && a.Usable && dist <= a.reach * 0.95f && (best == null || a.damage * (a.hits?.Length ?? 1) > best.damage * (best.hits?.Length ?? 1)))
                    best = a;
            return best;
        }

        private EnemyAttack PickAttack(float dist, bool fastest)
        {
            var m = _moves;
            bool Fits(EnemyAttack a) => a != null && a.Usable && dist <= a.reach * 0.95f;
            if (!fastest && (Fits(m.uppercut) || Fits(m.heavy) || Fits(m.crouchKick)) && Random.value < 0.4f)
            {
                var pool = new System.Collections.Generic.List<EnemyAttack>();
                if (Fits(m.uppercut)) pool.Add(m.uppercut);
                if (Fits(m.heavy)) pool.Add(m.heavy);
                if (Fits(m.crouchKick)) pool.Add(m.crouchKick);
                return pool[Random.Range(0, pool.Count)];
            }
            if (_brain.readsRange)
            {
                if (fastest) return Fits(m.jab) ? m.jab : Fits(m.elbow) ? m.elbow : Fits(m.kick) ? m.kick : null;
                if (dist < 1.8f && Fits(m.jab)) return Random.value < 0.7f ? m.jab : Fits(m.elbow) ? m.elbow : m.jab;
                if (dist < 2.4f && Fits(m.elbow)) return Random.value < 0.6f ? m.elbow : Fits(m.jab) ? m.jab : m.elbow;
                return Fits(m.kick) ? m.kick : Fits(m.elbow) ? m.elbow : Fits(m.jab) ? m.jab : null;
            }
            float r = Random.value;
            var pick = r < 0.45f ? m.jab : r < 0.7f ? m.elbow : m.kick;
            return Fits(pick) ? pick : Fits(m.jab) ? m.jab : null;
        }

        private void StartAttack(EnemyAttack attack, float towards)
        {
            _attack = attack;
            _attackFrame = 0f;
            _attackStartX = _home.x;
            // A special with its own path (SERGEANT's leap) is stretched or shortened to land him just in front of the
            // player, so the whole arc plays out instead of stopping against them in mid-air.
            _pathScale = 1f;
            var curve = attack.travelCurve;
            if (curve != null && curve.Length > 0 && curve[curve.Length - 1] > 0.01f && target != null)
            {
                float gap = Mathf.Abs(target.Position.x - _home.x) - bodySpacing;
                _pathScale = Mathf.Clamp(gap / curve[curve.Length - 1], 0.4f, 1.6f);
            }
            _nextHit = 0;
            _attackFacingRight = towards > 0f;
            _lastAttackLanded = false;
            _crouchFrame = 0f;
            _vx = 0f;
        }

        private void UpdateAttack(float dt)
        {
            var a = _attack;
            _attackFrame += a.fps * dt;
            while (_nextHit < (a.hits?.Length ?? 0) && _attackFrame >= a.hits[_nextHit])
            {
                if (a.effect != EnemyAttack.Effect.None) FireEffect(a);
                else LandHit(a);
                _nextHit++;
            }
            if (_attackFrame >= a.frames.Length)
            {
                var done = _attack;
                _attack = null;
                _attackRest = Random.Range(_brain.attackRest.x, _brain.attackRest.y);
                if (_pressing && target != null && target.Blocking) _attackRest *= 0.4f;   // keep the pressure on
                _thinkTimer = 0f;
                // A hit that landed: follow straight up with another (jab into the kick or elbow) while they reel.
                if (_lastAttackLanded && done != _moves.special && Random.value < _brain.combo)
                {
                    if (_moves.chain)              // jab, elbow, kick: a 3-hit string
                        _followUp = done == _moves.jab ? _moves.elbow : done == _moves.elbow ? _moves.kick : null;
                    else
                        _followUp = done == _moves.jab ? (Random.value < 0.5f ? _moves.kick : _moves.elbow) : _moves.jab;
                    if (_followUp != null && !_followUp.Usable) _followUp = null;
                    if (_followUp != null) _attackRest = 0.05f;
                }
            }
        }

        /// <summary>
        /// The sky strike, step by step: the crouch (hit him now and it's off), the leap off the top of the screen,
        /// the ball (ElectroStrike: a half-second warning, then it comes down on the ring), and the drop back down to
        /// where he left, landing heavily. Off the screen he can't be hit.
        /// </summary>
        private void UpdateSky(float dt)
        {
            var cam = Camera.main;
            float top = cam != null && cam.orthographic ? cam.transform.position.y + cam.orthographicSize : _home.y + 12f;
            float offScreen = top - _home.y + 1.5f;                   // his feet above the top edge
            int lastCrouch = Mathf.Max(0, (_moves.crouch?.Length ?? 1) - 1);
            switch (_sky)
            {
                case Sky.Windup:
                    _skyTimer += dt;
                    _crouchFrame = Mathf.MoveTowards(_crouchFrame, lastCrouch, _moves.crouchFps * dt);
                    if (_skyTimer >= SkyWindup)
                    {
                        _sky = Sky.Rise;
                        _grounded = false;
                        _vy = SkyLaunchSpeed;
                        _crouchFrame = 0f;
                        ImpactFx.Spawn(transform.position + Vector3.up * 0.3f, _facingRight ? 1f : -1f, true);
                    }
                    break;
                case Sky.Rise:
                    _jumpY += _vy * dt;
                    if (_jumpY >= offScreen)
                    {
                        _sky = Sky.Aim;
                        float aimX = target != null ? target.Position.x : _home.x;
                        var ground = new Vector3(aimX, _home.y, 0f);
                        var sky = new Vector3(Mathf.Lerp(_home.x, aimX, 0.35f), top - 1.3f, 0f);
                        ElectroStrike.Launch(sky, ground, _moves.skyStrikeWarning, _moves.skyStrikeRadius, StrikeLanded);
                    }
                    break;
                case Sky.Aim:
                    if (_strikeDone && (_skyTimer += dt) >= SkyReturnDelay)
                    {
                        _sky = Sky.Return;
                        _jumpY = offScreen;
                        _vy = -8f;
                    }
                    break;
                case Sky.Return:
                    _vy = Mathf.Max(_vy - fallGravity * dt, -maxFallSpeed * 1.6f);
                    _jumpY += _vy * dt;
                    if (_jumpY <= 0f)
                    {
                        _jumpY = 0f; _vy = 0f; _grounded = true;
                        _sky = Sky.None;
                        if (Has(_moves.crouch)) _landingFrame = Mathf.Min(10, lastCrouch);
                        ImpactFx.Landing(new Vector3(_home.x, _home.y, 0f));
                        _attackRest = Random.Range(_brain.attackRest.x, _brain.attackRest.y);
                        _thinkTimer = 0f;
                    }
                    break;
            }
        }

        /// <summary>The ball came down at <paramref name="ground"/>: the player inside the blast takes the hit (a block
        /// facing it takes it on the guard).</summary>
        private void StrikeLanded(Vector3 ground)
        {
            _strikeDone = true;
            _skyTimer = 0f;
            if (target == null) return;
            var them = target.Position;
            if (Mathf.Abs(them.x - ground.x) > _moves.skyStrikeRadius) return;
            float push = them.x >= ground.x ? 1f : -1f;
            var result = target.ReceiveHit(_moves.skyStrikeDamage * _brain.damage, push);
            if (result == HitResult.Hit) HitStop.Trigger(0.12f);
        }

        /// <summary>
        /// A special with an effect at its hit frame. Projectile (CORPORAL's Shock Pistol): a bolt leaves his gun's
        /// muzzle and hits the player when it reaches them (see EnemySpecialFx). Slam (SERGEANT's Ground Pound): where
        /// his fists hit the floor, dust bursts and everyone within effectRange of it (and not jumping clear) is hit.
        /// </summary>
        private void FireEffect(EnemyAttack a)
        {
            float facing = _attackFacingRight ? 1f : -1f;
            var origin = new Vector3(_home.x + a.effectOrigin.x * facing, _home.y + a.effectOrigin.y, transform.position.z);
            bool Strike(Vector3 at)
            {
                if (target == null) return false;
                var result = target.ReceiveHit(a.damage * _brain.damage, facing);
                if (result == HitResult.Ignored) return false;
                if (result == HitResult.Hit)
                {
                    _lastAttackLanded = true;
                    HitStop.Trigger(0.11f);
                    ImpactFx.Spawn(at, facing, true);
                }
                return true;
            }
            if (a.effect == EnemyAttack.Effect.Slam)
            {
                var floor = new Vector3(origin.x, _home.y, 0f);
                ImpactFx.Landing(floor);                    // dust ring, flash and a heavy shake
                if (target == null) return;
                var them = target.Position;
                bool near = Mathf.Abs(them.x - floor.x) <= a.effectRange;
                bool clear = them.y - _home.y > a.maxHeight;  // jumped high enough to be above it
                if (near && !clear) Strike(new Vector3(them.x - facing * 0.45f, _home.y + a.impactHeight, 0f));
                return;
            }
            EnemySpecialFx.Spawn(origin, facing, a.effectSpeed, a.effectRange, target,
                body != null ? body.sharedMaterial : null, a.effectColor, at => Strike(at));
        }

        /// <summary>One hit of the attack: lands if the player is in front, in reach and not above it.</summary>
        private void LandHit(EnemyAttack a)
        {
            if (target == null) return;
            float facing = _attackFacingRight ? 1f : -1f;
            var me = transform.position;
            var them = target.Position;
            float ahead = (them.x - me.x) * facing;
            if (ahead < -0.3f || ahead > a.reach || them.y - _home.y > a.maxHeight) return;
            var result = target.ReceiveHit(a.damage * _brain.damage, facing);
            if (result == HitResult.Hit)
            {
                _lastAttackLanded = true;
                bool heavy = a.damage >= 8f;
                HitStop.Trigger(heavy ? 0.09f : 0.055f);
                ImpactFx.Spawn(them + new Vector3(-facing * 0.45f, a.impactHeight, 0f), facing, heavy);
            }
        }

        /// <summary>The KO fall: holds its first (standing) frame until he has landed, then plays once and holds the last.</summary>
        private Sprite DeathFrame(float dt)
        {
            if (_grounded && _lift <= 0f) _deathFrame += _deathFps * dt;
            return _death[Mathf.Clamp((int)_deathFrame, 0, _death.Length - 1)];
        }

        /// <summary><paramref name="hitDirection"/>: the way the knockout blow pushed (+1 right): he turns to face it
        /// and falls back, away from it.</summary>
        private void StartDeath(float hitDirection)
        {
            _deathFrame = 0f;
            if (hitDirection != 0f) _facingRight = hitDirection < 0f;
            _tilt = 0f;                                 // the fall has its own recoil
            _tiltVelocity = 0f;
            _glitch = 0f;
            var cam = Camera.main;
            if (cam != null && cam.orthographic && _bodyScale.x > 0f)
            {
                float halfWidth = cam.orthographicSize * cam.aspect;
                var bounds = _death[_death.Length - 1].bounds;             // relative to the feet (the pivot)
                float behind = -bounds.min.x * _bodyScale.x + 0.3f, ahead = bounds.max.x * _bodyScale.x + 0.3f;
                float left = cam.transform.position.x - halfWidth, right = cam.transform.position.x + halfWidth;
                _deathMinX = _facingRight ? left + behind : left + ahead;
                _deathMaxX = _facingRight ? right - ahead : right - behind;
            }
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

        /// <summary>Health ran out (the campaign counts this as the enemy beaten).</summary>
        public event System.Action KnockedOut;

        public HitResult ReceiveHit(float damage, float direction)
        {
            if (_state == State.Resetting) return HitResult.Ignored;
            if (_sky == Sky.Rise || _sky == Sky.Aim || _sky == Sky.Return) return HitResult.Ignored;   // up off the screen
            if (_sky == Sky.Windup) { _sky = Sky.None; _crouchFrame = 0f; }   // caught in the crouch: the strike is off
            // Guarding: faces the blow, and blocks most of what lands (reduced damage, no reel).
            if (_moves != null && _guardTimer > 0f && _attack == null && _facingRight == (direction < 0f) && Random.value < 0.7f)
            {
                _health -= damage * 0.1f;
                _flash = 0.04f;
                _guardTimer = Mathf.Max(_guardTimer, 0.3f);
                _shoveVelocity += Mathf.Sign(direction) * 1.5f;
                if (hud != null) hud.Popup("BLOCK", HeadPosition(), new Color(0.6f, 0.8f, 1f), 30);
                if (_health <= 0f) _health = 1f;
                return HitResult.Blocked;
            }
            _guardTimer = 0f;
            _health -= damage;
            _flash = 0.08f;
            if (_moves != null)
            {
                // Rocked by the hit: stops what it was doing (a normal attack too; the special keeps going) and
                // reels for its difficulty's hit stun (Easy only), which every further hit of a combo starts again.
                // Then it thinks again at once.
                bool armored = _attack != null && _attack == _moves.special;
                if (!armored)
                {
                    _attack = null;
                    _followUp = null;
                    _stun = _brain.hitStun;
                }
                _input = 0f; _crouchHeld = false;
                _vx = 0f;
                _plan = Plan.Wait;
                _thinkTimer = 0f;
            }
            if (hud != null) hud.Popup(Mathf.RoundToInt(damage).ToString(), HeadPosition(), Color.white, 36);
            if (_health <= 0f)
            {
                _health = 0f;
                _state = State.Resetting;
                _timer = 1.5f;
                if (_solid && Has(_death)) StartDeath(direction);
                if (hud != null) hud.Popup("K.O.", HeadPosition() + Vector3.up * 0.6f, new Color(1f, 0.3f, 0.8f), 56);
                if (koSound != null) RogueProtocol.Audio.UiAudio.Play(koSound, 0.8f);
                KnockedOut?.Invoke();
            }
            return HitResult.Hit;
        }

        public Vector3 HeadPosition() => transform.position + Vector3.up * 4.4f;
    }

    /// <summary>
    /// A campaign enemy's moveset (facing right), for <see cref="TrainingDummy.BecomeEnemy"/>: made by
    /// Tools/grunt_enemy_frames.py + make_grunt_enemy_frames.py (rates and speeds from its Enemy.json).
    /// </summary>
    [System.Serializable]
    public class EnemyMoves
    {
        public Sprite[] run, jump, crouch, crouchWalk;
        public float runFps = 48f, crouchWalkFps = 48f, crouchFps = 120f;
        [Tooltip("Arena units per second, matching the run frames' stride.")]
        public float runSpeed = 8f;
        public float crouchWalkSpeed = 2.4f;

        [Header("Attacks (optional)")]
        public EnemyAttack jab, elbow, kick;
        [Header("Extra attacks (VOID CAESAR; optional)")]
        [Tooltip("Close-range: uppercut, heavy forward punch, crouching low kick. Scissor Kick: a flipping kick with its own range (useRange).")]
        public EnemyAttack uppercut, heavy, crouchKick, scissor;
        [Tooltip("Jab, elbow and kick chain into each other (a 3-hit string) when the first lands.")]
        public bool chain;
        [Tooltip("His guard: raises into frame guardHold and holds there while he blocks some hits.")]
        public Sprite[] guard;
        public int guardHold = 10;
        public float guardFps = 60f;
        [Tooltip("The special: telegraphed, carries him forward (travel), keeps going when hit.")]
        public EnemyAttack special;

        [Header("Sky strike (ELECTRO): replaces the special")]
        [Tooltip("Leaps off the screen and hurls a ball of lightning at where the player stood.")]
        public bool skyStrike;
        public float skyStrikeDamage = 18f;
        [Tooltip("Half-width of the blast on the floor (arena units).")]
        public float skyStrikeRadius = 2.4f;
        [Tooltip("Seconds from the target ring appearing to the ball coming down: the player's time to react.")]
        public float skyStrikeWarning = 0.5f;

        public bool Usable => run != null && run.Length > 0;
    }

    /// <summary>One of a campaign enemy's attacks (frames facing right; hit frames from its attacks.json).</summary>
    [System.Serializable]
    public class EnemyAttack
    {
        public Sprite[] frames;
        public float fps = 60f;
        [Tooltip("Frames where a hit lands (one per hit).")]
        public int[] hits;
        public float damage = 6f;
        [Tooltip("How far in front of him a hit reaches (arena units).")]
        public float reach = 2.5f;
        [Tooltip("A player standing this high above the floor (jumping) is missed.")]
        public float maxHeight = 2.6f;
        [Tooltip("Height of the hit spark on the player.")]
        public float impactHeight = 3.5f;
        [Tooltip("Frames he is carried forward over, and how far (arena units). 0: stays put. For a special, " +
                 "travelFrames.x also ends its telegraph (the orange glow).")]
        public Vector2Int travelFrames;
        public float travel;
        [Tooltip("Optional: how far forward he is at each frame (arena units), following the animation's own path. Set: " +
                 "used instead of travel (SERGEANT's leap).")]
        public float[] travelCurve;

        /// <summary>What a special does at its hit frames instead of a close-range hit.</summary>
        public enum Effect { None, Projectile, Slam }

        [Header("Special: launched effect (optional)")]
        [Tooltip("None: the hit lands up close (GRUNT's Hurricane Kick). Projectile: CORPORAL's bolt (EnemySpecialFx). " +
                 "Slam: SERGEANT's landing: hits within effectRange of the slam point.")]
        public Effect effect;
        [Tooltip("Where it happens: the gun's muzzle, or the slam point (arena units from his feet, facing right).")]
        public Vector2 effectOrigin;
        [Tooltip("Projectile: arena units per second, and how far it goes. Slam: effectRange is the radius it hits in.")]
        public float effectSpeed = 22f;
        public float effectRange = 12f;
        public Color effectColor = new Color(0.35f, 0.85f, 1f);
        [Tooltip("How far from the player he uses this special (min, max). Unset: 2.5 to 7.")]
        public Vector2 useRange;
        [Tooltip("Shown over him when he starts it. Empty: HURRICANE KICK!")]
        public string callout;

        [Header("Special: aura (optional)")]
        [Tooltip("A glowing halo and afterimages around him through the charge, and this colour as the wind-up glow " +
                 "(VOID CAESAR's Psycho Crusher).")]
        public bool aura;
        public Color auraColor = new Color(0.7f, 0.25f, 1f, 1f);

        public bool Usable => frames != null && frames.Length > 0;
    }
}
