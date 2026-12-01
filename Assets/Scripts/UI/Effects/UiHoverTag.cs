using UnityEngine;
using UnityEngine.EventSystems;

namespace RogueProtocol.UI.Effects
{
    /// <summary>
    /// Shows a label (e.g. a fighter's name) while the pointer is over this element: it fades in, rising a little,
    /// with a short hologram flicker, and fades out when the pointer leaves. Put it on the hover area (a Button or
    /// Image); <see cref="label"/> is a CanvasGroup elsewhere (kept hidden otherwise). Unscaled time.
    /// </summary>
    public class UiHoverTag : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        [SerializeField] private CanvasGroup label;
        [SerializeField] private float fadeSeconds = 0.15f;
        [Tooltip("How far (canvas units) the label rises as it appears.")]
        [SerializeField] private float rise = 14f;

        private bool _over;
        private float _shown;            // 0 hidden .. 1 shown
        private Vector2 _home;
        private RectTransform _rect;

        public void Configure(CanvasGroup labelGroup) => label = labelGroup;

        private void Awake()
        {
            if (label == null) return;
            _rect = label.transform as RectTransform;
            if (_rect != null) _home = _rect.anchoredPosition;
            label.alpha = 0f;
            label.blocksRaycasts = label.interactable = false;
        }

        private void OnDisable()
        {
            _over = false;
            _shown = 0f;
            if (label != null) label.alpha = 0f;
        }

        public void OnPointerEnter(PointerEventData eventData) => _over = true;
        public void OnPointerExit(PointerEventData eventData) => _over = false;

        private void Update()
        {
            if (label == null) return;
            float target = _over ? 1f : 0f;
            if (Mathf.Approximately(_shown, target)) return;
            _shown = Mathf.MoveTowards(_shown, target, Time.unscaledDeltaTime / Mathf.Max(0.01f, fadeSeconds));
            float e = 1f - (1f - _shown) * (1f - _shown);
            // Flickers like a hologram while it comes in.
            bool flicker = _over && _shown < 0.9f && Random.value < 0.3f;
            label.alpha = flicker ? e * 0.35f : e;
            if (_rect != null) _rect.anchoredPosition = _home + new Vector2(0f, -rise * (1f - e));
        }
    }
}
