using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace RogueProtocol.UI
{
    /// <summary>
    /// Shared base for "pick one from a list" screens: previous / next arrows,
    /// a label, Confirm and Back. Subclasses decide what happens on confirm/back.
    /// Keys: A / D or the arrow keys change the option, Enter confirms, Escape goes back.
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
        protected Text OptionLabel => optionLabel;

        protected virtual int StartIndex => 0;

        protected virtual void Awake()
        {
            previousButton.onClick.AddListener(() => Step(-1));
            nextButton.onClick.AddListener(() => Step(1));
            confirmButton.onClick.AddListener(OnConfirm);
            backButton.onClick.AddListener(OnBack);

            Index = Mathf.Clamp(StartIndex, 0, Mathf.Max(0, options.Length - 1));
            Refresh(0);
        }

        protected virtual void Update()
        {
            var k = Keyboard.current;
            if (k == null) return;
            if (k.aKey.wasPressedThisFrame || k.leftArrowKey.wasPressedThisFrame) StepByKey(-1);
            else if (k.dKey.wasPressedThisFrame || k.rightArrowKey.wasPressedThisFrame) StepByKey(1);
            else if ((k.enterKey.wasPressedThisFrame || k.numpadEnterKey.wasPressedThisFrame) && confirmButton.interactable)
                OnConfirm();
            else if (k.escapeKey.wasPressedThisFrame) OnBack();
        }

        private void StepByKey(int direction)
        {
            Step(direction);
            OnKeyStep(direction);
        }

        private void Step(int direction)
        {
            if (options.Length == 0) return;
            Index = (Index + direction + options.Length) % options.Length;
            Refresh(direction);
        }

        private void Refresh(int direction)
        {
            optionLabel.text = options.Length > 0 ? options[Index] : "-";
            confirmButton.interactable = options.Length > 0;
            OnChanged(direction);
        }

        /// <summary>The option changed (direction -1 / +1; 0 when the screen opens).</summary>
        protected virtual void OnChanged(int direction) { }

        /// <summary>The option was changed with the keyboard (buttons play their own click).</summary>
        protected virtual void OnKeyStep(int direction) { }

        protected abstract void OnConfirm();
        protected abstract void OnBack();
    }
}
