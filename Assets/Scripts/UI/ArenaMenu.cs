using RogueProtocol.Core;
using UnityEngine;
using UnityEngine.UI;

namespace RogueProtocol.UI
{
    /// <summary>Training arena: the MAIN MENU button.</summary>
    public class ArenaMenu : MonoBehaviour
    {
        [SerializeField] private Button quitButton;

        private void Awake()
        {
            quitButton.onClick.AddListener(() => SceneLoader.Load(SceneNames.MainMenu));
        }
    }
}
