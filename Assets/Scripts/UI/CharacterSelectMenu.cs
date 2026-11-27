using System;
using RogueProtocol.Core;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace RogueProtocol.UI
{
    /// <summary>
    /// Scene 3: four fighters, each sitting on a bench in the locker-room artwork.
    /// Click a fighter to pick them, then DEPLOY to continue.
    /// Edit names, colors and portraits on this component in the Inspector.
    /// </summary>
    public class CharacterSelectMenu : MonoBehaviour
    {
        [Serializable]
        public class FighterSlot
        {
            public string fighterName;
            public Color accent = Color.white;
            [Tooltip("Seated character art shown on the bench. Leave empty until the art exists.")]
            public Sprite portrait;

            [Header("Scene references")]
            public Button button;
            public Image portraitImage;
            [Tooltip("Optional: shown in the fighter's colour while selected.")]
            public Image selectionHighlight;
            [Tooltip("Off: the highlight still switches on and off (animations listen to it) but stays invisible.")]
            public bool showHighlight = true;
            [Tooltip("Has a training kit (arena frames). DEPLOY stays locked for fighters that don't yet.")]
            public bool playable = true;
            [Tooltip("Optional: shows the fighter's name.")]
            public Text nameLabel;
        }

        [SerializeField] private FighterSlot[] slots;
        [SerializeField] private Button startButton;
        [SerializeField] private Button backButton;
        [Tooltip("Full-screen invisible button behind the fighters: clicking empty space clears the pick.")]
        [SerializeField] private Button deselectArea;
        [Tooltip("Shown over the start (DEPLOY) button while no fighter is picked.")]
        [SerializeField] private Graphic startLockedOverlay;

        [Header("Transition to the difficulty screen (target lock on the picked fighter)")]
        [SerializeField] private Font transitionFont;
        [Tooltip("glitch: brackets lock on; powerOff: the FIGHTER LOCKED stamp; powerOn: the difficulty screen opening.")]
        [SerializeField] private UI.Effects.CameraFeedTransition.Sounds transitionSounds = new UI.Effects.CameraFeedTransition.Sounds();

        private int _selected = -1;

        private void Awake()
        {
            if (slots == null || slots.Length == 0 || startButton == null || backButton == null)
            {
                Debug.LogError("Character select scene is out of date. Stop Play mode and run " +
                               "Rogue Protocol > Regenerate Single Scene > 03 Character Select.", this);
                enabled = false;
                return;
            }

            for (int i = 0; i < slots.Length; i++)
            {
                var slot = slots[i];
                int index = i;

                if (slot.nameLabel != null) slot.nameLabel.text = slot.fighterName;
                slot.portraitImage.sprite = slot.portrait;
                slot.portraitImage.enabled = slot.portrait != null;
                slot.portraitImage.preserveAspect = true;
                slot.button.onClick.AddListener(() => SelectSlot(index));
            }

            if (deselectArea != null) deselectArea.onClick.AddListener(() => SelectSlot(-1));
            startButton.onClick.AddListener(StartGame);
            backButton.onClick.AddListener(GoBack);

            SelectSlot(GameSession.FighterIndex); // re-select previous pick, if any
        }

        private void Update()
        {
            var keyboard = Keyboard.current;
            if (keyboard != null && keyboard.escapeKey.wasPressedThisFrame) GoBack();
        }

        private void SelectSlot(int index)
        {
            _selected = (index >= 0 && index < slots.Length) ? index : -1;

            for (int i = 0; i < slots.Length; i++)
            {
                var slot = slots[i];
                bool on = i == _selected;
                if (slot.selectionHighlight != null)
                {
                    slot.selectionHighlight.enabled = on;
                    slot.selectionHighlight.color = new Color(slot.accent.r, slot.accent.g, slot.accent.b,
                                                              slot.showHighlight ? 0.35f : 0f);
                }
                if (slot.nameLabel != null) slot.nameLabel.color = on ? slot.accent : Color.white;            }

            bool ready = _selected >= 0 && slots[_selected].playable;
            startButton.interactable = ready;
            if (startLockedOverlay != null) startLockedOverlay.enabled = !ready;
        }

        private void StartGame()
        {
            if (_selected < 0 || !slots[_selected].playable || UI.Effects.TargetLockTransition.Busy) return;
            GameSession.FighterIndex = _selected;
            GameSession.FighterName = slots[_selected].fighterName;
            // Only Campaign and Multiplayer have a difficulty to pick. Training goes straight into the arena, and so
            // does Play started on this scene directly (no game type chosen), which is the training arena for now.
            bool pickDifficulty = GameSession.GameType == GameType.Campaign || GameSession.GameType == GameType.Multiplayer;
            if (pickDifficulty)
                UI.Effects.TargetLockTransition.LoadScene(SceneNames.ModeSelect, slots[_selected].portraitImage.rectTransform,
                    slots[_selected].fighterName, transitionFont, transitionSounds);
            else
                SceneLoader.Load(SceneNames.Gameplay);
        }

        private void GoBack() => SceneLoader.Load(SceneNames.MainMenu);
    }
}
