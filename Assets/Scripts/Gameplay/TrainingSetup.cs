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
    /// In the campaign it then loads the picked enemy's stage scene too (see <see cref="CampaignStage"/>).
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

        private GameObject _roomTone;       // the training room's hum: off in the campaign unless the stage has no sound
        private CampaignStage _stage;

        private void Awake()
        {
            if (GameSession.GameType == GameType.Campaign)
            {
                // Off from the start, or it would play while the stage loads.
                _roomTone = GameObject.Find("TrainingRoomAmbience");
                if (_roomTone != null) _roomTone.SetActive(false);
            }
            Active = Pick();
            if (Active != null && hud != null)
                hud.SetIdentity(Active.fighterName, Active.unitTag, Active.specialName);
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
            // A frame first, so this scene's own Start()s run before the load begins: a script that sets up a sprite
            // or sound while the load is going waits for all of it, in one frozen frame.
            yield return null;
            var op = SceneManager.LoadSceneAsync(kit.sceneName, LoadSceneMode.Additive);
            // Unity can refuse a load while the scene switch that brought us here is still finishing (a transition's
            // async load): try again for a few frames before calling it missing.
            for (int tries = 0; op == null && tries < 30; tries++)
            {
                yield return null;
                op = SceneManager.LoadSceneAsync(kit.sceneName, LoadSceneMode.Additive);
            }
            if (op == null)
            {
                Debug.LogError($"Training kit scene '{kit.sceneName}' is missing from Build Settings: run " +
                               "Rogue Protocol > Generate Menu Scenes.");
                Ready = true;
                yield break;
            }
            // Behind the intro's black: as fast as it goes. Behind the VS screen's shatter, whose glass is still moving:
            // a little each frame, so it doesn't stall.
            Application.backgroundLoadingPriority = RogueProtocol.UI.Effects.ShatterTransition.Covering
                ? ThreadPriority.BelowNormal : ThreadPriority.High;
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

            if (GameSession.GameType == GameType.Campaign)
            {
                yield return LoadStage(GameSession.EnemyIndex);
                if (_roomTone != null && (_stage == null || !_stage.HasAmbience)) _roomTone.SetActive(true);
            }
            Ready = true;
        }

        /// <summary>Campaign: the picked enemy's stage scene (Assets/Scenes/Campaign/Stage_N_RANK), next to the arena.</summary>
        private IEnumerator LoadStage(int enemyIndex)
        {
            if (enemyIndex < 0 || enemyIndex >= CampaignRoster.Count) yield break;
            string stageName = CampaignRoster.StageScene(enemyIndex);
            var op = SceneManager.LoadSceneAsync(stageName, LoadSceneMode.Additive);
            if (op == null)
            {
                Debug.LogWarning($"Campaign stage '{stageName}' is missing from Build Settings: run " +
                                 "Rogue Protocol > Create Missing Campaign Stages. Fighting in the plain arena.");
                yield break;
            }
            while (!op.isDone) yield return null;

            _stage = SceneManager.GetSceneByName(stageName).GetRootGameObjects()
                .Select(g => g.GetComponentInChildren<CampaignStage>(true)).FirstOrDefault(s => s != null);
            if (_stage == null)
            {
                Debug.LogError($"Campaign stage scene '{stageName}' has no CampaignStage.");
                yield break;
            }
            _stage.Begin(Root, hud);
            _stage.gameObject.SetActive(true);   // saved switched off, like the kits
        }
    }
}
