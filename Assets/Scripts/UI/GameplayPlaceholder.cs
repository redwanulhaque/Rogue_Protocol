using RogueProtocol.Core;
using UnityEngine;
using UnityEngine.UI;

namespace RogueProtocol.UI
{
    /// <summary>
    /// Scene 5 stand-in: shows the choices made in the menus.
    /// Replace with the real fight setup later.
    /// </summary>
    public class GameplayPlaceholder : MonoBehaviour
    {
        [SerializeField] private Text infoLabel;
        [SerializeField] private Button quitButton;

        private void Awake()
        {
            infoLabel.text =
                $"Game type: {GameSession.GameType}\n" +
                $"Fighter: {Fallback(GameSession.FighterName)}\n" +
                $"Mode: {Fallback(GameSession.ModeName)}";
            quitButton.onClick.AddListener(() => SceneLoader.Load(SceneNames.MainMenu));
        }

        private static string Fallback(string s) => string.IsNullOrEmpty(s) ? "(none)" : s;
    }
}
