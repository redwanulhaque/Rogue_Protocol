using RogueProtocol.Core;
using UnityEngine;
using UnityEngine.InputSystem;

namespace RogueProtocol.UI
{
    /// <summary>Scene 6: the campaign (blank for now). Escape returns to the difficulty screen.</summary>
    public class CampaignMenu : MonoBehaviour
    {
        private void Update()
        {
            if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
                SceneLoader.Load(SceneNames.ModeSelect);
        }
    }
}
