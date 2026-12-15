using System.IO;
using System.Linq;
using RogueProtocol.Core;
using RogueProtocol.Gameplay;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace RogueProtocol.EditorTools
{
    /// <summary>
    /// Rogue Protocol > Set Up Campaign Stage Enemies: puts the enemies made by Tools/enemy_frames.py +
    /// make_enemy_frames.py (CORPORAL, SERGEANT, ...) into their stage scenes (Assets/Scenes/Campaign/Stage_N_RANK):
    /// imports their frames (Assets/Art/Campaign/Stages/Stage_N_RANK/Frames) as sprites at the size and pivot in their
    /// Enemy.json, and fills the stage's CampaignStage: the idle loop, the moves, and the attacks with their hit frames.
    /// The attacks' damage, reach and hit heights are GRUNT's (read from his stage), since they share his normal
    /// attacks. Only stages whose Enemy.json says it was made by enemy_frames are touched (GRUNT's stage, set up by
    /// hand, is left alone). Run it again after re-rendering an enemy.
    /// Rogue Protocol > Set Up Campaign Death Falls: every stage whose enemy has a KO fall (Stage_N_RANK/DeathFrames, from
    /// Tools/make_death_frames.py) gets it, GRUNT's and ELECTRO's included; the stage setup above does it for its own.
    /// </summary>
    public static class CampaignEnemySetup
    {
        private const string StageScenes = "Assets/Scenes/Campaign";
        private const string StageArt = "Assets/Art/Campaign/Stages";

        [System.Serializable]
        private class AttackInfo
        {
            public int frames;
            public int[] hits;
            public float fps = 60f;
            public string effect;           // the special's: "projectile" or "slam"
            public float[] origin;          // where its effect happens (arena units from the feet, facing right)
            public float[] pivot;           // its frames' own (Tools/make_enemy_frames.py wide), else the enemy's
            public int telegraph;           // frame the telegraph (orange glow) ends
            public int[] travelFrames;      // a slam's leap: the frames the game carries him forward over
            public float travel;            // and how far (arena units)
            public float[] travelCurve;     // or: how far forward he is at each frame (arena units), the animation's path
        }

        /// <summary>Each enemy's special: what it is called and how it hits. (Its animation and timing come from the
        /// renders.)</summary>
        private struct SpecialTuning
        {
            public string callout;
            public float damage, speed, range;
            public Vector2 useRange;
            public Color color;
            public float travelScale;       // slam: how far the leap carries him, x the animation's own distance
            public float clearHeight;       // slam: a player whose feet are this high is jumping clear of it
        }

        private static readonly System.Collections.Generic.Dictionary<string, SpecialTuning> Specials =
            new System.Collections.Generic.Dictionary<string, SpecialTuning>
            {
                // A fast electric bolt from his pistol: fired from range, blocked or parried like any hit.
                ["CORPORAL"] = new SpecialTuning { callout = "SHOCK PISTOL!", damage = 14f, speed = 26f, range = 16f,
                    useRange = new Vector2(3.5f, 14f), color = new Color(0.35f, 0.85f, 1f) },
                // He leaps forward and slams the floor: hits within range (a radius) of where his fists land. Get out
                // of range, block, or be in the air. travelScale: the leap's distance (1 = the animation's own).
                ["SERGEANT"] = new SpecialTuning { callout = "GROUND POUND!", damage = 16f, range = 2.2f,
                    useRange = new Vector2(3f, 9f), color = new Color(1f, 0.6f, 0.2f), travelScale = 1f, clearHeight = 1.6f },
                // DESTRUDO: a run-up, a handspring and both feet into the player's chest, then down on his back and a
                // kip-up. A close hit (range: its reach) at the end of his run, which follows the clip's own path
                // (stretched to land him in front of the player). Block it, or jump it (clearHeight); the long kip-up
                // after it is the time to punish him.
                ["LIEUTENANT"] = new SpecialTuning { callout = "HANDSPRING KICK!", damage = 18f, range = 3f,
                    useRange = new Vector2(4f, 10f), color = new Color(1f, 0.8f, 0.2f), travelScale = 1f, clearHeight = 2.0f },
                // DOMINUS: a run-up, a jump and one boot into the player's head, then down on the floor and up again.
                // A shorter leap than DESTRUDO's (stretched to land him in front of the player), so he uses it closer;
                // it hits harder. Block it or jump it; punish him while he gets up.
                ["CAPTAIN"] = new SpecialTuning { callout = "DROP KICK!", damage = 20f, range = 3f,
                    useRange = new Vector2(3f, 7.5f), color = new Color(1f, 0.35f, 0.25f), travelScale = 1f, clearHeight = 2.0f },
                // SPIRAL-X: a run-up and a backflip with a kick, a close hit like DESTRUDO's and DOMINUS's but harder
                // (20 x the 1.1 damage scale below = 22, the next rung after DOMINUS's 20), in his stage's orange. Block it,
                // or jump it (clearHeight).
                ["COMMANDER"] = new SpecialTuning { callout = "SPIRAL KICK!", damage = 20f, range = 3.2f,
                    useRange = new Vector2(4f, 10f), color = new Color(1f, 0.35f, 0.15f), travelScale = 1f, clearHeight = 2.2f },
                // VOID CAESAR's Psycho Crusher: a spinning charge across the stage. Three hits as he
                // barrels through (damage is per hit: 6.7 x the 1.2 damage scale = 8, so 24 if all three land, the next rung
                // above SPIRAL-X's 22); block it, or jump it. Used from mid range, far enough to run up.
                ["GENERAL"] = new SpecialTuning { callout = "PSYCHO CRUSHER!", damage = 6.7f, range = 3.8f,
                    useRange = new Vector2(3.5f, 10f), color = new Color(0.7f, 0.25f, 1f), travelScale = 1f,
                    clearHeight = 2.4f },
            };
        [System.Serializable] private class Attacks { public AttackInfo Jab, Elbow, Kick, Special, Scissor, Uppercut, Heavy, LowKick; public GuardInfo Guard; }
        [System.Serializable] private class GuardInfo { public int frames, hold; public float fps; }
        [System.Serializable]
        private class EnemyInfo
        {
            public string madeBy, rank;
            public float[] pivot;
            public float pixelsPerUnit = 108f, idleFps = 30f;
            public float runFps = 48f, crouchWalkFps = 48f, crouchFps = 120f, runSpeed = 8f, crouchWalkSpeed = 2.4f;
            public Attacks attacks;
        }

        [System.Serializable] private class DeathInfo { public float[] pivot; public float pixelsPerUnit = 108f, fps = 30f; }

        // The shared enemy moves (jab, elbow, kick, ...) hit for GRUNT's damage on every stage, and each rank's special
        // goes up by 2 (CORPORAL 14 ... CAPTAIN 20). The last two ranks hit harder than the one before them: SPIRAL-X
        // 1.1x the shared moves (his special tuning is scaled too: 22), VOID CAESAR 1.2x (24 over his three hits).
        private const float CommanderDamageScale = 1.1f;
        private const float GeneralDamageScale = 1.2f;
        private static float DamageScale(int rankIndex) =>
            CampaignRoster.Ranks[rankIndex].Name == "COMMANDER" ? CommanderDamageScale
            : CampaignRoster.Ranks[rankIndex].Name == "GENERAL" ? GeneralDamageScale : 1f;

        /// <summary>An attack's tuning (damage, reach, hit heights) as on GRUNT's stage.</summary>
        private struct Tuning { public float damage, reach, maxHeight, impactHeight; }

        [MenuItem("Rogue Protocol/Set Up Campaign Stage Enemies", priority = 21)]
        public static void SetUpAll()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            var grunt = ReadGruntTuning();
            int done = 0;
            for (int i = 0; i < CampaignRoster.Count; i++)
            {
                string stage = CampaignRoster.StageScene(i);
                string frames = $"{StageArt}/{stage}/Frames";
                string json = frames + "/Enemy.json";
                if (!File.Exists(json)) continue;
                var info = JsonUtility.FromJson<EnemyInfo>(File.ReadAllText(json));
                if (info == null || info.madeBy != "enemy_frames") continue;
                if (SetUp(i, stage, frames, info, grunt)) done++;
            }
            AssetDatabase.SaveAssets();
            Debug.Log(done > 0 ? $"Rogue Protocol: set up {done} campaign stage enem{(done == 1 ? "y" : "ies")}."
                              : "Rogue Protocol: no enemy frames from Tools/make_enemy_frames.py found.");
        }

        [MenuItem("Rogue Protocol/Set Up Campaign Death Falls", priority = 22)]
        public static void SetUpDeathFalls()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            int done = 0;
            for (int i = 0; i < CampaignRoster.Count; i++)
            {
                string stage = CampaignRoster.StageScene(i);
                string scenePath = $"{StageScenes}/{stage}.unity";
                if (!File.Exists($"{StageArt}/{stage}/DeathFrames/Death.json") || !File.Exists(scenePath)) continue;
                bool wasOpen = SceneManager.GetSceneByPath(scenePath).isLoaded;
                var scene = wasOpen ? SceneManager.GetSceneByPath(scenePath)
                                    : EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Additive);
                var stageComponent = scene.GetRootGameObjects()
                    .Select(g => g.GetComponentInChildren<CampaignStage>(true)).FirstOrDefault(c => c != null);
                if (stageComponent != null)
                {
                    var so = new SerializedObject(stageComponent);
                    if (SetDeath(so, stage))
                    {
                        so.ApplyModifiedPropertiesWithoutUndo();
                        EditorSceneManager.MarkSceneDirty(scene);
                        EditorSceneManager.SaveScene(scene);
                        done++;
                    }
                }
                if (!wasOpen) EditorSceneManager.CloseScene(scene, true);
            }
            Debug.Log($"Rogue Protocol: {done} campaign stage{(done == 1 ? "" : "s")} given their enemy's KO fall.");
        }

        // How often each rank raises his guard against an attack, on Normal (GRUNT ... VOID CAESAR).
        private static readonly float[] GuardChance = { 0.25f, 0.30f, 0.35f, 0.40f, 0.45f, 0.50f, 0.55f, 0.60f };

        [MenuItem("Rogue Protocol/Set Up Campaign Guards", priority = 23)]
        public static void SetUpGuards()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            int done = 0;
            for (int i = 0; i < CampaignRoster.Count; i++)
            {
                string stage = CampaignRoster.StageScene(i);
                string scenePath = $"{StageScenes}/{stage}.unity";
                if (!File.Exists(scenePath)) continue;
                bool wasOpen = SceneManager.GetSceneByPath(scenePath).isLoaded;
                var scene = wasOpen ? SceneManager.GetSceneByPath(scenePath)
                                    : EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Additive);
                var stageComponent = scene.GetRootGameObjects()
                    .Select(g => g.GetComponentInChildren<CampaignStage>(true)).FirstOrDefault(c => c != null);
                if (stageComponent != null)
                {
                    var so = new SerializedObject(stageComponent);
                    SetGuard(so, stage, i);
                    so.ApplyModifiedPropertiesWithoutUndo();
                    EditorSceneManager.MarkSceneDirty(scene);
                    EditorSceneManager.SaveScene(scene);
                    done++;
                }
                if (!wasOpen) EditorSceneManager.CloseScene(scene, true);
            }
            Debug.Log($"Rogue Protocol: {done} campaign stages given their enemy's guard.");
        }

        /// <summary>
        /// How often the enemy guards, and his guard frames (Stage_N_RANK/GuardFrames: Guard_NN.png and Guard.json,
        /// Tools/make_guard_frames.py). VOID CAESAR's are among his other frames (ExtraAttacks).
        /// </summary>
        private static void SetGuard(SerializedObject stage, string stageName, int rankIndex)
        {
            var moves = stage.FindProperty("enemyMoves");
            moves.FindPropertyRelative("guardChance").floatValue = GuardChance[Mathf.Min(rankIndex, GuardChance.Length - 1)];
            var frames = OneShotFrames(stageName, "Guard", out var info);
            if (frames.Length == 0) return;
            SetArray(moves.FindPropertyRelative("guard"), frames);
            moves.FindPropertyRelative("guardHold").intValue = frames.Length - 1;
            moves.FindPropertyRelative("guardFps").floatValue = info.fps;
        }

        /// <summary>
        /// The stage's KO fall (Stage_N_RANK/DeathFrames: Death_NN.png and Death.json), imported as sprites at its
        /// own size and pivot, into the CampaignStage's enemyDeath. False if the enemy has none.
        /// </summary>
        private static bool SetDeath(SerializedObject stage, string stageName)
        {
            SetOneShot(stage, stageName, "Rise");           // VOID CAESAR getting back up for round 2
            return SetOneShot(stage, stageName, "Death");
        }

        /// <summary>Stage_N_RANK/(kind)Frames: (kind)_NN.png and (kind).json, into the CampaignStage's enemy(kind).</summary>
        private static bool SetOneShot(SerializedObject stage, string stageName, string kind)
        {
            var frames = OneShotFrames(stageName, kind, out var info);
            if (frames.Length == 0) return false;
            SetArray(stage.FindProperty("enemy" + kind), frames);
            stage.FindProperty($"enemy{kind}Fps").floatValue = info.fps;
            return true;
        }

        /// <summary>The frames of Stage_N_RANK/(kind)Frames, imported as sprites at their own size and pivot.</summary>
        private static Sprite[] OneShotFrames(string stageName, string kind, out DeathInfo info)
        {
            info = null;
            string folder = $"{StageArt}/{stageName}/{kind}Frames";
            if (!File.Exists($"{folder}/{kind}.json")) return new Sprite[0];
            info = JsonUtility.FromJson<DeathInfo>(File.ReadAllText($"{folder}/{kind}.json"));
            var pivot = info.pivot?.Length == 2 ? new Vector2(info.pivot[0], info.pivot[1]) : new Vector2(0.5f, 0f);
            var paths = Directory.GetFiles(folder, kind + "_*.png").Select(p => p.Replace('\\', '/'))
                .OrderBy(FrameNumber).ToArray();
            AssetDatabase.StartAssetEditing();
            try
            {
                foreach (var p in paths) ImportSprite(p, info.pixelsPerUnit, pivot);
            }
            finally
            {
                AssetDatabase.StopAssetEditing();
            }
            return paths.Select(AssetDatabase.LoadAssetAtPath<Sprite>).Where(s => s != null).ToArray();
        }

        private static bool SetUp(int rankIndex, string stage, string framesFolder, EnemyInfo info,
            System.Collections.Generic.Dictionary<string, Tuning> grunt)
        {
            string scenePath = $"{StageScenes}/{stage}.unity";
            if (!File.Exists(scenePath))
            {
                Debug.LogWarning($"No stage scene {scenePath}: run Rogue Protocol > Create Missing Campaign Stages first.");
                return false;
            }

            // Frames as sprites, all at once.
            var pivot = info.pivot?.Length == 2 ? new Vector2(info.pivot[0], info.pivot[1]) : new Vector2(0.5f, 0f);
            var paths = Directory.GetFiles(framesFolder, "*.png").Select(p => p.Replace('\\', '/'))
                .OrderBy(p => p, System.StringComparer.Ordinal).ToArray();
            AssetDatabase.StartAssetEditing();
            try
            {
                // An attack that needed more room than the shared box has its own pivot (SERGEANT's leap).
                var own = new System.Collections.Generic.Dictionary<string, Vector2>();
                void Own(string prefix, AttackInfo a)
                {
                    if (a?.pivot?.Length == 2) own[prefix] = new Vector2(a.pivot[0], a.pivot[1]);
                }
                Own("Jab", info.attacks?.Jab);
                Own("Elbow", info.attacks?.Elbow);
                Own("Kick", info.attacks?.Kick);
                Own("Special", info.attacks?.Special);
                foreach (var p in paths)
                {
                    string name = Path.GetFileName(p);
                    ImportSprite(p, info.pixelsPerUnit,
                        own.TryGetValue(name.Substring(0, name.LastIndexOf('_')), out var ownPivot) ? ownPivot : pivot);
                }
            }
            finally
            {
                AssetDatabase.StopAssetEditing();
            }
            // In frame-number order: Special_100 comes after Special_99, not after Special_10 (as it would sorted
            // as text; a 155-frame special played scrambled).
            Sprite[] Group(string prefix) => paths
                .Where(p => Path.GetFileName(p).StartsWith(prefix + "_"))
                .OrderBy(p => FrameNumber(p))
                .Select(AssetDatabase.LoadAssetAtPath<Sprite>)
                .Where(s => s != null)
                .ToArray();

            bool wasOpen = SceneManager.GetSceneByPath(scenePath).isLoaded;
            var scene = wasOpen ? SceneManager.GetSceneByPath(scenePath)
                                : EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Additive);
            var stageComponent = scene.GetRootGameObjects()
                .Select(g => g.GetComponentInChildren<CampaignStage>(true)).FirstOrDefault(c => c != null);
            if (stageComponent == null)
            {
                Debug.LogWarning($"{scenePath} has no CampaignStage.");
                if (!wasOpen) EditorSceneManager.CloseScene(scene, true);
                return false;
            }

            var so = new SerializedObject(stageComponent);
            so.FindProperty("enemyName").stringValue = CampaignRoster.Ranks[rankIndex].Name;
            SetArray(so.FindProperty("enemyIdle"), Group("Idle"));
            so.FindProperty("enemyIdleFps").floatValue = info.idleFps;
            var moves = so.FindProperty("enemyMoves");
            SetArray(moves.FindPropertyRelative("run"), Group("Run"));
            SetArray(moves.FindPropertyRelative("jump"), Group("Jump"));
            SetArray(moves.FindPropertyRelative("crouch"), Group("Crouch"));
            SetArray(moves.FindPropertyRelative("crouchWalk"), Group("CrouchWalk"));
            moves.FindPropertyRelative("runFps").floatValue = info.runFps;
            moves.FindPropertyRelative("crouchWalkFps").floatValue = info.crouchWalkFps;
            moves.FindPropertyRelative("crouchFps").floatValue = info.crouchFps;
            moves.FindPropertyRelative("runSpeed").floatValue = info.runSpeed;
            moves.FindPropertyRelative("crouchWalkSpeed").floatValue = info.crouchWalkSpeed;

            void Attack(string field, string prefix, AttackInfo a)
            {
                var p = moves.FindPropertyRelative(field);
                var frames = a != null ? Group(prefix) : new Sprite[0];
                SetArray(p.FindPropertyRelative("frames"), frames);
                if (a == null) return;
                p.FindPropertyRelative("fps").floatValue = a.fps;
                var hits = p.FindPropertyRelative("hits");
                hits.arraySize = a.hits?.Length ?? 0;
                for (int k = 0; k < hits.arraySize; k++) hits.GetArrayElementAtIndex(k).intValue = a.hits[k];
                if (grunt.TryGetValue(field, out var t))
                {
                    p.FindPropertyRelative("damage").floatValue = t.damage * DamageScale(rankIndex);
                    p.FindPropertyRelative("reach").floatValue = t.reach;
                    p.FindPropertyRelative("maxHeight").floatValue = t.maxHeight;
                    p.FindPropertyRelative("impactHeight").floatValue = t.impactHeight;
                }
            }
            Attack("jab", "Jab", info.attacks?.Jab);
            Attack("elbow", "Elbow", info.attacks?.Elbow);
            Attack("kick", "Kick", info.attacks?.Kick);
            Attack("special", "Special", info.attacks?.Special);       // none until the enemy's special is made
            ExtraAttacks(moves, info, rankIndex, Group);
            var special = info.attacks?.Special;
            var sp = moves.FindPropertyRelative("special");
            if (special != null && !string.IsNullOrEmpty(special.effect))
            {
                bool slam = special.effect == "slam";
                bool kick = special.effect == "kick";            // a close hit that travels (LIEUTENANT's)
                sp.FindPropertyRelative("effect").enumValueIndex = slam ? (int)EnemyAttack.Effect.Slam
                    : kick ? (int)EnemyAttack.Effect.None : (int)EnemyAttack.Effect.Projectile;
                if (special.origin?.Length == 2)
                    sp.FindPropertyRelative("effectOrigin").vector2Value = new Vector2(special.origin[0], special.origin[1]);
                // The telegraph (orange glow) lasts until he fires, or until he takes off; a slam's leap carries him
                // forward (travelFrames, travel), a shot doesn't move him.
                Specials.TryGetValue(CampaignRoster.Ranks[rankIndex].Name, out var t);
                bool leaps = (slam || kick) && special.travelFrames?.Length == 2 && special.travel > 0f;
                sp.FindPropertyRelative("travelFrames").vector2IntValue = leaps
                    ? new Vector2Int(special.travelFrames[0], special.travelFrames[1])
                    : new Vector2Int(special.telegraph, special.telegraph);
                float scale = t.travelScale > 0f ? t.travelScale : 1f;
                sp.FindPropertyRelative("travel").floatValue = leaps ? special.travel * scale : 0f;
                var curveProp = sp.FindPropertyRelative("travelCurve");
                var curve = slam || kick ? special.travelCurve : null;
                curveProp.arraySize = curve?.Length ?? 0;
                for (int k = 0; k < curveProp.arraySize; k++) curveProp.GetArrayElementAtIndex(k).floatValue = curve[k] * scale;
                if (t.callout != null)
                {
                    sp.FindPropertyRelative("callout").stringValue = t.callout;
                    sp.FindPropertyRelative("damage").floatValue = t.damage * DamageScale(rankIndex);
                    sp.FindPropertyRelative("effectSpeed").floatValue = t.speed;
                    sp.FindPropertyRelative("effectRange").floatValue = t.range;
                    sp.FindPropertyRelative("useRange").vector2Value = t.useRange;
                    sp.FindPropertyRelative("effectColor").colorValue = t.color;
                    sp.FindPropertyRelative("reach").floatValue = t.range;
                    if (slam)
                    {
                        sp.FindPropertyRelative("maxHeight").floatValue = t.clearHeight;
                        sp.FindPropertyRelative("impactHeight").floatValue = 1.4f;
                    }
                    if (kick)
                    {
                        // The spark goes where his feet are at the hit (origin: reach, height, arena units).
                        sp.FindPropertyRelative("maxHeight").floatValue = t.clearHeight;
                        if (special.origin?.Length == 2)
                            sp.FindPropertyRelative("impactHeight").floatValue = special.origin[1];
                    }
                }
            }
            bool death = SetDeath(so, stage);
            SetGuard(so, stage, rankIndex);
            so.ApplyModifiedPropertiesWithoutUndo();

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            if (!wasOpen) EditorSceneManager.CloseScene(scene, true);
            Debug.Log($"Rogue Protocol: {stage}: {paths.Length} frames, idle / moves / " +
                      $"{(info.attacks?.Special != null ? "jab, elbow, kick and special" : "jab, elbow and kick (no special yet)")}" +
                      (death ? ", KO fall." : "."));
            return true;
        }

        /// <summary>VOID CAESAR's extra moves: uppercut, heavy punch, crouching low kick, Scissor Kick, and his guard.
        /// Close hits (like the Hurricane Kick's), each with its own path from the render.</summary>
        private static void ExtraAttacks(SerializedProperty moves, EnemyInfo info, int rankIndex,
                                         System.Func<string, Sprite[]> Group)
        {
            var a = info.attacks;
            if (a == null) return;
            float scale = DamageScale(rankIndex);
            void One(string field, string prefix, AttackInfo ai, float damage, float reach, float maxHeight, Vector2 useRange, string callout)
            {
                var p = moves.FindPropertyRelative(field);
                SetArray(p.FindPropertyRelative("frames"), ai != null ? Group(prefix) : new Sprite[0]);
                if (ai == null) return;
                p.FindPropertyRelative("fps").floatValue = ai.fps;
                var hits = p.FindPropertyRelative("hits");
                hits.arraySize = ai.hits?.Length ?? 0;
                for (int k = 0; k < hits.arraySize; k++) hits.GetArrayElementAtIndex(k).intValue = ai.hits[k];
                p.FindPropertyRelative("damage").floatValue = damage * scale;
                p.FindPropertyRelative("reach").floatValue = reach;
                p.FindPropertyRelative("maxHeight").floatValue = maxHeight;
                p.FindPropertyRelative("effect").enumValueIndex = (int)EnemyAttack.Effect.None;
                p.FindPropertyRelative("useRange").vector2Value = useRange;
                if (callout != null) p.FindPropertyRelative("callout").stringValue = callout;
                p.FindPropertyRelative("impactHeight").floatValue =
                    ai.origin?.Length == 2 ? ai.origin[1] : 3f;
                var curve = ai.travelCurve;
                var curveProp = p.FindPropertyRelative("travelCurve");
                curveProp.arraySize = curve?.Length ?? 0;
                for (int k = 0; k < curveProp.arraySize; k++) curveProp.GetArrayElementAtIndex(k).floatValue = curve[k];
                p.FindPropertyRelative("travel").floatValue = 0f;
                p.FindPropertyRelative("travelFrames").vector2IntValue = Vector2Int.zero;
            }
            // (Reach: how far in front of him the hit lands; the render's origin x is where the fist / foot is.)
            float R(AttackInfo ai, float min) => ai?.origin?.Length == 2 ? Mathf.Max(min, ai.origin[0] + 0.5f) : min;
            One("uppercut", "Uppercut", a.Uppercut, 10f, R(a.Uppercut, 2.2f), 2.6f, default, null);
            One("heavy", "Heavy", a.Heavy, 12f, R(a.Heavy, 2.8f), 2.6f, default, null);
            One("crouchKick", "LowKick", a.LowKick, 9f, R(a.LowKick, 3f), 1.2f, default, null);
            One("scissor", "Scissor", a.Scissor, 12f, R(a.Scissor, 3.2f), 2.4f, new Vector2(2.2f, 5.5f), "SCISSOR KICK!");
            // VOID CAESAR only: his strikes chain. (Told by the frames:
            // JsonUtility fills in an empty AttackInfo, never null, for an attack the enemy's Enemy.json doesn't have.)
            bool caesar = a.Uppercut != null && a.Uppercut.frames > 0;
            moves.FindPropertyRelative("chain").boolValue = caesar;
            var ranged = moves.FindPropertyRelative("ranged");
            ranged.arraySize = caesar ? 3 : 0;
            if (caesar)
            {
                var purple = new Color(0.7f, 0.25f, 1f);
                // His fists throw from 3.35 up, over a crouching player's head; the wave runs half a unit off the floor.
                void Shot(int i, string prefix, AttackInfo ai, string callout, EnemySpecialFx.Look look, float damage,
                          float speed, Vector2 origin, float size, Vector2 useRange, string sound, float pitch)
                {
                    var p = ranged.GetArrayElementAtIndex(i);
                    SetArray(p.FindPropertyRelative("frames"), Group(prefix));
                    p.FindPropertyRelative("fps").floatValue = ai.fps;
                    var hits = p.FindPropertyRelative("hits");
                    hits.arraySize = ai.hits.Length;
                    for (int k = 0; k < ai.hits.Length; k++) hits.GetArrayElementAtIndex(k).intValue = ai.hits[k];
                    p.FindPropertyRelative("damage").floatValue = damage * scale;
                    p.FindPropertyRelative("effect").enumValueIndex = (int)EnemyAttack.Effect.Projectile;
                    p.FindPropertyRelative("effectLook").enumValueIndex = (int)look;
                    p.FindPropertyRelative("effectOrigin").vector2Value = origin;
                    p.FindPropertyRelative("effectSpeed").floatValue = speed;
                    p.FindPropertyRelative("effectRange").floatValue = 18f;
                    p.FindPropertyRelative("effectSize").floatValue = size;
                    p.FindPropertyRelative("effectColor").colorValue = purple;
                    p.FindPropertyRelative("effectSound").objectReferenceValue =
                        AssetDatabase.LoadAssetAtPath<AudioClip>($"Assets/Audio/SFX/{sound}.wav");
                    p.FindPropertyRelative("effectSoundPitch").floatValue = pitch;
                    p.FindPropertyRelative("useRange").vector2Value = useRange;
                    p.FindPropertyRelative("callout").stringValue = callout;
                    p.FindPropertyRelative("travelCurve").arraySize = 0;
                    p.FindPropertyRelative("travel").floatValue = 0f;
                }
                // The cross punch hurls one big ball, the one-two two small quick ones, the low kick a floor shockwave.
                Shot(0, "Heavy", a.Heavy, "ENERGY BLAST!", EnemySpecialFx.Look.Orb, 10f, 15f, new Vector2(1.6f, 3.35f), 1f,
                     new Vector2(3.5f, 16f), "Combat/WhooshHeavy", 0.7f);
                Shot(1, "Jab", a.Jab, "TWIN BLAST!", EnemySpecialFx.Look.Orb, 5f, 20f, new Vector2(1.6f, 3.35f), 0.6f,
                     new Vector2(3.5f, 16f), "Combat/WhooshHeavy", 1.1f);
                Shot(2, "LowKick", a.LowKick, "SHOCKWAVE!", EnemySpecialFx.Look.Wave, 8f, 13f, new Vector2(2f, 0.5f), 1f,
                     new Vector2(3.5f, 16f), "Combat/Land", 0.7f);
            }
            var g = moves.FindPropertyRelative("guard");
            if (a.Guard != null && a.Guard.frames > 0)
            {
                SetArray(g, Group("Guard"));
                moves.FindPropertyRelative("guardHold").intValue = a.Guard.hold;
                moves.FindPropertyRelative("guardFps").floatValue = a.Guard.fps;
            }
            else SetArray(g, new Sprite[0]);
        }

        /// <summary>GRUNT's attack tuning from his stage scene (the attacks every rank shares), or defaults.</summary>
        private static System.Collections.Generic.Dictionary<string, Tuning> ReadGruntTuning()
        {
            var result = new System.Collections.Generic.Dictionary<string, Tuning>
            {
                ["jab"] = new Tuning { damage = 5f, reach = 2.7f, maxHeight = 2.6f, impactHeight = 3.7f },
                ["elbow"] = new Tuning { damage = 9f, reach = 2.6f, maxHeight = 2.6f, impactHeight = 3.5f },
                ["kick"] = new Tuning { damage = 11f, reach = 2.8f, maxHeight = 3.2f, impactHeight = 3.8f },
            };
            string path = $"{StageScenes}/{CampaignRoster.StageScene(0)}.unity";
            if (!File.Exists(path)) return result;
            bool wasOpen = SceneManager.GetSceneByPath(path).isLoaded;
            var scene = wasOpen ? SceneManager.GetSceneByPath(path) : EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
            var stage = scene.GetRootGameObjects().Select(g => g.GetComponentInChildren<CampaignStage>(true))
                .FirstOrDefault(c => c != null);
            if (stage != null)
            {
                var moves = new SerializedObject(stage).FindProperty("enemyMoves");
                foreach (var field in new[] { "jab", "elbow", "kick" })
                {
                    var p = moves.FindPropertyRelative(field);
                    if (p == null) continue;
                    result[field] = new Tuning
                    {
                        damage = p.FindPropertyRelative("damage").floatValue,
                        reach = p.FindPropertyRelative("reach").floatValue,
                        maxHeight = p.FindPropertyRelative("maxHeight").floatValue,
                        impactHeight = p.FindPropertyRelative("impactHeight").floatValue,
                    };
                }
            }
            if (!wasOpen) EditorSceneManager.CloseScene(scene, true);
            return result;
        }

        private static void ImportSprite(string path, float pixelsPerUnit, Vector2 pivot)
        {
            if (!(AssetImporter.GetAtPath(path) is TextureImporter importer)) return;
            var settings = new TextureImporterSettings();
            importer.ReadTextureSettings(settings);
            bool upToDate = importer.textureType == TextureImporterType.Sprite &&
                            importer.spriteImportMode == SpriteImportMode.Single &&
                            Mathf.Approximately(importer.spritePixelsPerUnit, pixelsPerUnit) &&
                            settings.spriteAlignment == (int)SpriteAlignment.Custom &&
                            (settings.spritePivot - pivot).sqrMagnitude < 1e-8f && !importer.mipmapEnabled;
            if (upToDate) return;
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.spritePixelsPerUnit = pixelsPerUnit;
            importer.mipmapEnabled = false;
            importer.alphaIsTransparency = true;
            importer.ReadTextureSettings(settings);
            settings.spriteAlignment = (int)SpriteAlignment.Custom;
            settings.spritePivot = pivot;
            importer.SetTextureSettings(settings);
            importer.SaveAndReimport();
        }

        /// <summary>The frame number at the end of a frame's file name (Special_103.png: 103).</summary>
        private static int FrameNumber(string path)
        {
            string name = Path.GetFileNameWithoutExtension(path);
            int us = name.LastIndexOf('_');
            return us >= 0 && int.TryParse(name.Substring(us + 1), out int n) ? n : 0;
        }

                private static void SetArray(SerializedProperty prop, Object[] items)
        {
            prop.arraySize = items.Length;
            for (int i = 0; i < items.Length; i++) prop.GetArrayElementAtIndex(i).objectReferenceValue = items[i];
        }
    }
}
