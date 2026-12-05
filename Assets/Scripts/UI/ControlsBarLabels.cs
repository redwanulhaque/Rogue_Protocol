using RogueProtocol.Core;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace RogueProtocol.UI
{
    /// <summary>
    /// Keeps the training arena's controls bar (keycaps built by the scene generator as Key_A, Key_D, Key_W, Key_S,
    /// Key_J, Key_K, Key_L) showing the player's current keys from Settings. Attaches itself to any loaded
    /// scene that has the bar; no scene setup needed.
    /// </summary>
    public class ControlsBarLabels : MonoBehaviour
    {
        // Keycap name in the generated scene -> the action it shows.
        private static readonly (string cap, ControlAction action)[] Caps =
        {
            ("Key_A", ControlAction.Left), ("Key_D", ControlAction.Right), ("Key_W", ControlAction.Jump),
            ("Key_S", ControlAction.Crouch), ("Key_J", ControlAction.Block), ("Key_K", ControlAction.Attack),
            ("Key_L", ControlAction.Special),
        };

        private readonly Text[] _labels = new Text[Caps.Length];

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Hook()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded; // statics survive between Play sessions: no doubles
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            foreach (var root in scene.GetRootGameObjects())
            {
                var bar = FindDeep(root.transform, "Controls");
                if (bar != null && bar.Find("Key_K") != null && bar.GetComponent<ControlsBarLabels>() == null)
                    bar.gameObject.AddComponent<ControlsBarLabels>();
            }
        }

        private static Transform FindDeep(Transform t, string name)
        {
            if (t.name == name) return t;
            foreach (Transform child in t)
            {
                var found = FindDeep(child, name);
                if (found != null) return found;
            }
            return null;
        }

        private void Awake()
        {
            for (int i = 0; i < Caps.Length; i++)
            {
                var cap = transform.Find(Caps[i].cap);
                var text = cap != null ? cap.GetComponentInChildren<Text>(true) : null;
                if (text == null) continue;
                // Longer names (SPACE, LEFT) shrink to fit the keycap.
                text.resizeTextForBestFit = true;
                text.resizeTextMinSize = 10;
                text.resizeTextMaxSize = text.fontSize;
                text.horizontalOverflow = HorizontalWrapMode.Wrap;
                text.verticalOverflow = VerticalWrapMode.Truncate;
                _labels[i] = text;
            }
        }

        private void OnEnable()
        {
            ControlBindings.Changed += Refresh;
            Refresh();
        }

        private void OnDisable() => ControlBindings.Changed -= Refresh;

        private void Refresh()
        {
            for (int i = 0; i < Caps.Length; i++)
                if (_labels[i] != null) _labels[i].text = ControlBindings.KeyName(ControlBindings.KeyFor(Caps[i].action));
        }
    }
}
