using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace RogueProtocol.Audio
{
    /// <summary>
    /// Hover/select and click sounds for a menu button. Hover plays on mouse-over and on
    /// keyboard/gamepad selection (but not twice when a click also selects the button).
    /// </summary>
    [RequireComponent(typeof(Selectable))]
    public class UiSound : MonoBehaviour, IPointerEnterHandler, ISelectHandler
    {
        [SerializeField] private AudioClip hover;
        [SerializeField] private AudioClip click;
        [Range(0f, 1f)] [SerializeField] private float hoverVolume = 0.35f;
        [Range(0f, 1f)] [SerializeField] private float clickVolume = 0.6f;

        private Selectable _selectable;
        private float _lastHover = -1f;

        public AudioClip HoverClip => hover;
        public AudioClip ClickClip => click;

        public void Configure(AudioClip hoverClip, AudioClip clickClip)
        {
            hover = hoverClip;
            click = clickClip;
        }

        private void Awake()
        {
            _selectable = GetComponent<Selectable>();
            if (_selectable is Button button) button.onClick.AddListener(PlayClick);
        }

        public void OnPointerEnter(PointerEventData eventData) => PlayHover();

        public void OnSelect(BaseEventData eventData)
        {
            // A mouse click selects the button too; that case is covered by the click sound.
            if (eventData is PointerEventData) return;
            PlayHover();
        }

        private void PlayHover()
        {
            if (!_selectable.IsInteractable()) return;
            if (Time.unscaledTime - _lastHover < 0.08f) return;
            _lastHover = Time.unscaledTime;
            UiAudio.Play(hover, hoverVolume, Random.Range(0.97f, 1.03f));
        }

        private void PlayClick() => UiAudio.Play(click, clickVolume);
    }
}
