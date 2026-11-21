using UnityEngine;
using UnityEngine.UI;

namespace RogueProtocol.UI.Effects
{
    /// <summary>
    /// Brings a still character image to life on a menu: slow breathing and a gentle sway,
    /// both pivoting on the feet (bottom centre of the rect) so the character stays planted.
    /// While <see cref="readyWhenEnabled"/> is showing (e.g. the selection glow), the character
    /// flexes once and breathes faster, like a fighter getting ready.
    /// </summary>
    [RequireComponent(typeof(RectTransform))]
    public class UiIdleLife : MonoBehaviour
    {
        [Tooltip("While this graphic is enabled, the character switches to the ready breathing.")]
        [SerializeField] private Graphic readyWhenEnabled;

        [Header("Idle")]
        [SerializeField] private float breathSeconds = 3.6f;
        [Tooltip("How much taller the character gets at the top of a breath (0.012 = 1.2%).")]
        [SerializeField] private float breathHeight = 0.012f;
        [SerializeField] private float breathWidth = 0.006f;
        [SerializeField] private float swaySeconds = 6.5f;
        [SerializeField] private float swayDegrees = 0.6f;

        [Header("Ready (selected)")]
        [SerializeField] private float readyBreathSeconds = 1.6f;
        [SerializeField] private float readyBreathHeight = 0.018f;
        [Tooltip("Size of the one-off flex when the character is selected (0.04 = 4% bigger).")]
        [SerializeField] private float flexAmount = 0.04f;
        [SerializeField] private float flexSeconds = 0.4f;
        [Tooltip("Seconds to blend between idle and ready.")]
        [SerializeField] private float blendSeconds = 0.35f;
        [Tooltip("Optional: fade this effect out while these frames show the character up and animated.")]
        [SerializeField] private UiPoseFrames stillWhileUp;

        private RectTransform _rt;
        // Anchor-relative, not localPosition: the parent art can be resized at runtime (envelope fit to the
        // screen aspect), and a cached localPosition would pin the character to the old spot.
        private Vector2 _basePosition;
        private Quaternion _baseRotation;
        private Vector3 _baseScale;
        private float _breathPhase, _swayPhase, _ready, _flexTime = -1f, _amount = 1f;
        private bool _wasReady;

        private void Awake() => _rt = (RectTransform)transform;

        private void OnEnable()
        {
            _basePosition = _rt.anchoredPosition;
            _baseRotation = _rt.localRotation;
            _baseScale = _rt.localScale;
            // Start at a random point so several animated characters don't move in sync.
            _breathPhase = Random.value * Mathf.PI * 2f;
            _swayPhase = Random.value * Mathf.PI * 2f;
            _ready = 0f;
            _wasReady = false;
            _flexTime = -1f;
            _amount = 1f;
        }

        private void OnDisable()
        {
            _rt.anchoredPosition = _basePosition;
            _rt.localRotation = _baseRotation;
            _rt.localScale = _baseScale;
        }

        private void Update()
        {
            float dt = Time.unscaledDeltaTime;
            bool wantReady = readyWhenEnabled != null && readyWhenEnabled.enabled &&
                             readyWhenEnabled.gameObject.activeInHierarchy;
            if (wantReady && !_wasReady) _flexTime = 0f;
            _wasReady = wantReady;
            _ready = Mathf.MoveTowards(_ready, wantReady ? 1f : 0f, dt / Mathf.Max(0.01f, blendSeconds));

            // Breathing speeds up and deepens as the character gets ready.
            float period = Mathf.Lerp(breathSeconds, readyBreathSeconds, _ready);
            _breathPhase += dt * Mathf.PI * 2f / Mathf.Max(0.1f, period);
            _swayPhase += dt * Mathf.PI * 2f / Mathf.Max(0.1f, swaySeconds);
            float breath = 0.5f + 0.5f * Mathf.Sin(_breathPhase); // 0 = out, 1 = in
            float height = Mathf.Lerp(breathHeight, readyBreathHeight, _ready);

            // One quick flex on selection: grow, then ease back.
            float flex = 0f;
            if (_flexTime >= 0f)
            {
                _flexTime += dt;
                float t = _flexTime / Mathf.Max(0.05f, flexSeconds);
                if (t >= 1f) _flexTime = -1f;
                else flex = Mathf.Sin(t * Mathf.PI) * flexAmount;
            }

            // Fade out while the character's own animation is playing.
            bool up = stillWhileUp != null && stillWhileUp.IsUp;
            _amount = Mathf.MoveTowards(_amount, up ? 0f : 1f, dt / Mathf.Max(0.01f, blendSeconds));
            breath *= _amount;
            flex *= _amount;

            var scale = new Vector2(1f + breath * breathWidth + flex, 1f + breath * height + flex);
            float angle = Mathf.Sin(_swayPhase) * swayDegrees * (1f - 0.5f * _ready) * _amount;
            var rotation = Quaternion.Euler(0f, 0f, angle);

            // Keep the feet (bottom centre of the rect) fixed while scaling and rotating.
            var rect = _rt.rect;
            var feet = new Vector3(rect.center.x * _baseScale.x, rect.yMin * _baseScale.y, 0f);
            var moved = rotation * new Vector3(feet.x * scale.x, feet.y * scale.y, 0f);
            _rt.localScale = new Vector3(_baseScale.x * scale.x, _baseScale.y * scale.y, _baseScale.z);
            _rt.localRotation = _baseRotation * rotation;
            _rt.anchoredPosition = _basePosition + (Vector2)(_baseRotation * (feet - moved));
        }
    }
}
