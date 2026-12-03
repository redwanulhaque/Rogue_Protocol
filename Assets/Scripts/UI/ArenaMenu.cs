using RogueProtocol.Core;
using UnityEngine;
using UnityEngine.UI;

namespace RogueProtocol.UI
{
    /// <summary>Training arena: the MAIN MENU button (CAMPAIGN, back to the chain of command, in a campaign fight).</summary>
    public class ArenaMenu : MonoBehaviour
    {
        [SerializeField] private Button quitButton;

        private void Awake()
        {
            bool campaign = GameSession.GameType == GameType.Campaign;
            if (campaign)
            {
                var label = quitButton.GetComponentInChildren<Text>();
                if (label != null) label.text = "CAMPAIGN";
            }
            quitButton.onClick.AddListener(() => SceneLoader.Load(campaign ? SceneNames.Campaign : SceneNames.MainMenu));
        }
    }
}
