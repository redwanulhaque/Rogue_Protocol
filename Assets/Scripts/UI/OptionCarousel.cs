using UnityEngine;
using UnityEngine.UI;

namespace RogueProtocol.UI
{
    /// <summary>
    /// Shared base for "pick one from a list" screens: previous / next arrows,
    /// a label, Confirm and Back. Subclasses decide what happens on confirm/back.
    /// </summary>
    public abstract class OptionCarousel : MonoBehaviour
    {
        [SerializeField] protected string[] options;
        [SerializeField] private Text optionLabel;
        [SerializeField] private Button previousButton;
        [SerializeField] private Button nextButton;
        [SerializeField] private Button confirmButton;
        [SerializeField] private Button backButton;

        protected int Index { get; private set; }
        protected string Current => options[Index];

        protected virtual int StartIndex => 0;

        private void Awake()
        {
            previousButton.onClick.AddListener(() => Step(-1));
            nextButton.onClick.AddListener(() => Step(1));
            confirmButton.onClick.AddListener(OnConfirm);
            backButton.onClick.AddListener(OnBack);

            Index = Mathf.Clamp(StartIndex, 0, Mathf.Max(0, options.Length - 1));
            Refresh();
        }

        private void Step(int direction)
        {
            if (options.Length == 0) return;
            Index = (Index + direction + options.Length) % options.Length;
            Refresh();
        }

        private void Refresh()
        {
            optionLabel.text = options.Length > 0 ? options[Index] : "-";
            confirmButton.interactable = options.Length > 0;
        }

        protected abstract void OnConfirm();
        protected abstract void OnBack();
    }
}
