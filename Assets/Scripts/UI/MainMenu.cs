using RogueProtocol.Core;
using RogueProtocol.UI.Effects;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace RogueProtocol.UI
{
    /// <summary>Scene 2: choose Campaign, Multiplayer or Training. Escape goes back.</summary>
    public class MainMenu : MonoBehaviour
    {
        [SerializeField] private Button campaignButton;
        [SerializeField] private Button multiplayerButton;
        [SerializeField] private Button trainingButton;
        [SerializeField] private Button backButton;

        [Header("Transition to character select (Training: camera feed cuts out; Campaign: hologram dissolve)")]
        [SerializeField] private Font transitionFont;
        [SerializeField] private CameraFeedTransition.Sounds transitionSounds = new CameraFeedTransition.Sounds();

        private void Awake()
        {
            campaignButton.onClick.AddListener(() => Choose(GameType.Campaign));
            multiplayerButton.onClick.AddListener(OnMultiplayer);
            if (trainingButton != null) trainingButton.onClick.AddListener(() => Choose(GameType.Training));
            backButton.onClick.AddListener(GoBack);

            // The multiplayer flow isn't designed yet.
            multiplayerButton.interactable = false;
        }

        private void Update()
        {
            if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame) GoBack();
        }

        private void Choose(GameType type)
        {
            if (CameraFeedTransition.Busy || HologramTransition.Busy) return;
            GameSession.GameType = type;
            // Campaign: the menu dissolves into a hologram and uploads into the lobby. Training: the camera feed cuts out.
            if (type == GameType.Campaign)
                HologramTransition.LoadScene(SceneNames.CharacterSelect, "LOCKER ROOM", transitionFont, transitionSounds);
            else
                CameraFeedTransition.LoadScene(SceneNames.CharacterSelect, "CAM 03  //  LOCKER ROOM", transitionFont,
                    transitionSounds);
        }

        private void OnMultiplayer()
        {
            GameSession.GameType = GameType.Multiplayer;
            Debug.Log("Multiplayer flow not implemented yet.");
        }

        private static void GoBack() => SceneLoader.Load(SceneNames.Intro);
    }
}
