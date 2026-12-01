using System.Collections;
using System.Linq;
using RogueProtocol.Core;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace RogueProtocol.Gameplay
{
    /// <summary>
    /// Training mode is played with the fighter picked on character select. Each playable fighter's kit (the fighter,
    /// their hologram test dummy and their special) is its own small scene (Assets/Scenes/Kits/Kit_NAME), so only the
    /// picked fighter's art is loaded: this loads that kit next to the arena (in the background, while the arena's
    /// intro readout plays over black), connects it to the HUD, switches it on, and puts the fighter's name, unit and
    /// special on the HUD. Play started on the arena scene directly (no pick) uses the first kit.
    /// </summary>
    [DefaultExecutionOrder(-100)]
    public class TrainingSetup : MonoBehaviour
    {
        [System.Serializable]
        public class Kit
        {
            [Tooltip("The fighter's index on character select (GameSession.FighterIndex).")]
            public int fighterIndex;
            public string fighterName;
            public string unitTag = "// UNIT 01";
            [Tooltip("The HUD's player colour (name, health bar). The same for every fighter: set by the scene generator.")]
            public Color accent = new Color(1f, 0.25f, 0.32f);
            [Tooltip("Shown on the HUD's special status line, e.g. LASER.")]
            public string specialName = "SPECIAL";
            [Tooltip("The kit's scene (in Build Settings), e.g. Kit_SENTRY. Its root object is saved switched off.")]
            public string sceneName;
        }

        [SerializeField] private Kit[] kits;
        [SerializeField] private TrainingHud hud;

        /// <summary>The picked fighter's kit (known from the start).</summary>
        public Kit Active { get; private set; }
        /// <summary>The loaded kit's root object (null until <see cref="Ready"/>).</summary>
        public GameObject Root { get; private set; }
        /// <summary>True once the kit is loaded, connected and switched on (or there is none).</summary>
        public bool Ready { get; private set; }

        private void Awake()
        {
            Active = Pick();
            if (Active != null && hud != null)
                hud.SetIdentity(Active.fighterName, Active.unitTag, Active.accent, Active.specialName);
            if (Active == null) Ready = true;
            else StartCoroutine(LoadKit(Active));
        }

        private Kit Pick()
        {
            if (kits == null || kits.Length == 0) return null;
            var usable = kits.Where(k => !string.IsNullOrEmpty(k.sceneName)).ToArray();
            var pick = usable.FirstOrDefault(k => k.fighterIndex == GameSession.FighterIndex)
                       ?? (string.IsNullOrEmpty(GameSession.FighterName) ? null
                           : usable.FirstOrDefault(k => k.fighterName == GameSession.FighterName));
            if (pick == null)
            {
                pick = usable.FirstOrDefault();
                if (GameSession.FighterIndex >= 0)
                    Debug.LogWarning($"No training kit for {GameSession.FighterName}; using {pick?.fighterName}.");
            }
            return pick;
        }

        private IEnumerator LoadKit(Kit kit)
        {
            var op = SceneManager.LoadSceneAsync(kit.sceneName, LoadSceneMode.Additive);
            if (op == null)
            {
                Debug.LogError($"Training kit scene '{kit.sceneName}' is missing from Build Settings: run " +
                               "Rogue Protocol > Generate Menu Scenes.");
                Ready = true;
                yield break;
            }
            Application.backgroundLoadingPriority = ThreadPriority.High;   // the intro readout covers the screen
            while (!op.isDone) yield return null;
            Application.backgroundLoadingPriority = ThreadPriority.Normal;

            var scene = SceneManager.GetSceneByName(kit.sceneName);
            Root = scene.GetRootGameObjects().FirstOrDefault(g => g.name.StartsWith("Kit_"));
            if (Root != null)
            {
                // The kit was saved switched off, so its scripts start only once they're connected to the arena.
                foreach (var fighter in Root.GetComponentsInChildren<TrainingFighter>(true)) fighter.SetHud(hud);
                foreach (var dummy in Root.GetComponentsInChildren<TrainingDummy>(true)) dummy.SetHud(hud);
                Root.SetActive(true);
            }
            else Debug.LogError($"Training kit scene '{kit.sceneName}' has no Kit_ root object.");
            Ready = true;
        }
    }
}
