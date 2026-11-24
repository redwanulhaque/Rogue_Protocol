using RogueProtocol.Core;
using UnityEngine;
using UnityEngine.UI;

namespace RogueProtocol.UI
{
    /// <summary>
    /// Scene 5 stand-in: wires the MAIN MENU button. Replace with the real fight setup later.
    /// </summary>
    public class GameplayPlaceholder : MonoBehaviour
    {
        [SerializeField] private Button quitButton;

        private void Awake()
        {
            quitButton.onClick.AddListener(() => SceneLoader.Load(SceneNames.MainMenu));
        }
    }
}
