using UnityEngine;

namespace RogueProtocol.Gameplay
{
    /// <summary>
    /// SOUL's special (key L): Soul Rush. He sinks into a short wind-up (a green glow gathers at his chest), then dashes
    /// straight ahead, leaving green afterimages and a streak along the floor. The hit lands as he reaches the target,
    /// and he carries on through, landing on the far side and turning to face them. A target further than the dash's
    /// reach is missed (he still dashes). He can't be hit mid-dash: he is passing through.
    /// Modelled on PistonStrike / PistolShot: TrainingFighter calls <see cref="Fire"/>, moves him at
    /// <see cref="Velocity"/> while <see cref="Dashing"/> (ignoring the usual spacing between fighters), waits while
    /// <see cref="Busy"/>, turns him round when <see cref="TakeTurnAround"/> says so, and <see cref="Cancel"/>s it when
    /// he is hit. His own pose comes from the special's frames; this times the dash and draws its effects.
    /// Runs on scaled time, so it freezes with hit-stop.
    /// </summary>
    public class SoulRush : MonoBehaviour
    {
        [Header("Art")]
        [Tooltip("The fighter's body: copied into the afterimages.")]
        [SerializeField] private SpriteRenderer body;
        [Tooltip("Plain white square, stretched into the streak.")]
        [SerializeField] private Sprite square;
        [SerializeField] private Sprite glow;
        [SerializeField] private Material material;
        [SerializeField] private int sortingOrder = 9;

        [Header("Dash")]
        [Tooltip("Crouched wind-up before he launches. Match it to the special pose.")]
        [SerializeField] private float windupSeconds = 0.14f;
        [SerializeField] private float dashSpeed = 26f;
        [Tooltip("Furthest he dashes when nobody is in the way.")]
        [SerializeField] private float dashDistance = 6f;
        [Tooltip("How far past the target he ends up.")]
        [SerializeField] private float passDistance = 1.5f;
        [Tooltip("The hit lands when the gap to the target closes to this.")]
        [SerializeField] private float hitGap = 0.6f;
        [Tooltip("Skid to a stop on the far side before he can act again.")]
        [SerializeField] private float recoverSeconds = 0.18f;

        [Header("Look")]
        [SerializeField] private Color energy = new Color(0.4f, 1f, 0.72f, 1f);
        [Tooltip("Height of his chest above the feet (the wind-up glow).")]
        [SerializeField] private float chestHeight = 2.4f;
        [SerializeField] private float afterimageEvery = 0.018f;
        [SerializeField] private float afterimageSeconds = 0.24f;
        [SerializeField] private float streakSeconds = 0.3f;

        [Header("Sound")]
        [SerializeField] private AudioClip chargeSound;
        [SerializeField] private AudioClip dashSound;

        private enum Phase { Idle, Windup, Dash, Recover }

        public bool Busy => _phase != Phase.Idle;
        public bool Dashing => _phase == Phase.Dash;
        /// <summary>Horizontal speed to move him at this frame (0 unless dashing).</summary>
        public float Velocity => Dashing ? _facing * dashSpeed : 0f;
        /// <summary>Furthest ahead of his feet the dash can land its hit.</summary>
        public float Reach => dashDistance + hitGap;

        private Phase _phase;
        private float _t, _facing = 1f, _travel, _travelled, _lastX, _afterimageTimer;
        private bool _tried, _turnAround, _targetInReach;
        private System.Func<bool> _onReach;
        private System.Func<float> _gap;

        private SpriteRenderer _chargeGlow, _streak, _streakCore;
        private float _streakLife, _streakFrom, _streakTo, _streakY;

        private void Awake()
        {
            _chargeGlow = MakeRenderer("ChargeGlow", glow, sortingOrder + 3);
            _streak = MakeRenderer("Streak", square, sortingOrder);
            _streakCore = MakeRenderer("StreakCore", square, sortingOrder + 1);
            HideAll();
        }

        private SpriteRenderer MakeRenderer(string objectName, Sprite sprite, int order)
        {
            var go = new GameObject(objectName);
            go.transform.SetParent(null, false);           // world space: the streak stays where he dashed
            var r = go.AddComponent<SpriteRenderer>();
            r.sprite = sprite;
            r.sortingOrder = order;
            if (material != null) r.sharedMaterial = material;
            r.enabled = false;
            return r;
        }

        private void OnDestroy()
        {
            foreach (var r in new[] { _chargeGlow, _streak, _streakCore })
                if (r != null) Destroy(r.gameObject);
        }

        /// <param name="facingRight">The way he dashes.</param>
        /// <param name="onReach">Lands the hit (called once, as he reaches or passes a target that was within the dash's
        /// reach when it launched; the caller only checks they are level); true if it connected.</param>
        /// <param name="gapAhead">How far ahead of his feet the target is along the dash (negative once he is past
        /// them), or infinity if there is none.</param>
        public void Fire(bool facingRight, System.Func<bool> onReach, System.Func<float> gapAhead)
        {
            _facing = facingRight ? 1f : -1f;
            _onReach = onReach;
            _gap = gapAhead;
            _phase = Phase.Windup;
            _t = 0f;
            _tried = false;
            _turnAround = false;
            Sfx(chargeSound, 0.6f);
        }

        public void Cancel()
        {
            _phase = Phase.Idle;
            _turnAround = false;
            if (_chargeGlow != null) _chargeGlow.enabled = false;
        }

        /// <summary>True once, when the dash has carried him past the target: turn him round to face them.</summary>
        public bool TakeTurnAround()
        {
            if (!_turnAround) return false;
            _turnAround = false;
            return true;
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            UpdateStreak(dt);
            switch (_phase)
            {
                case Phase.Windup:
                    _t += dt;
                    float k = Mathf.Clamp01(_t / Mathf.Max(0.01f, windupSeconds));
                    ShowGlow(Vector3.one * Mathf.Lerp(0.6f, 2.2f, k), Fade(energy, 0.35f + 0.55f * k));
                    if (_t >= windupSeconds) StartDash();
                    break;
                case Phase.Dash:
                    // Distance actually covered (an arena wall can stop him short).
                    float x = transform.position.x;
                    float step = Mathf.Abs(x - _lastX);
                    _travelled += step;
                    _lastX = x;
                    _streakTo = x;
                    _afterimageTimer -= dt;
                    if (_afterimageTimer <= 0f && body != null)
                    {
                        _afterimageTimer = afterimageEvery;
                        Afterimage.Spawn(body, Fade(energy, 0.55f), afterimageSeconds);
                    }
                    ShowGlow(Vector3.one * 1.4f, Fade(energy, 0.5f));
                    // Reaching the target, or already past it: a fast dash can cross it between two frames.
                    if (!_tried && _targetInReach && _gap() <= hitGap)
                    {
                        _tried = true;
                        _onReach?.Invoke();
                    }
                    _t += dt;
                    // Stopped short by an arena wall: he covered far less than this frame's time allowed. (Hit-stop
                    // freezes time too, so judge by the time that passed, not by the distance alone.)
                    bool stalled = _t > 0.05f && dt > 0.002f && step < dashSpeed * dt * 0.2f;
                    if (_travelled >= _travel || stalled || _t > _travel / dashSpeed + 0.25f) EndDash();
                    break;
                case Phase.Recover:
                    _t += dt;
                    _chargeGlow.enabled = false;
                    if (_t >= recoverSeconds) _phase = Phase.Idle;
                    break;
            }
        }

        private void StartDash()
        {
            _phase = Phase.Dash;
            _t = 0f;
            _travelled = 0f;
            _lastX = transform.position.x;
            _afterimageTimer = 0f;
            // Dash through the target and out the far side if it is within reach; otherwise the full distance.
            float gap = _gap();
            _targetInReach = !float.IsInfinity(gap) && gap > -0.2f && gap <= dashDistance;
            _travel = _targetInReach ? Mathf.Max(0f, gap) + passDistance : dashDistance;
            _streakFrom = _streakTo = transform.position.x;
            _streakY = transform.position.y + 0.12f;
            _streakLife = streakSeconds;
            Sfx(dashSound, 0.8f);
        }

        private void EndDash()
        {
            // Out the far side: face back toward the target.
            _turnAround = _gap() < 0f;
            _phase = Phase.Recover;
            _t = 0f;
            _streakLife = streakSeconds;
        }

        private void ShowGlow(Vector3 size, Color color)
        {
            _chargeGlow.enabled = true;
            _chargeGlow.transform.position = transform.position + new Vector3(0.25f * _facing, chestHeight, 0f);
            _chargeGlow.transform.localScale = size;
            _chargeGlow.color = color;
        }

        private void UpdateStreak(float dt)
        {
            if (_streakLife <= 0f)
            {
                _streak.enabled = _streakCore.enabled = false;
                return;
            }
            if (_phase != Phase.Dash) _streakLife -= dt;
            float a = Mathf.Clamp01(_streakLife / streakSeconds);
            float length = Mathf.Abs(_streakTo - _streakFrom);
            if (length < 0.05f) { _streak.enabled = _streakCore.enabled = false; return; }
            var mid = new Vector3((_streakFrom + _streakTo) * 0.5f, _streakY, 0f);
            Stretch(_streak, mid, length, 0.5f * a + 0.05f, Fade(energy, 0.35f * a));
            Stretch(_streakCore, mid, length, 0.12f * a + 0.02f, Fade(Color.Lerp(energy, Color.white, 0.6f), 0.8f * a));
        }

        private static void Stretch(SpriteRenderer r, Vector3 mid, float length, float height, Color color)
        {
            r.enabled = true;
            r.transform.position = mid;
            var size = r.sprite != null ? (Vector2)r.sprite.bounds.size : Vector2.one;
            r.transform.localScale = new Vector3(length / Mathf.Max(0.0001f, size.x), height / Mathf.Max(0.0001f, size.y), 1f);
            r.color = color;
        }

        private void HideAll()
        {
            _chargeGlow.enabled = _streak.enabled = _streakCore.enabled = false;
        }

        private static Color Fade(Color c, float alpha) => new Color(c.r, c.g, c.b, c.a * alpha);

        private static void Sfx(AudioClip clip, float volume)
        {
            if (clip != null) RogueProtocol.Audio.UiAudio.Play(clip, volume, Random.Range(0.95f, 1.05f));
        }

        private void OnDisable() => Cancel();
    }
}
