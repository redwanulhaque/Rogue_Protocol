using RogueProtocol.Core;
using UnityEngine;

namespace RogueProtocol.Gameplay
{
    /// <summary>
    /// Training mode is played with the fighter picked on character select. The arena holds one kit per playable
    /// fighter (the fighter, their hologram test dummy and their special), all switched off; this switches on the
    /// picked fighter's kit and puts their name, unit, colour and special on the HUD. Play started on the arena scene
    /// directly (no pick) uses the first kit.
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
            [Tooltip("Everything for this fighter in the arena; saved switched off.")]
            public GameObject root;
        }

        [SerializeField] private Kit[] kits;
        [SerializeField] private TrainingHud hud;

        public Kit Active { get; private set; }

        private void Awake()
        {
            if (kits == null || kits.Length == 0) return;
            Kit pick = null;
            foreach (var kit in kits)
                if (kit.root != null && kit.fighterIndex == GameSession.FighterIndex) { pick = kit; break; }
            if (pick == null && !string.IsNullOrEmpty(GameSession.FighterName))
                foreach (var kit in kits)
                    if (kit.root != null && kit.fighterName == GameSession.FighterName) { pick = kit; break; }
            if (pick == null)
            {
                foreach (var kit in kits)
                    if (kit.root != null) { pick = kit; break; }
                if (GameSession.FighterIndex >= 0)
                    Debug.LogWarning($"No training kit for {GameSession.FighterName}; using {pick?.fighterName}.");
            }

            foreach (var kit in kits)
                if (kit.root != null) kit.root.SetActive(kit == pick);
            Active = pick;
            if (pick != null && hud != null) hud.SetIdentity(pick.fighterName, pick.unitTag, pick.accent, pick.specialName);
        }
    }
}
