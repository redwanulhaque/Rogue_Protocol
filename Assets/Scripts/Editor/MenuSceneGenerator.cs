using System.Collections.Generic;
using System.IO;
using System.Linq;
using RogueProtocol.Core;
using RogueProtocol.Gameplay;
using RogueProtocol.Gameplay.Ambience;
using RogueProtocol.UI;
using RogueProtocol.UI.Effects;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.U2D;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace RogueProtocol.EditorTools
{
    /// <summary>
    /// Builds the game's scenes from code, wires their buttons and adds them to Build Settings in order.
    /// Rogue Protocol > Generate Menu Scenes rebuilds only the scenes whose code or assets changed (SceneFingerprint);
    /// Force Rebuild All Scenes rebuilds every one; Regenerate Single Scene always rebuilds the one picked.
    /// </summary>
    public static class MenuSceneGenerator
    {
        private const string SceneFolder = "Assets/Scenes";

        // Neon palette
        private static readonly Color Background = new Color(0.04f, 0.03f, 0.10f);
        private static readonly Color Cyan = new Color(0.0f, 0.95f, 1.0f);
        private static readonly Color Magenta = new Color(1.0f, 0.15f, 0.75f);
        private static readonly Color ButtonFill = new Color(0.10f, 0.08f, 0.22f);
        private static readonly Color TextLight = new Color(0.90f, 0.95f, 1.0f);

        // AQUASTAR (Fighter4) is the one fighter with a pistol: the scene setup that is only hers goes by this name.
        private const string AquaStarName = "AQUASTAR";

        // Roster: name, accent colour, the fighter's art folder (its MenuFrames and ArenaFrames), and their slot on
        // character select (0 front-left bench, 1 back-left, 2 back-right, 3 front-right: the draw order, nearer last;
        // where they actually appear is their Menu.json rect). Roster order is the fighter index saved in GameSession.
        private static readonly (string name, Color accent, string folder, int bench)[] PlaceholderFighters =
        {
            // AQUASTAR (Fighter4, back-left bench), rendered by Tools/fighter4_arena_frames.py and fighter4_menu_frames.py
            // (+ their make_ scripts). She never sits: she waits standing, and kneels when picked.
            (AquaStarName, new Color(0.20f, 0.90f, 0.85f), "Assets/Art/Characters/Fighter4", 1),
            // SOUL (Fighter3): streetwear model rigged on Mixamo, playing SENTRY's clips. On character select he stands
            // at AQUASTAR's right and takes his fighting stance when picked: Tools/fighter3_arena_frames.py and
            // Tools/fighter3_menu_frames.py (+ their make_ scripts). (Bench 2 is only his slot's place in the list.)
            ("SOUL", new Color(0.55f, 1.00f, 0.78f), "Assets/Art/Characters/Fighter3", 2),
            ("SENTRY", new Color(1.00f, 0.22f, 0.28f), "Assets/Art/Characters/Fighter1", 0),
            // Rendered by Tools/fighter2_arena_frames.py and Tools/fighter2_menu_frames.py (+ their make_ scripts).
            ("LANKYLEGS", new Color(0.10f, 0.85f, 1.00f), "Assets/Art/Characters/Fighter2", 3),
        };

        private const string BenchFolder = "Assets/Art/UI/LockerBench";

        /// <summary>Optional overlays that bring a bench to life (Bench{n}Life.json, made by
        /// Tools/make_bench_life.py): a soft contact shadow under the fighter on the seat, drawn behind them.
        /// Rects are pixels of the 1024x572 locker-room art: x0, y0, x1, y1.</summary>
        [System.Serializable]
        private class BenchLife
        {
            public float[] shadow;
        }

        private static BenchLife LoadBenchLife(int benchNumber)
        {
            string path = $"{BenchFolder}/Bench{benchNumber}Life.json";
            if (!SceneFingerprint.Exists(path)) return null;
            return JsonUtility.FromJson<BenchLife>(SceneFingerprint.Read(path));
        }

        /// <summary>Optional character select animation next to a fighter's art, in {art folder}/MenuFrames
        /// (made by Tools/make_fighter1_menu_frames.py): StandUp_NN (seated -> standing) and Idle_NNN
        /// (looped), plus Menu.json. Rect is pixels of the 1024x572
        /// locker-room art: x0, y0, x1, y1.</summary>
        [System.Serializable]
        private class MenuFramesLayout
        {
            public float[] rect;
            public float standUpFps = 24f;
            public float loopFps = 12f;
            public float seatedFps = 12f;
        }

        private class MenuFrames
        {
            public Sprite[] seated, standUp, sitDown, idle;
            public MenuFramesLayout layout;
        }

        private static MenuFrames LoadMenuFrames(string fighterFolder)
        {
            string folder = fighterFolder + "/MenuFrames";
            string json = folder + "/Menu.json";
            if (!SceneFingerprint.Exists(json)) return null;
            var layout = JsonUtility.FromJson<MenuFramesLayout>(SceneFingerprint.Read(json));
            if (layout?.rect?.Length != 4) return null;
            SceneFingerprint.Folder(folder);                     // added or removed frames change the scene
            var paths = AssetDatabase.FindAssets("t:Texture2D", new[] { folder })
                .Select(AssetDatabase.GUIDToAssetPath)
                .OrderBy(path => path, System.StringComparer.Ordinal)
                .ToArray();
            PrepareCharacterSprites(paths, 100f, new Vector2(0.5f, 0f));      // new frames: one batch, one atlas pack
            Sprite[] Group(string prefix) => paths
                .Where(path => Path.GetFileName(path).StartsWith(prefix + "_"))
                .Select(path => ImportCharacterSprite(path, 100f, new Vector2(0.5f, 0f)))
                .Where(sprite => sprite != null)
                .ToArray();
            // The loop while not picked is Seated_ for the fighters on the benches, Wait_ for one who stands (AQUASTAR).
            var waiting = Group("Seated");
            if (waiting.Length == 0) waiting = Group("Wait");
            var frames = new MenuFrames { seated = waiting, standUp = Group("StandUp"), sitDown = Group("SitDown"), idle = Group("Idle"), layout = layout };
            if (frames.standUp.Length == 0) return null;
            // Drawn by UI Images, which show the whole sprite rectangle: no tight packing (neighbours would show).
            EnsureFrameAtlas(folder, tightPacking: false);
            return frames;
        }

        /// <summary>
        /// Packs a folder of character frames into a Sprite Atlas next to it ({folder}.spriteatlasv2), compressed.
        /// Each frame is otherwise its own uncompressed texture, mostly empty space; packed and compressed they take
        /// a fraction of the memory. The frame files themselves don't change. Settings are re-applied on every
        /// regenerate (edit them here, not on the atlas asset). Tight packing trims each frame to its outline:
        /// right for SpriteRenderers, but not for UI Images.
        /// </summary>
        private static void EnsureFrameAtlas(string folder, bool tightPacking)
        {
            string path = folder + ".spriteatlasv2";
            if (!File.Exists(path))
            {
                var asset = new SpriteAtlasAsset();
                asset.Add(new Object[] { AssetDatabase.LoadAssetAtPath<DefaultAsset>(folder) });
                SpriteAtlasAsset.Save(asset, path);
                AssetDatabase.ImportAsset(path);
            }
            if (!(AssetImporter.GetAtPath(path) is SpriteAtlasImporter importer))
            {
                Debug.LogWarning($"Could not set up the sprite atlas {path}.");
                return;
            }
            // Only touch the atlas when a setting differs: writing them marks it changed and Unity repacks every frame
            // (the slow "Packing Sprite Atlases" / "Generating Atlas Masks"). New or re-rendered frames repack it on
            // their own: the atlas watches its folder.
            bool changed = false;
            if (!importer.includeInBuild) { importer.includeInBuild = true; changed = true; }
            var packing = importer.packingSettings;
            if (packing.blockOffset != 1 || packing.padding != 4 || packing.enableRotation || packing.enableTightPacking != tightPacking)
            {
                importer.packingSettings = new SpriteAtlasPackingSettings
                {
                    blockOffset = 1, padding = 4, enableRotation = false, enableTightPacking = tightPacking,
                };
                changed = true;
            }
            var texture = importer.textureSettings;
            if (texture.readable || texture.generateMipMaps || !texture.sRGB || texture.filterMode != FilterMode.Bilinear)
            {
                importer.textureSettings = new SpriteAtlasTextureSettings
                {
                    readable = false, generateMipMaps = false, sRGB = true, filterMode = FilterMode.Bilinear,
                };
                changed = true;
            }
            var platform = importer.GetPlatformSettings("DefaultTexturePlatform");
            if (platform.maxTextureSize != 8192 || platform.format != TextureImporterFormat.Automatic ||
                platform.textureCompression != TextureImporterCompression.CompressedHQ)
            {
                platform.maxTextureSize = 8192;
                platform.format = TextureImporterFormat.Automatic;
                platform.textureCompression = TextureImporterCompression.CompressedHQ;   // BC7 on desktop
                importer.SetPlatformSettings(platform);
                changed = true;
            }
            if (changed) importer.SaveAndReimport();
        }

        private static Vector4 V4(float[] a) => new Vector4(a[0], a[1], a[2], a[3]);

        private static readonly string[] PlaceholderModes =
        {
            "EASY", "MEDIUM", "HARD"
        };

        private static Font _font;

        // Every scene: its name, its Build method (by name, for its fingerprint) and the method itself.
        private static readonly (string scene, string method, System.Action build)[] Builders =
        {
            (SceneNames.Intro, nameof(BuildIntro), BuildIntro),
            (SceneNames.MainMenu, nameof(BuildMainMenu), BuildMainMenu),
            (SceneNames.CharacterSelect, nameof(BuildCharacterSelect), BuildCharacterSelect),
            (SceneNames.ModeSelect, nameof(BuildModeSelect), BuildModeSelect),
            (SceneNames.Gameplay, nameof(BuildGameplay), BuildGameplay),
            (SceneNames.Campaign, nameof(BuildCampaign), BuildCampaign),
            (SceneNames.Versus, nameof(BuildVersus), BuildVersus),
        };

        /// <summary>
        /// Rebuilds only the scenes whose code or assets changed since they were last generated (see
        /// SceneFingerprint); the others are left untouched, including any edits made to them by hand.
        /// </summary>
        [MenuItem("Rogue Protocol/Generate Menu Scenes", priority = 0)]
        public static void Generate() => GenerateScenes(force: false);

        /// <summary>Rebuilds every scene, changed or not.</summary>
        [MenuItem("Rogue Protocol/Force Rebuild All Scenes", priority = 1)]
        public static void GenerateAll() => GenerateScenes(force: true);

        /// <summary>Scenes can't be built (or saved) while the game runs: says so and refuses in Play mode.</summary>
        private static bool CanBuild()
        {
            if (!EditorApplication.isPlayingOrWillChangePlaymode) return true;
            EditorUtility.DisplayDialog("Rogue Protocol", "Stop Play mode first: scenes can't be rebuilt while the game is running.", "OK");
            return false;
        }

        private static void GenerateScenes(bool force)
        {
            if (!CanBuild() || !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            CreateMissingStages();

            var todo = Builders.Where(b => force || !SceneFingerprint.IsUpToDate(b.scene, PathFor(b.scene), b.method))
                .ToArray();
            if (todo.Length == 0)
            {
                SyncBuildSettings();
                Debug.Log("Rogue Protocol: every scene is up to date; nothing was regenerated.");
                return;
            }
            var replaced = todo.Where(b => File.Exists(PathFor(b.scene))).Select(b => b.scene).ToArray();
            if (replaced.Length > 0 &&
                !EditorUtility.DisplayDialog(force ? "Rebuild all scenes?" : "Rebuild changed scenes?",
                    (force ? "These scenes will be replaced:\n\n" : "These scenes changed and will be replaced:\n\n") +
                    string.Join("\n", replaced) +
                    (force ? "" : "\n\nThe other scenes are up to date and stay as they are."),
                    "Rebuild", "Cancel"))
            {
                return;
            }

            Directory.CreateDirectory(SceneFolder);
            foreach (var b in todo) BuildAndRecord(b.scene, b.method, b.build);
            SyncBuildSettings();
            AssetDatabase.SaveAssets();
            EditorSceneManager.OpenScene(PathFor(todo[0].scene));
            Debug.Log("Rogue Protocol: rebuilt " + string.Join(", ", todo.Select(b => b.scene)) +
                      (todo.Length < Builders.Length ? $" ({Builders.Length - todo.Length} up to date, left as they were)." : "."));
        }

        // For the Scene Status window.
        /// <summary>The scenes the generator builds, in build order: name and Build method.</summary>
        public static IEnumerable<(string scene, string method)> GeneratedScenes => Builders.Select(b => (b.scene, b.method));
        public static string ScenePath(string sceneName) => PathFor(sceneName);
        /// <summary>Rebuilds one scene now (changed or not).</summary>
        public static void RebuildScene(string sceneName) => RegenerateOne(sceneName);

        /// <summary>Builds one scene and records its fingerprint (what it was built from).</summary>
        private static void BuildAndRecord(string sceneName, string method, System.Action build)
        {
            _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            SceneFingerprint.BeginBuild();
            build();
            SceneFingerprint.Record(sceneName, PathFor(sceneName), method);
        }

        // ---------- Scenes ----------

        [MenuItem("Rogue Protocol/Regenerate Single Scene/01 Intro")]
        public static void GenerateIntroOnly() => RegenerateOne(SceneNames.Intro);

        [MenuItem("Rogue Protocol/Regenerate Single Scene/02 Main Menu")]
        public static void GenerateMainMenuOnly() => RegenerateOne(SceneNames.MainMenu);

        [MenuItem("Rogue Protocol/Regenerate Single Scene/03 Character Select")]
        public static void GenerateCharacterSelectOnly() => RegenerateOne(SceneNames.CharacterSelect);

        [MenuItem("Rogue Protocol/Regenerate Single Scene/04 Mode Select")]
        public static void GenerateModeSelectOnly() => RegenerateOne(SceneNames.ModeSelect);

        [MenuItem("Rogue Protocol/Regenerate Single Scene/05 Training")]
        public static void GenerateGameplayOnly() => RegenerateOne(SceneNames.Gameplay);

        [MenuItem("Rogue Protocol/Regenerate Single Scene/06 Campaign")]
        public static void GenerateCampaignOnly() => RegenerateOne(SceneNames.Campaign);

        [MenuItem("Rogue Protocol/Regenerate Single Scene/07 Versus")]
        public static void GenerateVersusOnly() => RegenerateOne(SceneNames.Versus);

        /// <summary>Back to the start of the campaign on this computer: only the first enemy open.</summary>
        [MenuItem("Rogue Protocol/Reset Campaign Progress")]
        public static void ResetCampaignProgress()
        {
            CampaignRoster.ResetProgress();
            Debug.Log("Rogue Protocol: campaign progress reset (only " + CampaignRoster.Ranks[0].Name + " is open).");
        }

        private const string StageFolder = "Assets/Scenes/Campaign";

        // Placeholder colour of each stage, GRUNT to GENERAL: cool and dim at the bottom of the chain, hot at the top.
        private static readonly Color[] StageTints =
        {
            new Color(0.35f, 0.85f, 0.45f), // GRUNT       green
            new Color(0.20f, 0.85f, 0.80f), // SOLDIER     teal
            new Color(0.25f, 0.55f, 1.00f), // CORPORAL    blue
            new Color(0.55f, 0.35f, 1.00f), // SERGEANT    violet
            new Color(0.95f, 0.30f, 0.90f), // LIEUTENANT  magenta
            new Color(1.00f, 0.65f, 0.15f), // CAPTAIN     amber
            new Color(1.00f, 0.35f, 0.15f), // COMMANDER   orange
            new Color(1.00f, 0.12f, 0.18f), // GENERAL     red
        };

        /// <summary>
        /// Creates the campaign stage scenes that don't exist yet (Assets/Scenes/Campaign/Stage_N_RANK), one per enemy,
        /// and adds them to Build Settings. Existing stages are never touched, so art added to them by hand stays.
        /// </summary>
        [MenuItem("Rogue Protocol/Create Missing Campaign Stages", priority = 20)]
        public static void CreateMissingStagesMenu()
        {
            int made = CreateMissingStages();
            SyncBuildSettings();
            AssetDatabase.SaveAssets();
            Debug.Log(made > 0 ? $"Rogue Protocol: created {made} campaign stage scene(s) in {StageFolder}."
                              : "Rogue Protocol: every campaign stage already exists.");
        }

        private static int CreateMissingStages()
        {
            Directory.CreateDirectory(StageFolder);
            var unlit = AssetDatabase.LoadAssetAtPath<Material>(UnlitSpriteMaterial);
            int made = 0;
            for (int i = 0; i < CampaignRoster.Count; i++)
            {
                string name = CampaignRoster.StageScene(i);
                string path = $"{StageFolder}/{name}.unity";
                if (File.Exists(path)) continue;

                // Made next to whatever is open, then closed: the scenes the user has open stay as they are.
                var stageScene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
                var root = new GameObject(name);
                SceneManager.MoveGameObjectToScene(root, stageScene);
                var so = new SerializedObject(root.AddComponent<CampaignStage>());
                so.FindProperty("rankIndex").intValue = i;
                so.FindProperty("tint").colorValue = StageTints[i % StageTints.Length];
                so.FindProperty("tintStrength").floatValue = 0.07f;
                so.FindProperty("material").objectReferenceValue = unlit;
                so.ApplyModifiedPropertiesWithoutUndo();
                root.SetActive(false);                // TrainingSetup switches it on once it's connected
                EditorSceneManager.SaveScene(stageScene, path);
                EditorSceneManager.CloseScene(stageScene, true);
                made++;
            }
            return made;
        }

        /// <summary>Build Settings = every scene in SceneNames.BuildOrder that exists, in that order, then the
        /// fighters' training kit scenes and the campaign stage scenes (both loaded by name next to the arena).</summary>
        private static void SyncBuildSettings()
        {
            var kits = Directory.Exists(KitFolder)
                ? Directory.GetFiles(KitFolder, "Kit_*.unity").Select(p => p.Replace('\\', '/'))
                    .OrderBy(p => p, System.StringComparer.Ordinal)
                : Enumerable.Empty<string>();
            var stages = Enumerable.Range(0, CampaignRoster.Count)
                .Select(i => $"{StageFolder}/{CampaignRoster.StageScene(i)}.unity")
                .Where(File.Exists);
            EditorBuildSettings.scenes = SceneNames.BuildOrder
                .Where(n => File.Exists(PathFor(n)))
                .Select(PathFor)
                .Concat(kits)
                .Concat(stages)
                .Select(p => new EditorBuildSettingsScene(p, true))
                .ToArray();
        }

        /// <summary>Always rebuilds the one scene (changed or not).</summary>
        private static void RegenerateOne(string sceneName)
        {
            if (!CanBuild() || !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            var b = Builders.First(x => x.scene == sceneName);
            Directory.CreateDirectory(SceneFolder);
            BuildAndRecord(b.scene, b.method, b.build);
            SyncBuildSettings();          // a new scene joins the build
            AssetDatabase.SaveAssets();
            EditorSceneManager.OpenScene(PathFor(sceneName));
            Debug.Log($"Rogue Protocol: {sceneName} regenerated.");
        }

        private const string MainMenuBackgroundPath = "Assets/Art/UI/MainMenuBackground.png";
        // The difficulty screen's threat-analysis room (the user's art; 2x upscale of
        // SourceArt/Backgrounds/ModeSelectBackground_1376.png by Tools/upscale_art.py).
        private const string ModeSelectBackgroundPath = "Assets/Art/UI/ModeSelectBackground.png";

        /// <summary>
        /// Full-screen image behind the UI that covers the screen at any aspect ratio
        /// (crops edges rather than stretching). Must be created before other UI so it draws first.
        /// Returns the image's transform (null if missing): UI parented to it with fractional
        /// anchors stays locked to the same spot in the artwork at any resolution.
        /// </summary>
        private static Transform CreateFullscreenBackground(Transform canvas, string spritePath)
        {
            // Full-screen art: no block compression (it smears the fog gradients and neon).
            if (AssetImporter.GetAtPath(spritePath) is TextureImporter bgImporter &&
                (bgImporter.textureCompression != TextureImporterCompression.Uncompressed ||
                 bgImporter.maxTextureSize < 4096))
            {
                bgImporter.textureCompression = TextureImporterCompression.Uncompressed;
                bgImporter.maxTextureSize = 4096;
                bgImporter.SaveAndReimport();
            }
            var sprite = LoadSprite(spritePath);
            if (sprite == null)
            {
                Debug.LogWarning($"Background not found at {spritePath}; using plain color.");
                return null;
            }

            var go = new GameObject("Background", typeof(RectTransform));
            go.transform.SetParent(canvas, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(1920, 1080);

            var image = go.AddComponent<Image>();
            image.sprite = sprite;
            image.raycastTarget = false;

            var fitter = go.AddComponent<AspectRatioFitter>();
            fitter.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
            fitter.aspectRatio = sprite.rect.width / sprite.rect.height;
            return go.transform;
        }

        private const string IntroBackgroundPath = "Assets/Art/UI/IntroBackground.png";

        private static void BuildIntro()
        {
            var (scene, canvas) = NewMenuScene();

            // The title and button labels are painted into the artwork, so the
            // buttons are invisible hit areas placed over that text.
            var frame = CreateFullscreenBackground(canvas, IntroBackgroundPath);
            if (frame != null)
            {
                // Fractions of the image (0,0 = bottom-left, 1,1 = top-right).
                var start = CreateHotspot(frame, "StartGameButton", new Vector2(0.410f, 0.226f), new Vector2(0.590f, 0.274f));
                var settings = CreateHotspot(frame, "SettingsButton", new Vector2(0.432f, 0.172f), new Vector2(0.568f, 0.218f));
                var exit = CreateHotspot(frame, "ExitButton", new Vector2(0.465f, 0.120f), new Vector2(0.535f, 0.166f));

                var menu = new GameObject("IntroMenu").AddComponent<IntroMenu>();
                Assign(menu, "startButton", start);
                Assign(menu, "settingsButton", settings);
                Assign(menu, "exitButton", exit);
                Assign(menu, "settingsFont", AssetDatabase.LoadAssetAtPath<Font>(MonoFontPath));

                AddIntroEffects(canvas, frame);
                AddMenuMusic();
                AddOpeningSequence(canvas, frame);

                // Menu sounds and rain ambience.
                var hover = LoadClip("UiHover");
                var click = LoadClip("UiClick");
                foreach (var b in new[] { start, settings, exit })
                    b.gameObject.AddComponent<RogueProtocol.Audio.UiSound>().Configure(hover, click);
                var ambience = new GameObject("RainAmbience", typeof(AudioSource));
                ambience.AddComponent<RogueProtocol.Audio.AmbientLoop>().Configure(LoadClip("RainAmbience"), 0.3f);
            }
            else
            {
                Debug.LogWarning($"Intro background not found at {IntroBackgroundPath}; using plain layout.");
                CreateText(canvas, "Title", "ROGUE PROTOCOL", 110, Cyan, new Vector2(0, 180), new Vector2(1400, 160));
                var start = CreateButton(canvas, "StartButton", "START GAME", new Vector2(0, -100));
                var settings = CreateButton(canvas, "SettingsButton", "SETTINGS", new Vector2(0, -220));
                var exit = CreateButton(canvas, "ExitButton", "EXIT", new Vector2(0, -340));

                var menu = new GameObject("IntroMenu").AddComponent<IntroMenu>();
                Assign(menu, "startButton", start);
                Assign(menu, "settingsButton", settings);
                Assign(menu, "exitButton", exit);
            }

            Save(scene, SceneNames.Intro);
        }

        private const string FxFolder = "Assets/Art/FX/";

        /// <summary>
        /// Ambient effects for the title screen, driven by IntroAnimator.
        /// Glows are children of the artwork (they move with its drift); rain, vignette,
        /// scanlines and lightning are full-screen layers above it. None block clicks.
        /// </summary>
        private static void AddIntroEffects(Transform canvas, Transform art)
        {
            var glowSprite = LoadSprite(FxFolder + "Glow.png");

            // Neon glow behind the painted ROGUE PROTOCOL title.
            var titleGlow = CreateFractionImage(art, "TitleGlow",
                (new Vector2(0.24f, 0.40f), new Vector2(0.76f, 0.72f)));
            titleGlow.sprite = glowSprite;
            titleGlow.color = new Color(0.25f, 0.85f, 1f, 0f);
            titleGlow.transform.SetAsFirstSibling();

            // Breathing glow behind the painted START GAME label.
            var startPulse = CreateFractionImage(art, "StartPulse",
                (new Vector2(0.38f, 0.205f), new Vector2(0.62f, 0.295f)));
            startPulse.sprite = glowSprite;
            startPulse.color = new Color(1f, 0.25f, 0.45f, 0f);
            startPulse.transform.SetSiblingIndex(1);

            AddCityLife(art, glowSprite);

            // Low fog drifting across the lower part of the city.
            var fog = CreateFullscreenRaw(canvas, "Fog", LoadRepeatingTexture(FxFolder + "Fog.png"),
                new Rect(0, 0, 1.3f, 1f), new Color(1f, 1f, 1f, 0.16f));
            FitFraction(fog.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 0.6f));

            // Rain in three depths. Tiles are square on screen (512, 768, 1536 px), and the
            // scroll speed's x/y ratio matches the streaks' 14 degree slant. A screen-space
            // mask thins the rain over the menu and title.
            var rainMat = GetOrCreateMaterial("RainScreenMasked", "RogueProtocol/UI/ScreenMasked",
                m => m.SetTexture("_ScreenMask", LoadClampTexture(FxFolder + "RainScreenMask.png")));
            var rainFar = CreateFullscreenRaw(canvas, "RainFar", LoadRepeatingTexture(FxFolder + "RainFar.png"),
                new Rect(0, 0, 3.75f, 2.1f), new Color(1f, 1f, 1f, 0.45f));
            var rainMid = CreateFullscreenRaw(canvas, "RainMid", LoadRepeatingTexture(FxFolder + "RainMid.png"),
                new Rect(0, 0, 2.5f, 1.4f), new Color(1f, 1f, 1f, 0.45f));
            var rainNear = CreateFullscreenRaw(canvas, "RainNear", LoadRepeatingTexture(FxFolder + "RainNear.png"),
                new Rect(0, 0, 1.25f, 0.7f), new Color(1f, 1f, 1f, 0.38f));
            rainFar.material = rainMid.material = rainNear.material = rainMat;

            var vignette = CreateFractionImage(canvas, "Vignette", (Vector2.zero, Vector2.one));
            vignette.sprite = LoadSprite(FxFolder + "Vignette.png");

            var scanlines = CreateFullscreenRaw(canvas, "Scanlines",
                LoadRepeatingTexture(FxFolder + "Scanlines.png", FilterMode.Point),
                new Rect(0, 0, 1f, 270f), new Color(1f, 1f, 1f, 0.12f));

            // Lightning lights up the sky only (gradient fading out above the road), behind the UI.
            var lightning = CreateFractionImage(art, "Lightning", (new Vector2(0f, 0.35f), Vector2.one));
            lightning.sprite = LoadSprite(FxFolder + "SkyFlash.png");
            lightning.color = new Color(0.6f, 0.75f, 1f, 0f);
            lightning.transform.SetSiblingIndex(art.Find("CityLife").GetSiblingIndex() + 1); // above city life, below the buttons

            var animator = new GameObject("IntroAnimator").AddComponent<IntroAnimator>();
            var so = new SerializedObject(animator);
            so.FindProperty("background").objectReferenceValue = art;
            so.FindProperty("titleGlow").objectReferenceValue = titleGlow;
            so.FindProperty("startPulse").objectReferenceValue = startPulse;
            var layers = new[] { rainFar, rainMid, rainNear, fog };
            var speeds = new[]
            {
                new Vector2(0.25f, 1.0f), new Vector2(0.32f, 1.3f), new Vector2(0.31f, 1.25f), new Vector2(0.008f, 0f),
            };
            var layersProp = so.FindProperty("rainLayers");
            var speedsProp = so.FindProperty("rainSpeeds");
            layersProp.arraySize = speedsProp.arraySize = layers.Length;
            for (int i = 0; i < layers.Length; i++)
            {
                layersProp.GetArrayElementAtIndex(i).objectReferenceValue = layers[i];
                speedsProp.GetArrayElementAtIndex(i).vector2Value = speeds[i];
            }
            so.FindProperty("scanlines").objectReferenceValue = scanlines;
            so.FindProperty("lightning").objectReferenceValue = lightning;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        // Neon signs in the intro artwork (fractions of the image) and their glow colors.
        private static readonly (Vector2 min, Vector2 max, Color color)[] IntroSigns =
        {
            (new Vector2(0.060f, 0.700f), new Vector2(0.155f, 1.000f), new Color(0.2f, 0.9f, 1f)),   // GEN-CORP logo
            (new Vector2(0.000f, 0.390f), new Vector2(0.065f, 0.770f), new Color(1f, 0.3f, 0.8f)),   // left pink panel
            (new Vector2(0.060f, 0.230f), new Vector2(0.140f, 0.670f), new Color(0.2f, 0.9f, 1f)),   // left cyan panel
            (new Vector2(0.268f, 0.450f), new Vector2(0.308f, 0.720f), new Color(1f, 0.3f, 0.8f)),   // center-left billboard
            (new Vector2(0.727f, 0.460f), new Vector2(0.772f, 0.675f), new Color(1f, 0.3f, 0.7f)),   // center-right billboard
            (new Vector2(0.810f, 0.660f), new Vector2(0.912f, 0.850f), new Color(0.2f, 0.9f, 1f)),   // CYBERNETIC ENHANCEMENT
            (new Vector2(0.815f, 0.835f), new Vector2(0.895f, 1.000f), new Color(1f, 0.3f, 0.8f)),   // top-right billboard
            (new Vector2(0.832f, 0.320f), new Vector2(0.900f, 0.640f), new Color(0.2f, 0.9f, 1f)),   // right hologram
            (new Vector2(0.925f, 0.370f), new Vector2(0.995f, 0.965f), new Color(1f, 0.2f, 0.25f)),  // red vertical sign
        };

        private const string IntroCarsFolder = "Assets/Art/UI/IntroCars/";

        // Hover-car traffic. Paths are quadratic curves in fractions of the image
        // (from, bend, to). Lanes avoid the painted title and menu. Scales fake depth:
        // cars shrink and fade into the haze as they fly away, or grow as they approach.
        private static readonly (string file, Vector2 from, Vector2 bend, Vector2 to, float seconds,
            float offset, Vector2 scale, float ease, float alpha)[] IntroCars =
        {
            // Close car sweeping in from the left and banking away between the left towers.
            ("HoverCarA", new Vector2(-0.10f, 0.40f), new Vector2(0.14f, 0.50f), new Vector2(0.25f, 0.70f), 9f, 0.10f,
                new Vector2(1.25f, 0.30f), 0.75f, 1f),
            // Distant car appearing out of the haze on the right and rushing past the camera.
            ("HoverCarB", new Vector2(0.72f, 0.66f), new Vector2(0.86f, 0.62f), new Vector2(1.15f, 0.42f), 7f, 0.55f,
                new Vector2(0.25f, 1.35f), 1.8f, 1f),
            // High lane: slow traffic crossing the sky above the skyline, right to left.
            ("HoverCarA", new Vector2(1.08f, 0.86f), new Vector2(0.50f, 0.79f), new Vector2(-0.08f, 0.88f), 19f, 0.30f,
                new Vector2(0.55f, 0.55f), 1f, 0.9f),
            // Far lane, left to right, small and hazy.
            ("HoverCarB", new Vector2(-0.06f, 0.77f), new Vector2(0.40f, 0.73f), new Vector2(1.06f, 0.80f), 26f, 0.80f,
                new Vector2(0.4f, 0.4f), 1f, 0.8f),
            // Car leaving the left skyline and diving toward the camera on the lower left.
            ("HoverCarB", new Vector2(0.20f, 0.74f), new Vector2(0.10f, 0.62f), new Vector2(-0.15f, 0.46f), 8f, 0.25f,
                new Vector2(0.28f, 1.2f), 1.7f, 1f),
            // Right side, receding up into the towers.
            ("HoverCarA", new Vector2(1.12f, 0.36f), new Vector2(0.86f, 0.42f), new Vector2(0.76f, 0.72f), 10f, 0.70f,
                new Vector2(1.15f, 0.30f), 0.75f, 1f),
        };

        // Size of a hover car at scale 1, in canvas units (sprite is 384x128).
        private static readonly Vector2 HoverCarSize = new Vector2(180f, 60f);

        // Red warning lights on the central tower.
        private static readonly Vector2[] TowerLights =
        {
            new Vector2(0.471f, 0.804f), new Vector2(0.535f, 0.811f),
            new Vector2(0.501f, 0.694f), new Vector2(0.438f, 0.738f),
        };

        /// <summary>
        /// Moving and blinking details layered onto the intro artwork: buzzing neon signs,
        /// tower warning lights, flying cars and road traffic. All are children of the art
        /// so they stay pinned to it while it drifts.
        /// </summary>
        private static void AddCityLife(Transform art, Sprite glowSprite)
        {
            var life = new GameObject("CityLife", typeof(RectTransform));
            life.transform.SetParent(art, false);
            FitFraction(life.GetComponent<RectTransform>(), Vector2.zero, Vector2.one);
            life.transform.SetSiblingIndex(2); // above the art's glows, below the buttons

            var artTexture = art.GetComponent<Image>().sprite.texture;
            AddWetGround(art, artTexture);
            AddSignGlitches(life.transform, artTexture);
            AddNeonCharacters(life.transform, artTexture);

            for (int i = 0; i < IntroSigns.Length; i++)
            {
                var s = IntroSigns[i];
                var sign = CreateFractionImage(life.transform, $"SignGlow_{i}", (s.min, s.max));
                sign.sprite = glowSprite;
                sign.color = new Color(s.color.r, s.color.g, s.color.b, 0f);
                // Most signs hum steadily; a couple are "broken" and stutter more often.
                sign.gameObject.AddComponent<NeonFlicker>()
                    .Configure(Random.Range(0.14f, 0.24f), i % 4 == 1 ? 0.5f : Random.Range(0.04f, 0.12f));
            }

            for (int i = 0; i < TowerLights.Length; i++)
            {
                var p = TowerLights[i];
                var light = CreateFractionImage(life.transform, $"TowerLight_{i}",
                    (p - new Vector2(0.008f, 0.014f), p + new Vector2(0.008f, 0.014f)));
                light.sprite = glowSprite;
                light.color = new Color(1f, 0.15f, 0.15f, 0f);
                light.gameObject.AddComponent<BlinkLight>().Configure(1.8f, i * 0.23f);
            }

            // Hover cars with a speed-stretched light trail behind them.
            var trailSprite = LoadSprite(FxFolder + "CarTrail.png");
            for (int i = 0; i < IntroCars.Length; i++)
            {
                var c = IntroCars[i];
                var sprite = LoadSprite($"{IntroCarsFolder}{c.file}.png");
                var img = CreateMoverImage(life.transform, $"FlyingCar_{i}", sprite, HoverCarSize, Color.white);

                var trail = CreateMoverImage(img.transform, "Trail", trailSprite, new Vector2(0f, 26f),
                    new Color(0.75f, 0.9f, 1f));
                var trt = trail.rectTransform;
                trt.anchorMin = trt.anchorMax = new Vector2(0.04f, 0.47f); // at the tail-light
                trt.pivot = new Vector2(1f, 0.5f);
                trt.anchoredPosition = Vector2.zero;

                // Head/tail-light glows so the car reads as lights even when small and far.
                var head = CreateMoverImage(img.transform, "HeadGlow", glowSprite, new Vector2(46f, 28f),
                    new Color(0.85f, 0.95f, 1f));
                head.rectTransform.anchorMin = head.rectTransform.anchorMax = new Vector2(0.96f, 0.42f);
                var tail = CreateMoverImage(img.transform, "TailGlow", glowSprite, new Vector2(34f, 24f),
                    new Color(1f, 0.15f, 0.2f));
                tail.rectTransform.anchorMin = tail.rectTransform.anchorMax = new Vector2(0.045f, 0.5f);

                img.gameObject.AddComponent<FlyingCar>()
                    .Configure(c.from, c.bend, c.to, c.seconds, c.offset, c.scale, c.ease, c.alpha, trt,
                        new Graphic[] { head, tail });
            }

            var lights = LoadSprite(FxFolder + "CarLights.png");
            var vanish = new Vector2(0.512f, 0.36f); // where the bridge road meets the horizon
            // Tail-lights driving away (fast near the camera, slowing into the distance).
            for (int i = 0; i < 3; i++)
            {
                var img = CreateMoverImage(life.transform, $"TailLights_{i}", lights, new Vector2(64, 24),
                    new Color(1f, 0.15f, 0.2f));
                img.gameObject.AddComponent<AnchorPathMover>()
                    .Configure(new Vector2(0.56f, -0.05f), vanish + new Vector2(0.004f, 0f), 7f, i / 3f,
                        new Vector2(1.6f, 0.12f), 0.45f, 0.9f);
            }
            // Headlights coming toward the camera (slow far away, rushing past up close).
            for (int i = 0; i < 2; i++)
            {
                var img = CreateMoverImage(life.transform, $"Headlights_{i}", lights, new Vector2(64, 24),
                    new Color(0.85f, 0.95f, 1f));
                img.gameObject.AddComponent<AnchorPathMover>()
                    .Configure(vanish - new Vector2(0.004f, 0f), new Vector2(0.44f, -0.08f), 6f, 0.2f + i * 0.5f,
                        new Vector2(0.12f, 1.8f), 2.2f, 0.95f);
            }
        }

        // Wet areas of the intro art (fractions) where raindrop ripples land.
        private static readonly Vector4[] RippleAreas =
        {
            new Vector4(0.32f, 0.00f, 0.78f, 0.10f), // bridge road, near
            new Vector4(0.36f, 0.00f, 0.70f, 0.06f), // (listed twice: most visible rain lands up close)
            new Vector4(0.46f, 0.30f, 0.55f, 0.36f), // bridge road, far
            new Vector4(0.13f, 0.02f, 0.30f, 0.20f), // left street
            new Vector4(0.70f, 0.05f, 0.84f, 0.24f), // right ground
        };

        /// <summary>
        /// Shimmering reflections on the wet road and streets (the bottom 40% of the art
        /// redrawn through a wobble shader, masked to the wet areas), plus raindrop ripples.
        /// </summary>
        private static void AddWetGround(Transform art, Texture artTexture)
        {
            var region = new Rect(0f, 0f, 1f, 0.40f);
            var mat = GetOrCreateMaterial("WetShimmer", "RogueProtocol/UI/WetShimmer", m =>
            {
                m.SetTexture("_WetMask", LoadClampTexture(FxFolder + "WetMask.png"));
                m.SetTexture("_Noise", LoadRepeatingTexture(FxFolder + "Noise.png"));
                m.SetVector("_Region", new Vector4(region.x, region.y, region.width, region.height));
                m.SetFloat("_Strength", 0.006f);
                m.SetFloat("_Speed", 0.25f);
                m.SetFloat("_Sparkle", 0.7f);
            });
            var wet = CreateFullscreenRaw(art, "WetShimmer", artTexture, region, Color.white);
            FitFraction(wet.rectTransform, region.min, region.max);
            wet.material = mat;
            wet.transform.SetAsFirstSibling();

            var ripples = new GameObject("RainRipples", typeof(RectTransform));
            ripples.transform.SetParent(art, false);
            FitFraction(ripples.GetComponent<RectTransform>(), Vector2.zero, Vector2.one);
            ripples.transform.SetSiblingIndex(1);
            ripples.AddComponent<RainRipples>().Configure(LoadSprite(FxFolder + "Ripple.png"), RippleAreas);
        }

        /// <summary>Glitch bursts and a rolling refresh bar on the digital billboards.</summary>
        private static void AddSignGlitches(Transform parent, Texture artTexture)
        {
            var bar = LoadSprite(FxFolder + "Glow.png");
            // Every sign except the last one (the red neon tube sign, which flickers per character).
            for (int i = 0; i < IntroSigns.Length - 1; i++)
            {
                var s = IntroSigns[i];
                var go = new GameObject($"SignGlitch_{i}", typeof(RectTransform));
                go.transform.SetParent(parent, false);
                FitFraction(go.GetComponent<RectTransform>(), s.min, s.max);
                var uv = new Rect(s.min, s.max - s.min);
                var tint = new Color(s.color.r, s.color.g, s.color.b, 0.10f);
                go.AddComponent<SignGlitch>().Configure(artTexture, uv, bar, tint, i == 7 ? 1.6f : 1f);
            }
        }

        // Characters of the red vertical neon sign, in intro-art pixels (1024x572): x0, y0, x1, y1 (top-down).
        private static readonly Vector4[] NeonChars =
        {
            new Vector4(963, 42, 998, 80), new Vector4(963, 80, 998, 120),
            new Vector4(963, 120, 998, 160), new Vector4(963, 160, 998, 194),
            new Vector4(968, 202, 1006, 240), new Vector4(968, 240, 1006, 276),
            new Vector4(968, 276, 1006, 312), new Vector4(968, 312, 1006, 346),
        };

        private const string RevealFolder = "Assets/Art/UI/IntroReveal/";

        // Text-free patches over the painted title, year and menu (intro-art pixels: x0, y0, x1, y1, top-down).
        private static readonly Vector4 TitleCoverPx = new Vector4(272, 177, 753, 323);
        private static readonly Vector4 YearCoverPx = new Vector4(402, 287, 623, 356);
        private static readonly Vector4 MenuCoverPx = new Vector4(397, 387, 628, 526);

        private static (Vector2 min, Vector2 max) PxToFraction(Vector4 px) =>
            (new Vector2(px.x / 1024f, 1f - px.w / 572f), new Vector2(px.z / 1024f, 1f - px.y / 572f));

        private static readonly string[] BootText =
        {
            "NEO-TOKYO CITYNET // NODE 7-B // 2099",
            "> BIO-ENHANCEMENT PROTOCOL ...... LOADED",
            "> NEURAL LINK INTEGRITY ......... 98.2%",
            "WARNING: ROGUE PROTOCOL DETECTED",
        };

        /// <summary>
        /// Opening animation on first launch: boot screen, city reveal, title power-on.
        /// Builds the overlays it needs and wires them to an IntroSequence.
        /// </summary>
        private static void AddOpeningSequence(Transform canvas, Transform art)
        {
            var artTexture = art.GetComponent<Image>().sprite.texture;

            // Covers that hide the painted text until it powers on (on top of the art and city life).
            Image Cover(string file, Vector4 px)
            {
                var img = CreateFractionImage(art, $"{file}", PxToFraction(px));
                img.sprite = LoadSprite($"{RevealFolder}{file}.png");
                return img;
            }
            var titleCover = Cover("IntroTitleCover", TitleCoverPx);
            var yearCover = Cover("IntroYearCover", YearCoverPx);
            var menuCover = Cover("IntroMenuCover", MenuCoverPx);

            // Chromatic glitch slices on the title (also glitches now and then while idle).
            var titleRect = PxToFraction(new Vector4(290, 195, 735, 305));
            var glitchGo = new GameObject("TitleGlitch", typeof(RectTransform));
            glitchGo.transform.SetParent(art, false);
            FitFraction(glitchGo.GetComponent<RectTransform>(), titleRect.min, titleRect.max);
            var titleGlitch = glitchGo.AddComponent<SignGlitch>();
            titleGlitch.Configure(artTexture, new Rect(titleRect.min, titleRect.max - titleRect.min),
                null, Color.clear, 0.4f);

            var flash = CreateFractionImage(art, "TitleFlash",
                (titleRect.min - new Vector2(0.06f, 0.08f), titleRect.max + new Vector2(0.06f, 0.08f)));
            flash.sprite = LoadSprite(FxFolder + "Glow.png");
            flash.color = new Color(0.55f, 0.9f, 1f, 0f);

            // Out-of-focus copy of the (text-free) art, and a darkness layer, for the reveal.
            var blur = CreateFractionImage(art, "RevealBlur", (Vector2.zero, Vector2.one));
            blur.sprite = LoadSprite(RevealFolder + "IntroBackgroundBlur.png");
            var dark = CreateFractionImage(art, "RevealDark", (Vector2.zero, Vector2.one));
            dark.color = Color.black;
            flash.transform.SetAsLastSibling();

            // Click blocker until the menu is ready.
            var blocker = CreateFractionImage(canvas, "IntroInputBlocker", (Vector2.zero, Vector2.one));
            blocker.color = Color.clear;
            blocker.raycastTarget = true;

            // Boot screen.
            var bootGo = new GameObject("BootScreen", typeof(RectTransform));
            bootGo.transform.SetParent(canvas, false);
            FitFraction(bootGo.GetComponent<RectTransform>(), Vector2.zero, Vector2.one);
            var bootGroup = bootGo.AddComponent<CanvasGroup>();
            bootGroup.blocksRaycasts = true;
            var bootBg = bootGo.AddComponent<Image>();
            bootBg.color = new Color(0.01f, 0.02f, 0.03f);

            var font = AssetDatabase.LoadAssetAtPath<Font>("Assets/Art/Fonts/ShareTechMono-Regular.ttf") ?? _font;
            var lines = new Text[BootText.Length];
            for (int i = 0; i < BootText.Length; i++)
            {
                bool header = i == 0, warning = i == BootText.Length - 1;
                var line = CreateText(bootGo.transform, $"BootLine_{i}", BootText[i], warning ? 50 : 34,
                    warning ? new Color(1f, 0.22f, 0.32f) : header ? new Color(0.3f, 0.75f, 0.7f) : new Color(0.4f, 1f, 0.85f),
                    Vector2.zero, new Vector2(1600, 70));
                line.font = font;
                line.fontStyle = FontStyle.Normal;
                line.alignment = TextAnchor.MiddleLeft;
                var rt = line.rectTransform;
                rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0f, 1f);
                rt.anchoredPosition = new Vector2(170f, warning ? -560f : -330f - i * 62f);
                lines[i] = line;
            }

            var scan = CreateFullscreenRaw(bootGo.transform, "BootScanlines",
                LoadRepeatingTexture(FxFolder + "Scanlines.png", FilterMode.Point),
                new Rect(0, 0, 1f, 270f), new Color(1f, 1f, 1f, 0.25f));
            scan.transform.SetAsLastSibling();

            // Neon sign glows that switch on one by one.
            var signs = art.GetComponentsInChildren<NeonFlicker>(true);

            var seq = new GameObject("IntroSequence").AddComponent<IntroSequence>();
            var so = new SerializedObject(seq);
            so.FindProperty("boot").objectReferenceValue = bootGroup;
            SetArray(so.FindProperty("bootLines"), lines);
            so.FindProperty("animator").objectReferenceValue = Object.FindFirstObjectByType<IntroAnimator>();
            so.FindProperty("blurOverlay").objectReferenceValue = blur;
            so.FindProperty("darkOverlay").objectReferenceValue = dark;
            SetArray(so.FindProperty("signs"), signs);
            so.FindProperty("titleCover").objectReferenceValue = titleCover;
            so.FindProperty("yearCover").objectReferenceValue = yearCover;
            so.FindProperty("menuCover").objectReferenceValue = menuCover;
            so.FindProperty("titleGlitch").objectReferenceValue = titleGlitch;
            so.FindProperty("titleFlash").objectReferenceValue = flash;
            so.FindProperty("inputBlocker").objectReferenceValue = blocker;
            so.FindProperty("typeClick").objectReferenceValue = LoadClip("TypeClick");
            so.FindProperty("bootBeep").objectReferenceValue = LoadClip("BootBeep");
            so.FindProperty("glitchHit").objectReferenceValue = LoadClip("GlitchHit");
            so.FindProperty("neonPowerOn").objectReferenceValue = LoadClip("NeonPowerOn");
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetArray(SerializedProperty prop, Object[] items)
        {
            prop.arraySize = items.Length;
            for (int i = 0; i < items.Length; i++)
                prop.GetArrayElementAtIndex(i).objectReferenceValue = items[i];
        }

        private const string SfxFolder = "Assets/Audio/SFX/";

        /// <summary>A sound from Assets/Audio/SFX/Combat (Tools/make_combat_sfx.py).</summary>
        private static AudioClip CombatClip(string name) => LoadClip("Combat/" + name);

        private static AudioClip LoadClip(string name)
        {
            var clip = AssetDatabase.LoadAssetAtPath<AudioClip>($"{SfxFolder}{name}.wav");
            if (clip == null) Debug.LogWarning($"Sound missing: {SfxFolder}{name}.wav");
            return clip;
        }

        private const string MenuMusicPath = "Assets/Audio/IntroMusic.wav";

        /// <summary>Looping music that starts on the title screen and carries through the menus.</summary>
        private static void AddMenuMusic()
        {
            // Long music: stream it from disk, compressed, instead of decoding it all into memory.
            if (AssetImporter.GetAtPath(MenuMusicPath) is AudioImporter importer &&
                importer.defaultSampleSettings.loadType != AudioClipLoadType.Streaming)
            {
                var settings = importer.defaultSampleSettings;
                settings.loadType = AudioClipLoadType.Streaming;
                settings.compressionFormat = AudioCompressionFormat.Vorbis;
                settings.quality = 0.7f;
                importer.defaultSampleSettings = settings;
                importer.SaveAndReimport();
            }
            var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(MenuMusicPath);
            if (clip == null)
            {
                Debug.LogWarning($"Menu music not found at {MenuMusicPath}");
                return;
            }
            var go = new GameObject("MenuMusic", typeof(AudioSource));
            go.AddComponent<RogueProtocol.Audio.MenuMusic>().Configure(clip, 0.6f);
        }

        private const string CampaignMusicFolder = "Assets/Art/Campaign/Music";

        /// <summary>
        /// The campaign's music (every song in Assets/Art/Campaign/Music): starts on this screen and carries on, in a
        /// shuffled order, through the VS screen and the campaign's fights (CampaignMusic).
        /// </summary>
        private static void AddCampaignMusic()
        {
            var clips = new List<AudioClip>();
            if (AssetDatabase.IsValidFolder(CampaignMusicFolder))
            {
                foreach (var guid in AssetDatabase.FindAssets("t:AudioClip", new[] { CampaignMusicFolder }))
                {
                    string path = AssetDatabase.GUIDToAssetPath(guid);
                    if (path.Contains("BossTheme")) continue;       // a boss's own theme: played by its stage (CampaignStage)
                    // Long music: stream it from disk, compressed, instead of decoding it all into memory.
                    if (AssetImporter.GetAtPath(path) is AudioImporter importer &&
                        importer.defaultSampleSettings.loadType != AudioClipLoadType.Streaming)
                    {
                        var settings = importer.defaultSampleSettings;
                        settings.loadType = AudioClipLoadType.Streaming;
                        settings.compressionFormat = AudioCompressionFormat.Vorbis;
                        settings.quality = 0.7f;
                        importer.defaultSampleSettings = settings;
                        importer.SaveAndReimport();
                    }
                    var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
                    if (clip != null) clips.Add(clip);
                }
            }
            if (clips.Count == 0)
            {
                Debug.LogWarning($"No campaign music found in {CampaignMusicFolder}");
                return;
            }
            clips.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
            var go = new GameObject("CampaignMusic", typeof(AudioSource));
            go.AddComponent<RogueProtocol.Audio.CampaignMusic>().Configure(clips.ToArray(), 0.3f);
        }

        // Area of the intro art covered by NeonSignOff.png, in pixels: x0, y0, x1, y1 (top-down).
        private static readonly Vector4 NeonOffCrop = new Vector4(955, 36, 1012, 352);

        /// <summary>Per-character tube failures on the red vertical neon sign.</summary>
        private static void AddNeonCharacters(Transform parent, Texture artTexture)
        {
            var root = new GameObject("NeonSignCharacters", typeof(RectTransform));
            root.transform.SetParent(parent, false);
            FitFraction(root.GetComponent<RectTransform>(), Vector2.zero, Vector2.one);

            // NeonSignOff.png holds just the sign's red tube pixels, darkened (alpha = how much
            // of a pixel is neon), cropped from the art at NeonOffCrop. Showing a character's part
            // of it makes that tube look switched off without darkening the building around it.
            var offTexture = LoadClampTexture(FxFolder + "NeonSignOff.png");
            var crop = NeonOffCrop;
            var overlays = new Graphic[NeonChars.Length];
            for (int i = 0; i < NeonChars.Length; i++)
            {
                var c = NeonChars[i];
                var min = new Vector2(c.x / 1024f, 1f - c.w / 572f);
                var max = new Vector2(c.z / 1024f, 1f - c.y / 572f);
                var uv = Rect.MinMaxRect(
                    (c.x - crop.x) / (crop.z - crop.x), (crop.w - c.w) / (crop.w - crop.y),
                    (c.z - crop.x) / (crop.z - crop.x), (crop.w - c.y) / (crop.w - crop.y));
                var dead = CreateFullscreenRaw(root.transform, $"DeadTube_{i}", offTexture,
                    uv, new Color(1f, 1f, 1f, 0f));
                FitFraction(dead.rectTransform, min, max);
                overlays[i] = dead;
            }
            root.AddComponent<NeonCharFlicker>().Configure(overlays, broken: 5);
        }

        private const string MaterialFolder = "Assets/Art/FX/Materials";

        /// <summary>Loads or creates a material asset (so the shader is included in builds).</summary>
        private static Material GetOrCreateMaterial(string name, string shaderName, System.Action<Material> setup)
        {
            var shader = Shader.Find(shaderName);
            if (shader == null)
            {
                Debug.LogWarning($"Shader not found: {shaderName}");
                return null;
            }
            if (!AssetDatabase.IsValidFolder(MaterialFolder))
                AssetDatabase.CreateFolder("Assets/Art/FX", "Materials");
            string path = $"{MaterialFolder}/{name}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.shader = shader;
            setup(mat);
            EditorUtility.SetDirty(mat);
            AssetDatabase.SaveAssets();
            return mat;
        }

        /// <summary>Loads a non-tiling mask texture.</summary>
        private static Texture2D LoadClampTexture(string path)
        {
            if (AssetImporter.GetAtPath(path) is TextureImporter importer &&
                (importer.textureType != TextureImporterType.Default ||
                 importer.wrapMode != TextureWrapMode.Clamp || importer.mipmapEnabled))
            {
                importer.textureType = TextureImporterType.Default;
                importer.wrapMode = TextureWrapMode.Clamp;
                importer.mipmapEnabled = false;
                importer.alphaIsTransparency = true;
                importer.SaveAndReimport();
            }
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (tex == null) Debug.LogWarning($"Effect texture missing: {path}");
            return tex;
        }

        private static Image CreateMoverImage(Transform parent, string name, Sprite sprite, Vector2 size, Color tint)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = new Vector2(-1f, -1f); // off-screen until the mover runs
            rt.sizeDelta = size;
            var image = go.AddComponent<Image>();
            image.sprite = sprite;
            image.color = new Color(tint.r, tint.g, tint.b, 0f);
            image.raycastTarget = false;
            return image;
        }

        private static RawImage CreateFullscreenRaw(Transform parent, string name, Texture texture, Rect uv, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            FitFraction(go.GetComponent<RectTransform>(), Vector2.zero, Vector2.one);
            var raw = go.AddComponent<RawImage>();
            raw.texture = texture;
            raw.uvRect = uv;
            raw.color = color;
            raw.raycastTarget = false;
            return raw;
        }

        /// <summary>Loads a texture set up to tile (for scrolling RawImage effects).</summary>
        private static Texture2D LoadRepeatingTexture(string path, FilterMode filter = FilterMode.Bilinear)
        {
            if (AssetImporter.GetAtPath(path) is TextureImporter importer &&
                (importer.textureType != TextureImporterType.Default ||
                 importer.wrapMode != TextureWrapMode.Repeat ||
                 importer.mipmapEnabled || importer.filterMode != filter))
            {
                importer.textureType = TextureImporterType.Default;
                importer.wrapMode = TextureWrapMode.Repeat;
                importer.mipmapEnabled = false;
                importer.alphaIsTransparency = true;
                importer.filterMode = filter;
                importer.SaveAndReimport();
            }
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (tex == null) Debug.LogWarning($"Effect texture missing: {path}");
            return tex;
        }

        /// <summary>
        /// Invisible button over painted artwork that glows faintly on hover/press.
        /// When disabled it darkens the art underneath, so a painted button reads as inactive.
        /// </summary>
        private static Button CreateHotspot(Transform parent, string name, Vector2 anchorMin, Vector2 anchorMax,
            Color? glow = null)
        {
            var g = glow ?? Cyan;
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            FitFraction(go.GetComponent<RectTransform>(), anchorMin, anchorMax);

            var image = go.AddComponent<Image>();
            image.sprite = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/UISprite.psd");
            image.type = Image.Type.Sliced;
            image.color = Color.white;

            var button = go.AddComponent<Button>();
            var colors = button.colors;
            colors.normalColor = new Color(1f, 1f, 1f, 0f);
            colors.highlightedColor = new Color(g.r, g.g, g.b, 0.18f);
            colors.selectedColor = new Color(g.r, g.g, g.b, 0.18f);
            colors.pressedColor = new Color(Magenta.r, Magenta.g, Magenta.b, 0.30f);
            colors.disabledColor = new Color(0f, 0f, 0f, 0.55f);
            button.colors = colors;
            return button;
        }

        /// <summary>Stretches a RectTransform over a fractional rectangle of its parent.</summary>
        private static void FitFraction(RectTransform rt, Vector2 anchorMin, Vector2 anchorMax)
        {
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
        }

        private static Sprite LoadSprite(string path)
        {
            // Full-screen art must be a single sprite. Unity sometimes imports large images
            // as "Multiple" (a sprite sheet), and then there is no top-level Sprite to load.
            if (AssetImporter.GetAtPath(path) is TextureImporter importer &&
                (importer.textureType != TextureImporterType.Sprite ||
                 importer.spriteImportMode != SpriteImportMode.Single ||
                 importer.mipmapEnabled))
            {
                importer.textureType = TextureImporterType.Sprite;
                importer.spriteImportMode = SpriteImportMode.Single;
                importer.mipmapEnabled = false;
                importer.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Sprite>(path)
                   ?? AssetDatabase.LoadAllAssetsAtPath(path).OfType<Sprite>().FirstOrDefault();
        }

        private const string MonoFontPath = "Assets/Art/Fonts/ShareTechMono-Regular.ttf";
        private static readonly Color PanelFill = new Color(0.02f, 0.04f, 0.09f, 0.82f);
        private static readonly Color LockedRed = new Color(1f, 0.25f, 0.35f);

        /// <summary>
        /// Game type select, in the intro's neon-terminal style: glitching title, framed buttons
        /// that glitch in one after another, neon hover highlight, sparks, fog and scanlines.
        /// </summary>
        private static void BuildMainMenu()
        {
            var (scene, canvas) = NewMenuScene();
            var art = CreateFullscreenBackground(canvas, MainMenuBackgroundPath);
            var mono = AssetDatabase.LoadAssetAtPath<Font>(MonoFontPath) ?? _font;
            var glow = LoadSprite(FxFolder + "Glow.png");
            if (art != null)
            {
                AddRoomLife(art, glow, CorridorLife);
                AddLabLife(art, glow, mono);
            }

            var fog = AddMenuAtmosphere(canvas, glow, (new Vector2(0.22f, 0.1f), new Vector2(0.78f, 0.95f)));

            // --- header ---
            var header = new GameObject("Header", typeof(RectTransform));
            header.transform.SetParent(canvas, false);
            Place(header.GetComponent<RectTransform>(), new Vector2(0, 320), new Vector2(1400, 240));
            header.AddComponent<UiEntrance>().Configure(0.1f, new Vector2(0f, 30f));

            var titleGlow = CreateFractionImage(header.transform, "TitleGlow", (Vector2.zero, Vector2.one));
            titleGlow.sprite = glow;
            titleGlow.color = new Color(0.2f, 0.85f, 1f, 0.18f);
            titleGlow.rectTransform.offsetMin = new Vector2(80f, 40f);
            titleGlow.rectTransform.offsetMax = new Vector2(-80f, -40f);

            var title = MonoText(header.transform, "Title", "SELECT GAME TYPE", 96, Cyan, mono,
                new Vector2(0, 18), new Vector2(1400, 120));
            var shadow = title.gameObject.AddComponent<Shadow>();
            shadow.effectColor = new Color(0f, 0f, 0f, 0.85f);
            shadow.effectDistance = new Vector2(4, -4);
            title.gameObject.AddComponent<GlitchText>();

            var divider = CreateFractionImage(header.transform, "Divider", (new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f)));
            divider.sprite = glow;
            divider.color = new Color(Cyan.r, Cyan.g, Cyan.b, 0.9f);
            Place(divider.rectTransform, new Vector2(0, -52), new Vector2(980, 8));

            // --- buttons ---
            var hover = LoadClip("UiHover");
            var click = LoadClip("UiClick");
            var campaign = CreateNeonButton(canvas, "CampaignButton", "CAMPAIGN",
                new Vector2(0, 60), false, mono, 0.3f, hover, click);
            var multiplayer = CreateNeonButton(canvas, "MultiplayerButton", "MULTIPLAYER",
                new Vector2(0, -70), true, mono, 0.4f, hover, click);
            var training = CreateNeonButton(canvas, "TrainingButton", "TRAINING",
                new Vector2(0, -200), false, mono, 0.5f, hover, click);
            var back = CreateNeonButton(canvas, "BackButton", "BACK",
                new Vector2(-760, -450), false, mono, 0.7f, hover, click, new Vector2(240, 84));

            AddButtonShine(campaign, glow, 2.5f);
            AddButtonShine(training, glow, 3.4f);

            AddScanlinesAndDrift(canvas, art, fog);

            var menu = new GameObject("MainMenu").AddComponent<MainMenu>();
            Assign(menu, "campaignButton", campaign);
            Assign(menu, "multiplayerButton", multiplayer);
            Assign(menu, "trainingButton", training);
            Assign(menu, "backButton", back);
            var menuSo = new SerializedObject(menu);
            menuSo.FindProperty("transitionFont").objectReferenceValue = mono;
            var sounds = menuSo.FindProperty("transitionSounds");
            sounds.FindPropertyRelative("glitch").objectReferenceValue = LoadClip("GlitchHit");
            sounds.FindPropertyRelative("powerOff").objectReferenceValue = LoadClip("UiClick");
            sounds.FindPropertyRelative("powerOn").objectReferenceValue = LoadClip("BootBeep");
            menuSo.ApplyModifiedPropertiesWithoutUndo();
            Save(scene, SceneNames.MainMenu);
        }

        /// <summary>Animated details for a menu background, in pixels of the 1024x572 art
        /// (rects are x0, y0 from the top-left, x1, y1). Leave a list empty to skip it.</summary>
        private class RoomLife
        {
            public Vector4[] ceilingLights = new Vector4[0];
            public int brokenLight = -1;              // this ceiling light stutters
            public Vector4[] stripLights = new Vector4[0]; // small cool-white lights that hum
            public Vector2[] alarms = new Vector2[0];  // centres of red blinking lights
            public Vector4[] brackets = new Vector4[0]; // red target brackets, pulsing together
            public Vector4[] holoScreens = new Vector4[0];
            public Color holoColor = new Color(1f, 0.2f, 0.25f);
            public Vector4[] monitors = new Vector4[0];
            public Vector4? tubesGlow;
            public Vector4[] tubes = new Vector4[0];   // insides, for bubbles
        }

        private static readonly RoomLife CorridorLife = new RoomLife
        {
            ceilingLights = new[] { new Vector4(430, 42, 595, 88), new Vector4(462, 158, 561, 190), new Vector4(474, 205, 549, 232) },
            brokenLight = 1,
            alarms = new[] { new Vector2(66, 135), new Vector2(253, 189), new Vector2(296, 309), new Vector2(763, 316), new Vector2(600, 290) },
            holoScreens = new[] { new Vector4(292, 262, 337, 313), new Vector4(903, 160, 993, 302), new Vector4(713, 255, 729, 306) },
            monitors = new[] { new Vector4(676, 272, 703, 306), new Vector4(920, 364, 966, 420), new Vector4(871, 311, 894, 333), new Vector4(312, 341, 346, 363) },
            tubesGlow = new Vector4(70, 195, 285, 405),
            tubes = new[] { new Vector4(102, 228, 218, 378), new Vector4(222, 246, 262, 378) },
        };

        private static readonly RoomLife LockerRoomLife = new RoomLife
        {
            ceilingLights = new[] { new Vector4(430, 34, 585, 64), new Vector4(462, 156, 557, 182), new Vector4(476, 218, 544, 238) },
            brokenLight = 2,
            stripLights = new[] { new Vector4(110, 203, 162, 223), new Vector4(192, 231, 228, 248), new Vector4(292, 262, 316, 277) },
            alarms = new[] { new Vector2(30, 127), new Vector2(232, 186), new Vector2(342, 249), new Vector2(605, 291) },
            brackets = new[] { new Vector4(426, 164, 462, 200), new Vector4(571, 164, 607, 200), new Vector4(449, 226, 476, 252), new Vector4(549, 226, 576, 252) },
            holoScreens = new[] { new Vector4(923, 152, 1022, 306) },
            holoColor = new Color(0.3f, 0.9f, 1f),
            monitors = new[] { new Vector4(382, 326, 399, 341), new Vector4(892, 317, 919, 338), new Vector4(944, 372, 995, 432) },
        };

        /// <summary>
        /// Brings a menu background to life: humming ceiling lights (one broken), blinking alarms,
        /// pulsing target brackets, breathing tubes with bubbles, glitching holograms and
        /// flickering monitors. All children of the artwork, so they follow its drift.
        /// </summary>
        private static void AddRoomLife(Transform art, Sprite glow, RoomLife room)
        {
            var life = new GameObject("RoomLife", typeof(RectTransform));
            life.transform.SetParent(art, false);
            FitFraction(life.GetComponent<RectTransform>(), Vector2.zero, Vector2.one);
            var artTexture = art.GetComponent<Image>().sprite.texture;

            Image Glow(string name, Vector4 px, Color color)
            {
                var img = CreateFractionImage(life.transform, name, PxToFraction(px));
                img.sprite = glow;
                img.color = new Color(color.r, color.g, color.b, 0f);
                return img;
            }

            var coolWhite = new Color(0.8f, 0.95f, 1f);
            for (int i = 0; i < room.ceilingLights.Length; i++)
                Glow($"CeilingLight_{i}", room.ceilingLights[i], coolWhite).gameObject.AddComponent<NeonFlicker>()
                    .Configure(0.35f, i == room.brokenLight ? 0.8f : 0.05f);

            for (int i = 0; i < room.stripLights.Length; i++)
                Glow($"StripLight_{i}", room.stripLights[i], coolWhite).gameObject.AddComponent<NeonFlicker>()
                    .Configure(0.3f, 0.06f);

            for (int i = 0; i < room.alarms.Length; i++)
            {
                var c = room.alarms[i];
                Glow($"Alarm_{i}", new Vector4(c.x - 18, c.y - 14, c.x + 18, c.y + 14), new Color(1f, 0.15f, 0.12f))
                    .gameObject.AddComponent<BlinkLight>().Configure(1.4f + 0.3f * i, i * 0.37f);
            }

            for (int i = 0; i < room.brackets.Length; i++)
                Glow($"Bracket_{i}", room.brackets[i], new Color(1f, 0.2f, 0.2f))
                    .gameObject.AddComponent<BlinkLight>().Configure(1.2f, 0f); // all in step, like a target lock

            if (room.tubesGlow.HasValue)
                Glow("TubeGlow", room.tubesGlow.Value, new Color(0.3f, 0.9f, 1f)).gameObject.AddComponent<NeonFlicker>()
                    .Configure(0.22f, 0.03f);
            for (int i = 0; i < room.tubes.Length; i++)
            {
                var go = new GameObject($"TubeBubbles_{i}", typeof(RectTransform));
                go.transform.SetParent(life.transform, false);
                var r = PxToFraction(room.tubes[i]);
                FitFraction(go.GetComponent<RectTransform>(), r.min, r.max);
                go.AddComponent<RectMask2D>(); // keep bubbles inside the glass
                go.AddComponent<FloatingSparks>().Configure(glow, i == 0 ? 14 : 6,
                    new Vector2(4f, 10f), new Vector2(30f, 70f), new Vector2(2f, 8f), new Vector2(3f, 6f),
                    new Color(0.7f, 1f, 1f), Color.white, 0.25f);
            }

            for (int i = 0; i < room.holoScreens.Length; i++)
            {
                var px = room.holoScreens[i];
                var hc = room.holoColor;
                Glow($"HoloGlow_{i}", px + new Vector4(-14, -14, 14, 14), hc).gameObject.AddComponent<NeonFlicker>()
                    .Configure(0.2f, 0.25f);
                AddScreenGlitch(life.transform, $"HoloGlitch_{i}", artTexture, px, glow,
                    new Color(Mathf.Lerp(hc.r, 1f, 0.3f), Mathf.Lerp(hc.g, 1f, 0.3f), Mathf.Lerp(hc.b, 1f, 0.3f), 0.14f), 1.4f);
            }

            for (int i = 0; i < room.monitors.Length; i++)
            {
                var px = room.monitors[i];
                Glow($"MonitorGlow_{i}", px + new Vector4(-8, -8, 8, 8), new Color(0.35f, 1f, 0.85f))
                    .gameObject.AddComponent<NeonFlicker>().Configure(0.22f, 0.15f);
                AddScreenGlitch(life.transform, $"MonitorGlitch_{i}", artTexture, px, glow,
                    new Color(0.6f, 1f, 0.9f, 0.18f), 0.6f);
            }
        }

        // Game type screen extras (pixels of the 1024x572 corridor art): the cryo tubes get a bio-scan line,
        // the red hologram panel on the right a scrolling readout.
        private static readonly Vector4[] LabScanTubes = { new Vector4(90, 216, 226, 394), new Vector4(226, 240, 260, 382) };
        private static readonly Vector4 LabDataPanel = new Vector4(909, 168, 987, 296);

        /// <summary>Bio-scan lines sweeping down the cryo tubes, and scrolling telemetry on the hologram.</summary>
        private static void AddLabLife(Transform art, Sprite glow, Font mono)
        {
            var scanColor = new Color(0.45f, 1f, 1f);
            for (int i = 0; i < LabScanTubes.Length; i++)
            {
                var r = PxToFraction(LabScanTubes[i]);
                var area = new GameObject($"BioScan_{i}", typeof(RectTransform));
                area.transform.SetParent(art, false);
                FitFraction(area.GetComponent<RectTransform>(), r.min, r.max);
                area.AddComponent<RectMask2D>();

                var beam = CreateFractionImage(area.transform, "Beam", (new Vector2(0f, 1f), new Vector2(1f, 1f)));
                beam.sprite = glow;
                beam.color = new Color(scanColor.r, scanColor.g, scanColor.b, 0.55f);
                beam.rectTransform.sizeDelta = new Vector2(0f, 46f);
                var core = CreateFractionImage(beam.transform, "Core", (new Vector2(0f, 0.5f), new Vector2(1f, 0.5f)));
                core.color = new Color(0.85f, 1f, 1f, 0.9f);
                core.rectTransform.sizeDelta = new Vector2(0f, 2f);
                // Both tubes scan together, the small one a beat behind, every few seconds.
                area.AddComponent<SweepBeam>().Configure(beam.rectTransform, true, 2.2f, 3.8f, 1.2f + 0.35f * i, 0.8f);
            }

            var pr = PxToFraction(LabDataPanel);
            var panel = new GameObject("DataStream", typeof(RectTransform));
            panel.transform.SetParent(art, false);
            FitFraction(panel.GetComponent<RectTransform>(), pr.min, pr.max);
            panel.AddComponent<RectMask2D>();
            var text = MonoText(panel.transform, "Readout", "", 13, new Color(1f, 0.45f, 0.5f, 0.55f), mono,
                Vector2.zero, Vector2.zero);
            var trt = text.rectTransform;
            trt.anchorMin = new Vector2(0f, 1f);
            trt.anchorMax = new Vector2(1f, 1f);
            trt.pivot = new Vector2(0.5f, 1f);
            trt.offsetMin = new Vector2(8f, -400f);
            trt.offsetMax = new Vector2(-6f, 0f);
            text.alignment = TextAnchor.UpperLeft;
            text.gameObject.AddComponent<DataScroll>();
            text.gameObject.AddComponent<NeonFlicker>().Configure(0.5f, 0.08f); // hologram hum
        }

        /// <summary>A soft diagonal light streak that crosses the button every few seconds (under the label).</summary>
        private static void AddButtonShine(Button button, Sprite glow, float delay)
        {
            var area = new GameObject("Shine", typeof(RectTransform));
            area.transform.SetParent(button.transform, false);
            area.transform.SetSiblingIndex(0);
            FitFraction(area.GetComponent<RectTransform>(), Vector2.zero, Vector2.one);
            area.AddComponent<RectMask2D>();
            var streak = CreateFractionImage(area.transform, "Streak", (new Vector2(0f, 0.5f), new Vector2(0f, 0.5f)));
            streak.sprite = glow;
            streak.color = new Color(0.6f, 0.95f, 1f, 0.35f);
            streak.rectTransform.sizeDelta = new Vector2(70f, 260f);
            streak.rectTransform.localRotation = Quaternion.Euler(0f, 0f, -22f);
            area.AddComponent<SweepBeam>().Configure(streak.rectTransform, false, 0.9f, 5.5f, delay, 1f);
        }

        private static void AddScreenGlitch(Transform parent, string name, Texture artTexture, Vector4 px, Sprite bar,
            Color barTint, float rate)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var r = PxToFraction(px);
            FitFraction(go.GetComponent<RectTransform>(), r.min, r.max);
            go.AddComponent<SignGlitch>().Configure(artTexture, new Rect(r.min, r.max - r.min), bar, barTint, rate);
        }

        private static Text MonoText(Transform parent, string name, string content, int size, Color color, Font font,
            Vector2 position, Vector2 dimensions)
        {
            var text = CreateText(parent, name, content, size, color, position, dimensions);
            text.font = font;
            text.fontStyle = FontStyle.Normal;
            return text;
        }

        /// <summary>
        /// Sci-fi menu button: dark panel, thin frame with bright corner brackets, accent bar and
        /// a centred label. Uses MenuHighlight for hover (the frame lights up) and UiEntrance to
        /// glitch in. A locked button is styled red and dimmed, with a [LOCKED] tag.
        /// </summary>
        private static Button CreateNeonButton(Transform parent, string name, string label,
            Vector2 position, bool locked, Font font, float entranceDelay, AudioClip hover, AudioClip click,
            Vector2? size = null, bool accentBar = true)
        {
            var dims = size ?? new Vector2(660, 112);
            var accent = locked ? LockedRed : Cyan;
            bool small = dims.y < 100f;

            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            Place(go.GetComponent<RectTransform>(), position, dims);
            var fill = go.AddComponent<Image>();
            fill.color = locked ? new Color(0.03f, 0.03f, 0.06f, 0.65f) : PanelFill;
            var button = go.AddComponent<Button>();
            button.targetGraphic = fill;
            button.transition = Selectable.Transition.None;

            var accents = AddNeonFrame(go.transform, accent, accentBar);

            var labelText = MonoText(go.transform, "Label", label, small ? 34 : 44,
                locked ? new Color(0.55f, 0.58f, 0.65f) : TextLight, font, Vector2.zero, Vector2.zero);
            FitFraction(labelText.rectTransform, Vector2.zero, Vector2.one);

            if (locked)
            {
                var tag = MonoText(go.transform, "LockedTag", "[LOCKED]", 20,
                    new Color(accent.r, accent.g, accent.b, 0.85f), font, Vector2.zero, new Vector2(140, 50));
                var trt = tag.rectTransform;
                trt.anchorMin = trt.anchorMax = trt.pivot = new Vector2(1f, 0.5f);
                trt.anchoredPosition = new Vector2(-24f, 0f);
                tag.alignment = TextAnchor.MiddleRight;
            }

            AddNeonHighlight(go, accent, accents, true);
            go.AddComponent<UiEntrance>().Configure(entranceDelay, new Vector2(-80f, 0f));
            go.AddComponent<RogueProtocol.Audio.UiSound>().Configure(hover, click);
            return button;
        }

        /// <summary>
        /// Thin frame with bright corner brackets (and optionally an accent bar down the left).
        /// Returns the pieces, for MenuHighlight to light up on hover.
        /// </summary>
        private static System.Collections.Generic.List<Graphic> AddNeonFrame(Transform parent, Color accent,
            bool accentBar)
        {
            var pieces = new System.Collections.Generic.List<Graphic>();
            void Bar(string n, Vector2 aMin, Vector2 aMax, Vector2 oMin, Vector2 oMax, float alpha)
            {
                var img = CreateFractionImage(parent, n, (aMin, aMax));
                img.rectTransform.offsetMin = oMin;
                img.rectTransform.offsetMax = oMax;
                img.color = new Color(accent.r, accent.g, accent.b, alpha);
                pieces.Add(img);
            }

            Bar("FrameTop", new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -2), Vector2.zero, 0.3f);
            Bar("FrameBottom", Vector2.zero, new Vector2(1, 0), Vector2.zero, new Vector2(0, 2), 0.3f);
            Bar("FrameLeft", Vector2.zero, new Vector2(0, 1), Vector2.zero, new Vector2(2, 0), 0.3f);
            Bar("FrameRight", new Vector2(1, 0), Vector2.one, new Vector2(-2, 0), Vector2.zero, 0.3f);

            const float arm = 26f, thick = 3f;
            for (int cx = 0; cx <= 1; cx++)
            for (int cy = 0; cy <= 1; cy++)
            {
                var corner = new Vector2(cx, cy);
                float sx = cx == 0 ? 1f : -1f, sy = cy == 0 ? 1f : -1f; // pointing inwards
                Bar($"Corner{cx}{cy}H", corner, corner,
                    new Vector2(Mathf.Min(0, sx * arm), Mathf.Min(0, sy * thick)),
                    new Vector2(Mathf.Max(0, sx * arm), Mathf.Max(0, sy * thick)), 0.85f);
                Bar($"Corner{cx}{cy}V", corner, corner,
                    new Vector2(Mathf.Min(0, sx * thick), Mathf.Min(0, sy * arm)),
                    new Vector2(Mathf.Max(0, sx * thick), Mathf.Max(0, sy * arm)), 0.85f);
            }

            if (accentBar)
                Bar("AccentBar", Vector2.zero, new Vector2(0, 1), new Vector2(10, 14), new Vector2(16, -14), 0.7f);
            return pieces;
        }

        /// <summary>Neon hover highlight; with keepGraphic the button's own panel stays visible.</summary>
        private static void AddNeonHighlight(GameObject go, Color accent,
            System.Collections.Generic.List<Graphic> accents, bool keepGraphic)
        {
            var highlight = go.AddComponent<MenuHighlight>();
            var so = new SerializedObject(highlight);
            so.FindProperty("keepButtonGraphic").boolValue = keepGraphic;
            so.FindProperty("color").colorValue = accent;
            var accentsProp = so.FindProperty("accents");
            accentsProp.arraySize = accents?.Count ?? 0;
            for (int i = 0; i < accentsProp.arraySize; i++)
                accentsProp.GetArrayElementAtIndex(i).objectReferenceValue = accents[i];
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private const string CharacterSelectBackgroundPath = "Assets/Art/UI/CharacterSelectLockerRoom.png";

        // Buttons painted into the locker-room art (pixels of the 1024x572 image).
        private static readonly Vector4 LockerBackPx = new Vector4(46, 505, 173, 550);
        private static readonly Vector4 LockerDeployPx = new Vector4(857, 505, 985, 550);

        // Front benches are drawn last, so their fighters stand in front of the back ones.
        private static readonly int[] BenchDrawOrder = { 1, 2, 0, 3 };

        /// <summary>
        /// Fighter select over the locker-room art. Nothing is drawn on top of the image: each
        /// fighter has an invisible slot on a bench where their seated art goes (set Portrait on
        /// the CharacterSelectMenu component), with a floor glow in their colour while selected.
        /// The painted BACK and DEPLOY get invisible hotspots; DEPLOY is dimmed until a pick.
        /// </summary>
        private static void BuildCharacterSelect()
        {
            var (scene, canvas) = NewMenuScene();
            var art = CreateFullscreenBackground(canvas, CharacterSelectBackgroundPath);
            if (art == null)
            {
                // Throw (not return) so the regenerate command stops and doesn't report success.
                throw new System.InvalidOperationException(
                    $"Character select needs a sprite at {CharacterSelectBackgroundPath}. Scene was not saved.");
            }
            var glow = LoadSprite(FxFolder + "Glow.png");
            var hover = LoadClip("UiHover");
            var click = LoadClip("UiClick");

            AddRoomLife(art, glow, LockerRoomLife);

            // --- fighters on the benches ---
            var menu = new GameObject("CharacterSelectMenu").AddComponent<CharacterSelectMenu>();
            var so = new SerializedObject(menu);

            // Clicking empty space (anywhere not on a fighter or button) clears the pick.
            var deselect = CreateHotspot(art, "DeselectArea", Vector2.zero, Vector2.one);
            deselect.transition = Selectable.Transition.None;
            deselect.GetComponent<Image>().color = Color.clear; // invisible, still clickable
            so.FindProperty("deselectArea").objectReferenceValue = deselect;

            var slotsProp = so.FindProperty("slots");
            slotsProp.arraySize = PlaceholderFighters.Length;
            // Hover name tags: their own layer, on top of every bench, so a nearer fighter can't cover a name.
            var nameTags = new GameObject("HoverNameTags", typeof(RectTransform));
            nameTags.transform.SetParent(art, false);
            FitFraction(nameTags.GetComponent<RectTransform>(), Vector2.zero, Vector2.one);
            var tagFont = AssetDatabase.LoadAssetAtPath<Font>(MonoFontPath) ?? _font;
            foreach (int b in BenchDrawOrder)
            {
                // i = the fighter on bench b (their slot / fighter index); empty benches are skipped.
                int i = System.Array.FindIndex(PlaceholderFighters, x => x.bench == b);
                if (i < 0) continue;
                var f = PlaceholderFighters[i];
                var slotRoot = new GameObject($"Bench_{b + 1}", typeof(RectTransform));
                slotRoot.transform.SetParent(art, false);
                FitFraction(slotRoot.GetComponent<RectTransform>(), Vector2.zero, Vector2.one);

                // Every fighter has a character select animation (MenuFrames), placed by its Menu.json rect.
                var menuFrames = LoadMenuFrames(f.folder);
                if (menuFrames == null)
                {
                    Debug.LogWarning($"{f.name} has no character select frames in {f.folder}/MenuFrames; left out.");
                    continue;
                }
                var sprite = menuFrames.standUp[0];
                var area = PxToFraction(V4(menuFrames.layout.rect));

                // Switched on while the fighter is picked (invisible): their animation, idle life and name tag follow it.
                var selected = CreateFractionImage(slotRoot.transform, "Selected", area);
                selected.color = Color.clear;
                selected.enabled = false;

                // Bench overlay (behind the fighter): a contact shadow on the seat.
                var benchLife = LoadBenchLife(b + 1);
                if (benchLife?.shadow?.Length == 4)
                {
                    var shadow = CreateFractionImage(slotRoot.transform, "BenchShadow", PxToFraction(V4(benchLife.shadow)));
                    shadow.sprite = ImportCharacterSprite($"{BenchFolder}/Bench{b + 1}Shadow.png", 100f, new Vector2(0.5f, 0.5f));
                    shadow.enabled = shadow.sprite != null;
                }

                var portrait = CreateFractionImage(slotRoot.transform, "Portrait", area);
                portrait.enabled = false;

                // Picked: stands up (AQUASTAR kneels, SOUL gets up off the floor), then idles. Pick cleared: back again.
                var player = portrait.gameObject.AddComponent<UiPoseFrames>();
                var poseFrames = new SerializedObject(player);
                poseFrames.FindProperty("target").objectReferenceValue = portrait;
                SetArray(poseFrames.FindProperty("seated"), menuFrames.seated);
                poseFrames.FindProperty("seatedFps").floatValue = menuFrames.layout.seatedFps;
                SetArray(poseFrames.FindProperty("standUp"), menuFrames.standUp);
                SetArray(poseFrames.FindProperty("sitDown"), menuFrames.sitDown);
                SetArray(poseFrames.FindProperty("idle"), menuFrames.idle);
                poseFrames.FindProperty("standUpFps").floatValue = menuFrames.layout.standUpFps;
                poseFrames.FindProperty("loopFps").floatValue = menuFrames.layout.loopFps;
                poseFrames.FindProperty("playWhenEnabled").objectReferenceValue = selected;
                poseFrames.ApplyModifiedPropertiesWithoutUndo();

                // Breathing and a gentle sway while waiting; the rendered animation takes over once they're up.
                var life = new SerializedObject(portrait.gameObject.AddComponent<UiIdleLife>());
                life.FindProperty("readyWhenEnabled").objectReferenceValue = selected;
                life.FindProperty("swayDegrees").floatValue = 0.25f;
                life.FindProperty("flexAmount").floatValue = 0f;
                life.FindProperty("stillWhileUp").objectReferenceValue = player;
                life.ApplyModifiedPropertiesWithoutUndo();

                var button = CreateHotspot(slotRoot.transform, "SelectButton", area.min, area.max);
                button.transition = Selectable.Transition.None;
                button.GetComponent<Image>().color = Color.clear; // invisible, still clickable
                button.gameObject.AddComponent<RogueProtocol.Audio.UiSound>().Configure(hover, click);

                // The fighter's name above their head while the pointer is over them or they're picked.
                var tagRoot = new GameObject($"NameTag_{f.name}", typeof(RectTransform));
                tagRoot.transform.SetParent(nameTags.transform, false);
                var trt = tagRoot.GetComponent<RectTransform>();
                trt.anchorMin = trt.anchorMax = new Vector2((area.min.x + area.max.x) * 0.5f, area.max.y);
                trt.pivot = new Vector2(0.5f, 0f);
                trt.sizeDelta = new Vector2(420f, 80f);
                trt.anchoredPosition = new Vector2(0f, 10f);
                var group = tagRoot.AddComponent<CanvasGroup>();
                group.alpha = 0f;
                group.blocksRaycasts = group.interactable = false;
                var tagGlow = CreateFractionImage(tagRoot.transform, "Glow", (Vector2.zero, Vector2.one));
                tagGlow.sprite = glow;
                tagGlow.color = new Color(f.accent.r, f.accent.g, f.accent.b, 0.22f);
                tagGlow.rectTransform.offsetMin = new Vector2(30f, 0f);
                tagGlow.rectTransform.offsetMax = new Vector2(-30f, 0f);
                var tagName = MonoText(tagRoot.transform, "Name", f.name, 40, f.accent, tagFont,
                    new Vector2(0f, 10f), new Vector2(420f, 56f));
                var tagShadow = tagName.gameObject.AddComponent<Shadow>();
                tagShadow.effectColor = new Color(0f, 0f, 0f, 0.85f);
                tagShadow.effectDistance = new Vector2(3f, -3f);
                var underline = CreateFractionImage(tagRoot.transform, "Underline", (new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f)));
                underline.sprite = glow;
                underline.color = new Color(f.accent.r, f.accent.g, f.accent.b, 0.9f);
                Place(underline.rectTransform, new Vector2(0f, -22f), new Vector2(260f, 6f));
                button.gameObject.AddComponent<UiHoverTag>().Configure(group, selected);   // also while picked

                var element = slotsProp.GetArrayElementAtIndex(i);
                element.FindPropertyRelative("fighterName").stringValue = f.name;
                element.FindPropertyRelative("portrait").objectReferenceValue = sprite;
                element.FindPropertyRelative("button").objectReferenceValue = button;
                element.FindPropertyRelative("portraitImage").objectReferenceValue = portrait;
                element.FindPropertyRelative("selectionHighlight").objectReferenceValue = selected;
                element.FindPropertyRelative("playable").boolValue = HasArenaFrames(f.folder);
            }
            nameTags.transform.SetAsLastSibling();

            // BACK and DEPLOY: the same neon buttons as the other menus, laid over the ones painted in the art
            // (pinned to the art so they stay on them at any aspect; opaque so the painted ones don't show through).
            var mono = AssetDatabase.LoadAssetAtPath<Font>(MonoFontPath) ?? _font;
            Button ArtButton(string name, string label, Vector4 px, float delay)
            {
                var b = CreateNeonButton(art, name, label, Vector2.zero, false, mono, delay, hover, click, new Vector2(240, 84));
                var r = PxToFraction(px + new Vector4(-6, -5, 6, 5));
                FitFraction((RectTransform)b.transform, r.min, r.max);
                var fill = b.GetComponent<Image>();
                fill.color = new Color(PanelFill.r, PanelFill.g, PanelFill.b, 1f);
                return b;
            }
            var back = ArtButton("BackButton", "BACK", LockerBackPx, 0.3f);
            var deploy = ArtButton("DeployButton", "DEPLOY", LockerDeployPx, 0.4f);
            // Dims DEPLOY until a fighter is picked.
            var deployLocked = CreateFractionImage(deploy.transform, "DeployLocked", (Vector2.zero, Vector2.one));
            deployLocked.color = new Color(0.01f, 0.02f, 0.04f, 0.7f);

            // Ambience (no dark pool: nothing to read on top of the image).
            var fog = AddMenuAtmosphere(canvas, glow, null);
            AddScanlinesAndDrift(canvas, art, fog, drift: false); // art stays still: fighters sit on the benches

            so.FindProperty("startButton").objectReferenceValue = deploy;
            so.FindProperty("backButton").objectReferenceValue = back;
            so.FindProperty("startLockedOverlay").objectReferenceValue = deployLocked;
            // DEPLOY into the difficulty screen: the target lock transition.
            so.FindProperty("transitionFont").objectReferenceValue = AssetDatabase.LoadAssetAtPath<Font>(MonoFontPath) ?? _font;
            var lockSounds = so.FindProperty("transitionSounds");
            lockSounds.FindPropertyRelative("glitch").objectReferenceValue = LoadClip("BootBeep");
            lockSounds.FindPropertyRelative("powerOff").objectReferenceValue = LoadClip("GlitchHit");
            lockSounds.FindPropertyRelative("powerOn").objectReferenceValue = LoadClip("UiClick");
            so.ApplyModifiedPropertiesWithoutUndo();

            Save(scene, SceneNames.CharacterSelect);
        }

        /// <summary>Fog, drifting sparks, an optional dark pool behind the menu (for readability) and a
        /// vignette. Returns the fog layer, for <see cref="AddScanlinesAndDrift"/> to scroll.</summary>
        private static RawImage AddMenuAtmosphere(Transform canvas, Sprite glow, (Vector2 min, Vector2 max)? shadeRect)
        {
            var fog = CreateFullscreenRaw(canvas, "Fog", LoadRepeatingTexture(FxFolder + "Fog.png"),
                new Rect(0, 0, 1.3f, 1f), new Color(0.6f, 0.85f, 1f, 0.10f));
            FitFraction(fog.rectTransform, Vector2.zero, new Vector2(1f, 0.55f));

            var sparks = new GameObject("Sparks", typeof(RectTransform));
            sparks.transform.SetParent(canvas, false);
            FitFraction(sparks.GetComponent<RectTransform>(), Vector2.zero, Vector2.one);
            sparks.AddComponent<FloatingSparks>().Configure(glow);

            if (shadeRect.HasValue)
            {
                var shade = CreateFractionImage(canvas, "MenuShade", shadeRect.Value);
                shade.sprite = glow;
                shade.color = new Color(0f, 0f, 0f, 0.6f);
            }

            var vignette = CreateFractionImage(canvas, "Vignette", (Vector2.zero, Vector2.one));
            vignette.sprite = LoadSprite(FxFolder + "Vignette.png");
            return fog;
        }

        /// <summary>Scanlines on top of everything and scrolling fog, plus (optionally) a slow camera
        /// drift (zoom and pan) on the art.</summary>
        private static void AddScanlinesAndDrift(Transform canvas, Transform art, RawImage fog, bool drift = true)
        {
            var scanlines = CreateFullscreenRaw(canvas, "Scanlines",
                LoadRepeatingTexture(FxFolder + "Scanlines.png", FilterMode.Point),
                new Rect(0, 0, 1f, 270f), new Color(1f, 1f, 1f, 0.10f));

            var animator = new GameObject("MenuAnimator").AddComponent<IntroAnimator>();
            var so = new SerializedObject(animator);
            so.FindProperty("background").objectReferenceValue = drift ? art : null;
            var layers = so.FindProperty("rainLayers");
            var speeds = so.FindProperty("rainSpeeds");
            layers.arraySize = speeds.arraySize = 1;
            layers.GetArrayElementAtIndex(0).objectReferenceValue = fog;
            speeds.GetArrayElementAtIndex(0).vector2Value = new Vector2(0.008f, 0f);
            so.FindProperty("scanlines").objectReferenceValue = scanlines;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static Image CreateFractionImage(Transform parent, string name, (Vector2 min, Vector2 max) rect)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            FitFraction(go.GetComponent<RectTransform>(), rect.min, rect.max);
            var image = go.AddComponent<Image>();
            image.raycastTarget = false;
            return image;
        }


        /// <summary>
        /// Difficulty select, styled like the game type menu: the threat-analysis room art (dimmed) with fog, sparks and
        /// scanlines, a glitching mono title, and a threat panel that takes each difficulty's colour, with a 3-segment
        /// threat meter. Neon arrows, CONFIRM (with a shine) and BACK; A / D, arrows, Enter.
        /// </summary>
        // Features of the threat-analysis room art, in pixels of a 1024x572 copy (x0, y0 from the top-left, x1, y1).
        private static readonly Vector2 ThreatRadarCentre = new Vector2(512, 245);
        private static readonly Vector2 ThreatRadarRadii = new Vector2(187, 112);        // the outer ring's ellipse
        private static readonly (Vector2 at, Color color)[] ThreatBlips =
        {
            (new Vector2(363, 217), new Color(0.2f, 1f, 0.6f)), (new Vector2(427, 314), new Color(1f, 0.8f, 0.25f)),
            (new Vector2(560, 331), new Color(1f, 0.25f, 0.4f)), (new Vector2(636, 200), new Color(1f, 0.3f, 0.35f)),
        };
        private static readonly Vector4 ThreatWarningSign = new Vector4(768, 155, 850, 262);
        private static readonly Vector4[] ThreatLeftScreens =
        {
            new Vector4(52, 120, 165, 285), new Vector4(172, 155, 250, 270), new Vector4(52, 300, 250, 345),
            new Vector4(50, 370, 165, 520),
        };
        private static readonly (Vector2 a, Vector2 b)[] ThreatCeilingBeams =
            { (new Vector2(270, 0), new Vector2(445, 138)), (new Vector2(750, 0), new Vector2(575, 138)) };
        private static readonly (Vector4 px, Color color)[] ThreatGauges =
        {
            (new Vector4(28, 80, 42, 490), new Color(0.2f, 1f, 0.6f)), (new Vector4(63, 230, 77, 470), new Color(1f, 0.8f, 0.2f)),
            (new Vector4(96, 130, 106, 450), new Color(1f, 0.25f, 0.35f)), (new Vector4(918, 135, 930, 450), new Color(1f, 0.25f, 0.35f)),
            (new Vector4(948, 230, 962, 470), new Color(1f, 0.8f, 0.2f)), (new Vector4(983, 360, 999, 490), new Color(0.2f, 1f, 0.6f)),
        };
        private static readonly Vector2 ThreatCameraLed = new Vector2(797, 119);
        private static readonly Vector4 ThreatFloor = new Vector4(300, 365, 724, 572);

        /// <summary>
        /// Brings the threat-analysis room to life (children of the art, above its dim): the radar sweep turns round
        /// its ellipse with pings rippling out, the globe breathes, the threat blips pulse, the WARNING sign and the
        /// left-hand screens glitch and hum, the ceiling beams and gauge strips buzz, the security camera's light
        /// blinks, and a faint scan light runs down the floor grid toward you now and then.
        /// </summary>
        private static void AddThreatRoomLife(Transform art, Sprite glow)
        {
            var life = new GameObject("RoomLife", typeof(RectTransform));
            life.transform.SetParent(art, false);
            FitFraction(life.GetComponent<RectTransform>(), Vector2.zero, Vector2.one);
            var artTexture = art.GetComponent<Image>().sprite.texture;
            const float unitsPerPx = 1920f / 1024f;          // canvas units per pixel of the 1024x572 copy
            Vector2 Point(Vector2 px) => new Vector2(px.x / 1024f, 1f - px.y / 572f);

            Image Glow(string name, Vector4 px, Color color)
            {
                var img = CreateFractionImage(life.transform, name, PxToFraction(px));
                img.sprite = glow;
                img.color = new Color(color.r, color.g, color.b, 0f);
                return img;
            }
            RectTransform At(string name, Transform parent, Vector2 px, Vector2 size)
            {
                var go = new GameObject(name, typeof(RectTransform));
                go.transform.SetParent(parent, false);
                var rt = go.GetComponent<RectTransform>();
                rt.anchorMin = rt.anchorMax = Point(px);
                rt.sizeDelta = size;
                return rt;
            }
            var cyan = new Color(0.35f, 0.9f, 1f);

            // Radar: a squashed holder makes the turning sweep follow the ellipse.
            var c = ThreatRadarCentre;
            Glow("GlobeGlow", new Vector4(c.x - 130, c.y - 120, c.x + 130, c.y + 120), cyan)
                .gameObject.AddComponent<NeonFlicker>().Configure(0.16f, 0.02f);
            float radius = ThreatRadarRadii.x * unitsPerPx;
            var holder = At("RadarPlane", life.transform, c, new Vector2(radius * 2f, radius * 2f));
            holder.localScale = new Vector3(1f, ThreatRadarRadii.y / ThreatRadarRadii.x, 1f);
            var rotor = new GameObject("Sweep", typeof(RectTransform)).GetComponent<RectTransform>();
            rotor.SetParent(holder, false);
            rotor.anchorMin = rotor.anchorMax = new Vector2(0.5f, 0.5f);
            rotor.sizeDelta = Vector2.zero;
            rotor.gameObject.AddComponent<UiSpin>().Configure(-55f, 20f);
            for (int i = 0; i < 6; i++)                      // the bright edge and its fading trail
            {
                var arm = CreateFractionImage(rotor, $"Arm_{i}", (new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f)));
                arm.sprite = glow;
                var art2 = arm.rectTransform;
                art2.pivot = new Vector2(0f, 0.5f);
                art2.sizeDelta = new Vector2(radius, i == 0 ? 10f : 26f + i * 6f);
                art2.localRotation = Quaternion.Euler(0f, 0f, i * 5f);   // trail lags behind (the sweep turns clockwise)
                arm.color = i == 0 ? new Color(0.75f, 1f, 1f, 0.75f) : new Color(cyan.r, cyan.g, cyan.b, 0.22f * (1f - i / 6f));
            }
            var ringSprite = LoadSprite(FxFolder + "LaserRing.png") ?? glow;
            for (int i = 0; i < 2; i++)
            {
                var ring = CreateFractionImage(holder, $"Ping_{i}", (Vector2.zero, Vector2.one));
                ring.sprite = ringSprite;
                ring.color = new Color(cyan.r, cyan.g, cyan.b, 0f);
                ring.gameObject.AddComponent<UiPing>().Configure(1.4f, 3.2f, i * 1.6f, 0.55f);
            }
            for (int i = 0; i < ThreatBlips.Length; i++)
            {
                var (at, col) = ThreatBlips[i];
                Glow($"Blip_{i}", new Vector4(at.x - 16, at.y - 16, at.x + 16, at.y + 16), col)
                    .gameObject.AddComponent<BlinkLight>().Configure(1.3f + 0.25f * i, i * 0.23f);
            }

            // WARNING sign: a red hum, stutters and glitch bursts.
            var w = ThreatWarningSign;
            Glow("WarningGlow", w + new Vector4(-22, -18, 22, 18), new Color(1f, 0.2f, 0.25f))
                .gameObject.AddComponent<NeonFlicker>().Configure(0.32f, 0.35f);
            AddScreenGlitch(life.transform, "WarningGlitch", artTexture, w, glow, new Color(1f, 0.45f, 0.5f, 0.2f), 1.6f);

            // Left-hand holo screens.
            for (int i = 0; i < ThreatLeftScreens.Length; i++)
            {
                var px = ThreatLeftScreens[i];
                Glow($"ScreenGlow_{i}", px + new Vector4(-10, -10, 10, 10), cyan)
                    .gameObject.AddComponent<NeonFlicker>().Configure(0.14f, 0.12f);
                AddScreenGlitch(life.transform, $"ScreenGlitch_{i}", artTexture, px, glow,
                    new Color(0.55f, 1f, 1f, 0.16f), 0.7f + 0.2f * i);
            }

            // Ceiling neon beams: a soft glow laid along each one.
            for (int i = 0; i < ThreatCeilingBeams.Length; i++)
            {
                var (a, b) = ThreatCeilingBeams[i];
                var d = new Vector2(b.x - a.x, -(b.y - a.y)) * unitsPerPx;        // y up on screen
                var beam = At($"BeamGlow_{i}", life.transform, (a + b) * 0.5f, new Vector2(d.magnitude + 60f, 70f));
                beam.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg);
                var img = beam.gameObject.AddComponent<Image>();
                img.sprite = glow;
                img.raycastTarget = false;
                img.color = new Color(0.5f, 0.85f, 1f, 0f);
                beam.gameObject.AddComponent<NeonFlicker>().Configure(0.28f, i == 1 ? 0.25f : 0.05f);
            }

            // Threat gauge strips buzz in their own colours.
            for (int i = 0; i < ThreatGauges.Length; i++)
            {
                var (px, col) = ThreatGauges[i];
                Glow($"Gauge_{i}", px + new Vector4(-8, -6, 8, 6), col)
                    .gameObject.AddComponent<NeonFlicker>().Configure(0.26f, 0.08f);
            }

            // Security camera's recording light.
            var cam = ThreatCameraLed;
            Glow("CameraLed", new Vector4(cam.x - 9, cam.y - 9, cam.x + 9, cam.y + 9), new Color(1f, 0.15f, 0.15f))
                .gameObject.AddComponent<BlinkLight>().Configure(1.1f, 0.4f);

            // A scan light running down the floor grid toward the viewer every few seconds.
            var fr = PxToFraction(ThreatFloor);
            var floorArea = new GameObject("FloorScan", typeof(RectTransform));
            floorArea.transform.SetParent(life.transform, false);
            FitFraction(floorArea.GetComponent<RectTransform>(), fr.min, fr.max);
            floorArea.AddComponent<RectMask2D>();
            var scan = CreateFractionImage(floorArea.transform, "Beam", (new Vector2(0f, 1f), new Vector2(1f, 1f)));
            scan.sprite = glow;
            scan.color = new Color(cyan.r, cyan.g, cyan.b, 0.3f);
            scan.rectTransform.sizeDelta = new Vector2(0f, 50f);
            var core = CreateFractionImage(scan.transform, "Core", (new Vector2(0f, 0.5f), new Vector2(1f, 0.5f)));
            core.color = new Color(0.7f, 1f, 1f, 0.45f);
            core.rectTransform.sizeDelta = new Vector2(0f, 2f);
            floorArea.AddComponent<SweepBeam>().Configure(scan.rectTransform, true, 2.6f, 4.5f, 1.5f, 0.6f);
        }

        private static void BuildModeSelect()
        {
            var (scene, canvas) = NewMenuScene();
            var art = CreateFullscreenBackground(canvas, ModeSelectBackgroundPath);
            var mono = AssetDatabase.LoadAssetAtPath<Font>(MonoFontPath) ?? _font;
            var glow = LoadSprite(FxFolder + "Glow.png");
            // The art is bright: darken it so the UI on top reads. The dim sits inside the art (so it drifts with it)
            // and the animated details go on top of the dim, so they still glow at full strength.
            var dim = CreateFractionImage(art != null ? art : canvas, "Dim", (Vector2.zero, Vector2.one));
            dim.color = new Color(0f, 0f, 0f, 0.72f);
            if (art != null) AddThreatRoomLife(art, glow);
            var fog = AddMenuAtmosphere(canvas, glow, (new Vector2(0.2f, 0.12f), new Vector2(0.8f, 0.92f)));

            // --- header ---
            var header = new GameObject("Header", typeof(RectTransform));
            header.transform.SetParent(canvas, false);
            Place(header.GetComponent<RectTransform>(), new Vector2(0, 320), new Vector2(1400, 240));
            header.AddComponent<UiEntrance>().Configure(0.1f, new Vector2(0f, 30f));
            var titleGlow = CreateFractionImage(header.transform, "TitleGlow", (Vector2.zero, Vector2.one));
            titleGlow.sprite = glow;
            titleGlow.color = new Color(0.2f, 0.85f, 1f, 0.18f);
            titleGlow.rectTransform.offsetMin = new Vector2(80f, 40f);
            titleGlow.rectTransform.offsetMax = new Vector2(-80f, -40f);
            var title = MonoText(header.transform, "Title", "SELECT DIFFICULTY", 96, Cyan, mono,
                new Vector2(0, 18), new Vector2(1400, 120));
            var shadow = title.gameObject.AddComponent<Shadow>();
            shadow.effectColor = new Color(0f, 0f, 0f, 0.85f);
            shadow.effectDistance = new Vector2(4, -4);
            title.gameObject.AddComponent<GlitchText>();
            var divider = CreateFractionImage(header.transform, "Divider", (new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f)));
            divider.sprite = glow;
            divider.color = new Color(Cyan.r, Cyan.g, Cyan.b, 0.9f);
            Place(divider.rectTransform, new Vector2(0, -52), new Vector2(980, 8));

            // --- threat panel (takes the difficulty's colour) ---
            var accents = new List<Graphic>();
            var panel = new GameObject("ThreatPanel", typeof(RectTransform));
            panel.transform.SetParent(canvas, false);
            Place(panel.GetComponent<RectTransform>(), new Vector2(0, 10), new Vector2(860, 250));
            panel.AddComponent<UiEntrance>().Configure(0.25f, new Vector2(0f, -30f));
            var panelGlow = CreateFractionImage(panel.transform, "PanelGlow", (Vector2.zero, Vector2.one));
            panelGlow.sprite = glow;
            panelGlow.color = new Color(1f, 1f, 1f, 0.12f);
            panelGlow.rectTransform.offsetMin = new Vector2(-120f, -90f);
            panelGlow.rectTransform.offsetMax = new Vector2(120f, 90f);
            accents.Add(panelGlow);
            var fill = CreateFractionImage(panel.transform, "Fill", (Vector2.zero, Vector2.one));
            fill.color = PanelFill;
            accents.AddRange(AddNeonFrame(panel.transform, Cyan, true));

            var nameGlow = CreateFractionImage(panel.transform, "NameGlow", (new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f)));
            nameGlow.sprite = glow;
            nameGlow.color = new Color(1f, 1f, 1f, 0.22f);
            Place(nameGlow.rectTransform, new Vector2(0, 35), new Vector2(560, 150));
            accents.Add(nameGlow);
            var label = MonoText(panel.transform, "OptionLabel", "", 120, TextLight, mono, new Vector2(0, 35), new Vector2(820, 140));
            var labelShadow = label.gameObject.AddComponent<Shadow>();
            labelShadow.effectColor = new Color(0f, 0f, 0f, 0.8f);
            labelShadow.effectDistance = new Vector2(4, -4);

            var fills = new Image[3];
            var glows = new Image[3];
            var frames = new List<Graphic>();
            for (int i = 0; i < 3; i++)
            {
                var seg = new GameObject($"Meter_{i}", typeof(RectTransform));
                seg.transform.SetParent(panel.transform, false);
                Place(seg.GetComponent<RectTransform>(), new Vector2(-150 + i * 150, -70), new Vector2(130, 30));
                glows[i] = CreateFractionImage(seg.transform, "Glow", (Vector2.zero, Vector2.one));
                glows[i].sprite = glow;
                glows[i].rectTransform.offsetMin = new Vector2(-30f, -24f);
                glows[i].rectTransform.offsetMax = new Vector2(30f, 24f);
                fills[i] = CreateFractionImage(seg.transform, "Fill", (Vector2.zero, Vector2.one));
                void Edge(string n, Vector2 aMin, Vector2 aMax, Vector2 oMin, Vector2 oMax)
                {
                    var e = CreateFractionImage(seg.transform, n, (aMin, aMax));
                    e.rectTransform.offsetMin = oMin;
                    e.rectTransform.offsetMax = oMax;
                    e.color = new Color(1f, 1f, 1f, 0.45f);
                    frames.Add(e);
                }
                Edge("Top", new Vector2(0, 1), Vector2.one, new Vector2(0, -2), Vector2.zero);
                Edge("Bottom", Vector2.zero, new Vector2(1, 0), Vector2.zero, new Vector2(0, 2));
                Edge("Left", Vector2.zero, new Vector2(0, 1), Vector2.zero, new Vector2(2, 0));
                Edge("Right", new Vector2(1, 0), Vector2.one, new Vector2(-2, 0), Vector2.zero);
            }

            // --- buttons ---
            var hover = LoadClip("UiHover");
            var click = LoadClip("UiClick");
            Button Arrow(string name, string glyph, float x, float delay)
            {
                var b = CreateNeonButton(canvas, name, glyph, new Vector2(x, 10), false, mono, delay, hover, click,
                    new Vector2(120, 120), accentBar: false);
                var t = b.transform.Find("Label")?.GetComponent<Text>();
                if (t != null) t.fontSize = 64;
                return b;
            }
            var prev = Arrow("PreviousButton", "<", -560, 0.35f);
            var next = Arrow("NextButton", ">", 560, 0.35f);
            var confirm = CreateNeonButton(canvas, "ConfirmButton", "CONFIRM", new Vector2(0, -286), false, mono, 0.45f,
                hover, click);
            AddButtonShine(confirm, glow, 2.5f);
            var back = CreateNeonButton(canvas, "BackButton", "BACK", new Vector2(-760, -450), false, mono, 0.7f,
                hover, click, new Vector2(240, 84));

            AddScanlinesAndDrift(canvas, art, fog);

            var menu = new GameObject("ModeSelectMenu").AddComponent<ModeSelectMenu>();
            var so = new SerializedObject(menu);
            var optionsProp = so.FindProperty("options");
            optionsProp.arraySize = PlaceholderModes.Length;
            for (int i = 0; i < PlaceholderModes.Length; i++)
                optionsProp.GetArrayElementAtIndex(i).stringValue = PlaceholderModes[i];
            so.FindProperty("optionLabel").objectReferenceValue = label;
            so.FindProperty("previousButton").objectReferenceValue = prev;
            so.FindProperty("nextButton").objectReferenceValue = next;
            so.FindProperty("confirmButton").objectReferenceValue = confirm;
            so.FindProperty("backButton").objectReferenceValue = back;
            SetArray(so.FindProperty("accents"), accents.ToArray());
            SetArray(so.FindProperty("meterFills"), fills);
            SetArray(so.FindProperty("meterGlows"), glows);
            SetArray(so.FindProperty("meterFrames"), frames.ToArray());
            so.FindProperty("changeSound").objectReferenceValue = click;
            so.FindProperty("transitionFont").objectReferenceValue = mono;
            var uplink = so.FindProperty("uplinkSounds");
            uplink.FindPropertyRelative("uplink").objectReferenceValue = LoadClip("GlitchHit");
            uplink.FindPropertyRelative("ping").objectReferenceValue = LoadClip("BootBeep");
            uplink.FindPropertyRelative("dive").objectReferenceValue = LoadClip("NeonPowerOn");
            uplink.FindPropertyRelative("arrive").objectReferenceValue = LoadClip("RevealBoom");
            so.ApplyModifiedPropertiesWithoutUndo();
            Save(scene, SceneNames.ModeSelect);
        }

        // ---------- Campaign: the chain of command, and the VS screen ----------

        private const string CampaignArtFolder = "Assets/Art/Campaign/";      // Tools/make_campaign_art.py
        private const string CityBlurPath = "Assets/Art/UI/IntroReveal/IntroBackgroundBlur.png";
        private static readonly Color CampaignRed = new Color(1f, 0.22f, 0.3f);

        /// <summary>An enemy's portrait (facing left, feet at the bottom): their own art in their stage's art folder,
        /// Assets/Art/Campaign/Stages/Stage_N_RANK/Portrait.png, if it exists, else the placeholder black silhouette.</summary>
        private static Sprite EnemyPortrait(int index, out bool silhouette)
        {
            string rank = CampaignRoster.Ranks[index].Name;
            string own = $"{CampaignArtFolder}Stages/{CampaignRoster.StageScene(index)}/Portrait.png";
            if (SceneFingerprint.Exists(own))
            {
                var sprite = ImportCharacterSprite(own, 100f, new Vector2(0.5f, 0f));
                if (sprite != null)
                {
                    silhouette = false;
                    return sprite;
                }
            }
            silhouette = true;
            string placeholder = $"{CampaignArtFolder}Silhouette_{rank}.png";
            return SceneFingerprint.Exists(placeholder) ? LoadSprite(placeholder) : null;
        }

        /// <summary>An enemy's idle loop for their campaign card: their arena frames
        /// (Assets/Art/Campaign/Stages/Stage_N_RANK/Frames/Idle_NNN.png, facing right) and frame rate, or none.</summary>
        private static Sprite[] EnemyIdleFrames(int index, out float fps)
        {
            fps = 30f;
            string folder = $"{CampaignArtFolder}Stages/{CampaignRoster.StageScene(index)}/Frames";
            if (!AssetDatabase.IsValidFolder(folder)) return new Sprite[0];
            var json = AssetDatabase.LoadAssetAtPath<TextAsset>(folder + "/Enemy.json");
            if (json != null)
            {
                var m = System.Text.RegularExpressions.Regex.Match(json.text, @"""idleFps""\s*:\s*([0-9.]+)");
                if (m.Success) float.TryParse(m.Groups[1].Value, System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out fps);
            }
            return AssetDatabase.FindAssets("Idle_ t:Sprite", new[] { folder })
                .Select(AssetDatabase.GUIDToAssetPath)
                .Where(p => System.IO.Path.GetFileName(p).StartsWith("Idle_"))
                .OrderBy(p => p, System.StringComparer.Ordinal)
                .Select(AssetDatabase.LoadAssetAtPath<Sprite>)
                .Where(sp => sp != null)
                .ToArray();
        }

        /// <summary>Where an enemy's body is in their idle frames (Enemy.json "idleBox", made by
        /// Tools/enemy_card_box.py), for their card; zero if it isn't known.</summary>
        private static Vector4 EnemyIdleBox(int index)
        {
            var json = EnemyJson(index);
            if (json == null) return Vector4.zero;
            var m = System.Text.RegularExpressions.Regex.Match(json.text,
                @"""idleBox""\s*:\s*\[\s*([0-9.]+)\s*,\s*([0-9.]+)\s*,\s*([0-9.]+)\s*,\s*([0-9.]+)");
            if (!m.Success) return Vector4.zero;
            float F(int g) => float.Parse(m.Groups[g].Value, System.Globalization.CultureInfo.InvariantCulture);
            return new Vector4(F(1), F(2), F(3), F(4));
        }

        /// <summary>Enemy.json "cardCentre": where the card centres the enemy (their body), 0 if not set.</summary>
        private static float EnemyCardCentre(int index)
        {
            var json = EnemyJson(index);
            if (json == null) return 0f;
            var m = System.Text.RegularExpressions.Regex.Match(json.text, @"""cardCentre""\s*:\s*([0-9.]+)");
            return m.Success ? float.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture) : 0f;
        }

        private static TextAsset EnemyJson(int index) => AssetDatabase.LoadAssetAtPath<TextAsset>(
            $"{CampaignArtFolder}Stages/{CampaignRoster.StageScene(index)}/Frames/Enemy.json");

        /// <summary>
        /// Campaign: the chain of command. The blurred city (dimmed, red underglow) with fog, sparks and scanlines; a
        /// glitching title; and eight dossier cards, GRUNT to GENERAL, joined by a
        /// chain line: number and name, and a black silhouette lit from behind. CampaignMenu colours them
        /// by progress (TARGET / ELIMINATED / CLASSIFIED) and opens the VS screen for the one picked. BACK and Escape go back.
        /// </summary>
        private static void BuildCampaign()
        {
            var (scene, canvas) = NewMenuScene();
            var art = CreateFullscreenBackground(canvas, CityBlurPath);
            var mono = AssetDatabase.LoadAssetAtPath<Font>(MonoFontPath) ?? _font;
            var glow = LoadSprite(FxFolder + "Glow.png");
            var hover = LoadClip("UiHover");
            var click = LoadClip("UiClick");

            var dim = CreateFractionImage(art != null ? art : canvas, "Dim", (Vector2.zero, Vector2.one));
            dim.color = new Color(0.01f, 0f, 0.03f, 0.8f);
            var underglow = CreateFractionImage(canvas, "RedUnderglow", (new Vector2(-0.2f, -0.35f), new Vector2(1.2f, 0.45f)));
            underglow.sprite = glow;
            underglow.color = new Color(CampaignRed.r, CampaignRed.g, CampaignRed.b, 0.16f);
            var fog = AddMenuAtmosphere(canvas, glow, null);
            AddCampaignMusic();

            // --- header ---
            var header = new GameObject("Header", typeof(RectTransform));
            header.transform.SetParent(canvas, false);
            Place(header.GetComponent<RectTransform>(), new Vector2(0, 380), new Vector2(1600, 260));
            header.AddComponent<UiEntrance>().Configure(0.1f, new Vector2(0f, 30f));
            var titleGlow = CreateFractionImage(header.transform, "TitleGlow", (Vector2.zero, Vector2.one));
            titleGlow.sprite = glow;
            titleGlow.color = new Color(0.2f, 0.85f, 1f, 0.16f);
            titleGlow.rectTransform.offsetMin = new Vector2(120f, 60f);
            titleGlow.rectTransform.offsetMax = new Vector2(-120f, -50f);
            var title = MonoText(header.transform, "Title", "CHAIN OF COMMAND", 96, Cyan, mono, new Vector2(0, 20), new Vector2(1600, 120));
            var shadow = title.gameObject.AddComponent<Shadow>();
            shadow.effectColor = new Color(0f, 0f, 0f, 0.85f);
            shadow.effectDistance = new Vector2(4, -4);
            title.gameObject.AddComponent<GlitchText>();
            var divider = CreateFractionImage(header.transform, "Divider", (new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f)));
            divider.sprite = glow;
            divider.color = new Color(Cyan.r, Cyan.g, Cyan.b, 0.9f);
            Place(divider.rectTransform, new Vector2(0, -50), new Vector2(1100, 8));

            // --- the chain: a line through the cards, and arrows between them ---
            const float cardW = 196f, cardH = 480f, gap = 22f, cardY = -50f;
            int count = CampaignRoster.Count;
            float x0 = -(count * cardW + (count - 1) * gap) / 2f + cardW / 2f;
            var chain = CreateFractionImage(canvas, "ChainLine", (new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f)));
            chain.sprite = glow;
            chain.color = new Color(CampaignRed.r, CampaignRed.g, CampaignRed.b, 0.5f);
            float chainWidth = count * (cardW + gap) + 60f;
            Place(chain.rectTransform, new Vector2(0, cardY), new Vector2(chainWidth, 10f));
            var links = new Text[count - 1];
            for (int i = 0; i < count - 1; i++)
            {
                float x = x0 + i * (cardW + gap) + (cardW + gap) / 2f;
                var arrow = MonoText(canvas, $"Link_{i}", ">", 30, new Color(CampaignRed.r, CampaignRed.g, CampaignRed.b, 0.85f),
                    mono, new Vector2(x, cardY), new Vector2(gap + 10f, 40f));
                // Pops in as the chain line's drawing head reaches it (CampaignMenu draws the line).
                float reach = 1f - Mathf.Sqrt(1f - Mathf.Clamp01((x + chainWidth / 2f) / chainWidth));   // inverse of its ease-out
                arrow.gameObject.AddComponent<UiEntrance>().Configure(
                    CampaignMenu.ChainDrawStart + CampaignMenu.ChainDrawSeconds * reach, new Vector2(0f, -20f), 0.25f);
                links[i] = arrow;
            }

            // --- the cards ---
            var menu = new GameObject("CampaignMenu").AddComponent<CampaignMenu>();
            var so = new SerializedObject(menu);
            var cardsProp = so.FindProperty("cards");
            cardsProp.arraySize = count;
            for (int i = 0; i < count; i++)
            {
                var rank = CampaignRoster.Ranks[i];
                var go = new GameObject($"Card_{i + 1:00}_{rank.Name}", typeof(RectTransform));
                go.transform.SetParent(canvas, false);
                Place(go.GetComponent<RectTransform>(), new Vector2(x0 + i * (cardW + gap), cardY), new Vector2(cardW, cardH));
                var fill = go.AddComponent<Image>();
                fill.color = PanelFill;
                var button = go.AddComponent<Button>();
                button.targetGraphic = fill;
                button.transition = Selectable.Transition.None;
                var frame = AddNeonFrame(go.transform, CampaignRed, false);

                // The top row: the rank's number on the left, its name centred on the card.
                var number = MonoText(go.transform, "Number", $"{i + 1:00}", 26, new Color(TextLight.r, TextLight.g, TextLight.b, 0.7f),
                    mono, new Vector2(-cardW / 2f + 34f, cardH / 2f - 28f), new Vector2(60, 34));
                number.alignment = TextAnchor.MiddleLeft;
                var nameLabel = MonoText(go.transform, "Name", rank.Name, rank.Name.Length > 8 ? 21 : 24, Color.white, mono,
                    new Vector2(0f, cardH / 2f - 28f), new Vector2(cardW - 12f, 34));
                nameLabel.alignment = TextAnchor.MiddleCenter;

                var backlight = CreateFractionImage(go.transform, "Backlight", (new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f)));
                backlight.sprite = glow;
                backlight.color = new Color(CampaignRed.r, CampaignRed.g, CampaignRed.b, 0.55f);
                Place(backlight.rectTransform, new Vector2(0, 5), new Vector2(cardW + 90f, 380));
                var silhouette = CreateFractionImage(go.transform, "Silhouette", (new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f)));
                silhouette.sprite = EnemyPortrait(i, out bool isSilhouette);
                silhouette.preserveAspect = true;
                silhouette.color = isSilhouette ? Color.black : Color.white;
                Place(silhouette.rectTransform, new Vector2(0, 5), new Vector2(cardW - 12f, 366));   // between the name row and the plate

                // The name plate along the bottom: the enemy's own name (the rank is in the top row); the feet stand on it.
                var plate = CreateFractionImage(go.transform, "NamePlate", (new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f)));
                plate.color = new Color(0f, 0f, 0f, 0.55f);
                Place(plate.rectTransform, new Vector2(0, -cardH / 2f + 34f), new Vector2(cardW - 12f, 52));
                if (!string.IsNullOrEmpty(rank.Fighter))
                    MonoText(go.transform, "FighterName", rank.Fighter, rank.Fighter.Length > 8 ? 24 : 28, Color.white, mono,
                        new Vector2(0, -cardH / 2f + 34f), new Vector2(cardW - 12f, 52));

                AddNeonHighlight(go, CampaignRed, frame, true);
                // Dealt in left to right (CampaignMenu times the chain and the lock brackets to this).
                go.AddComponent<UiEntrance>().Configure(CampaignMenu.CardEntranceStart + i * CampaignMenu.CardEntranceStep,
                    new Vector2(0f, -90f), CampaignMenu.CardEntranceSeconds);
                go.AddComponent<RogueProtocol.Audio.UiSound>().Configure(hover, click);

                var e = cardsProp.GetArrayElementAtIndex(i);
                e.FindPropertyRelative("button").objectReferenceValue = button;
                e.FindPropertyRelative("silhouette").objectReferenceValue = silhouette;
                e.FindPropertyRelative("portrait").boolValue = !isSilhouette;
                var idle = EnemyIdleFrames(i, out float idleFps);
                SetArray(e.FindPropertyRelative("idleFrames"), idle);
                e.FindPropertyRelative("idleFps").floatValue = idleFps;
                e.FindPropertyRelative("idleBox").vector4Value = EnemyIdleBox(i);
                e.FindPropertyRelative("cardCentre").floatValue = EnemyCardCentre(i);
                e.FindPropertyRelative("backlight").objectReferenceValue = backlight;
                e.FindPropertyRelative("nameLabel").objectReferenceValue = nameLabel;
                SetArray(e.FindPropertyRelative("frame"), frame.ToArray());
            }

            var back = CreateNeonButton(canvas, "BackButton", "BACK", new Vector2(-760, -450), false, mono, 0.7f,
                hover, click, new Vector2(240, 84));

            AddScanlinesAndDrift(canvas, art, fog);

            so.FindProperty("backButton").objectReferenceValue = back;
            so.FindProperty("chainLine").objectReferenceValue = chain;
            SetArray(so.FindProperty("links"), links);
            so.FindProperty("deniedSound").objectReferenceValue = LoadClip("GlitchHit");
            so.ApplyModifiedPropertiesWithoutUndo();
            Save(scene, SceneNames.Campaign);
        }

        /// <summary>
        /// The VS screen (campaign): the blurred city split down a slanted bright seam, cyan behind the player on the
        /// left and red behind the enemy on the right, with speed streaks racing in; the fighter's portrait (their
        /// character select idle frame) and the enemy's (a silhouette lit from behind until they have art); name
        /// plates; a big chromatic VS; and a white flash on top. VersusScreen plays it and cuts to the fight.
        /// </summary>
        private static void BuildVersus()
        {
            var (scene, canvas) = NewMenuScene();
            var mono = AssetDatabase.LoadAssetAtPath<Font>(MonoFontPath) ?? _font;
            var glow = LoadSprite(FxFolder + "Glow.png");
            var white = LoadSprite(FxFolder + "WhiteSquare.png");

            var root = new GameObject("ShakeRoot", typeof(RectTransform));
            root.transform.SetParent(canvas, false);
            FitFraction(root.GetComponent<RectTransform>(), Vector2.zero, Vector2.one);
            var art = CreateFullscreenBackground(root.transform, CityBlurPath);
            var dim = CreateFractionImage(art != null ? art : root.transform, "Dim", (Vector2.zero, Vector2.one));
            dim.color = new Color(0.01f, 0.01f, 0.03f, 0.72f);
            Image Wash(string n, (Vector2, Vector2) rect, Color c)
            {
                var w = CreateFractionImage(root.transform, n, rect);
                w.sprite = glow;
                w.color = c;
                return w;
            }
            Wash("LeftWash", (new Vector2(-0.35f, -0.25f), new Vector2(0.75f, 1.25f)), new Color(0.05f, 0.7f, 1f, 0.38f));
            Wash("RightWash", (new Vector2(0.25f, -0.25f), new Vector2(1.35f, 1.25f)), new Color(1f, 0.12f, 0.22f, 0.42f));

            // Speed streaks (moved by VersusScreen).
            var rng = new System.Random(7);
            RectTransform[] Streaks(string side, Color c)
            {
                var list = new List<RectTransform>();
                for (int i = 0; i < 14; i++)
                {
                    var s = CreateFractionImage(root.transform, $"Streak{side}_{i}", (new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f)));
                    s.sprite = glow;
                    s.color = new Color(c.r, c.g, c.b, 0.25f + 0.35f * (float)rng.NextDouble());
                    Place(s.rectTransform, new Vector2((side == "L" ? -1 : 1) * (200f + 1100f * (float)rng.NextDouble()),
                        -480f + 960f * (float)rng.NextDouble()), new Vector2(260f + 520f * (float)rng.NextDouble(), 6f + 10f * (float)rng.NextDouble()));
                    list.Add(s.rectTransform);
                }
                return list.ToArray();
            }
            var streaksL = Streaks("L", new Color(0.4f, 0.95f, 1f));
            var streaksR = Streaks("R", new Color(1f, 0.35f, 0.4f));

            // The slanted seam between the two sides.
            var seamGlow = CreateFractionImage(root.transform, "SeamGlow", (new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f)));
            seamGlow.sprite = glow;
            seamGlow.color = new Color(1f, 1f, 1f, 0.35f);
            Place(seamGlow.rectTransform, Vector2.zero, new Vector2(120, 1600));
            seamGlow.rectTransform.localEulerAngles = new Vector3(0, 0, -10);
            var seam = CreateFractionImage(root.transform, "Seam", (new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f)));
            seam.sprite = white;
            seam.color = new Color(1f, 1f, 1f, 0.9f);
            Place(seam.rectTransform, Vector2.zero, new Vector2(6, 1600));
            seam.rectTransform.localEulerAngles = new Vector3(0, 0, -10);

            // --- the two fighters ---
            RectTransform Side(string n, float x)
            {
                var g = new GameObject(n, typeof(RectTransform));
                g.transform.SetParent(root.transform, false);
                Place(g.GetComponent<RectTransform>(), new Vector2(x, 0), new Vector2(900, 1080));
                return g.GetComponent<RectTransform>();
            }
            var left = Side("PlayerSide", -480);
            var right = Side("EnemySide", 480);
            var leftGlow = CreateFractionImage(left, "Glow", (new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f)));
            leftGlow.sprite = glow;
            leftGlow.color = new Color(Cyan.r, Cyan.g, Cyan.b, 0.35f);
            Place(leftGlow.rectTransform, new Vector2(0, 40), new Vector2(760, 980));
            var leftPortrait = CreateFractionImage(left, "Portrait", (new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f)));
            leftPortrait.preserveAspect = true;
            Place(leftPortrait.rectTransform, new Vector2(0, 20), new Vector2(700, 900));
            var backlight = CreateFractionImage(right, "Backlight", (new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f)));
            backlight.sprite = glow;
            backlight.color = new Color(CampaignRed.r, CampaignRed.g, CampaignRed.b, 0.6f);
            Place(backlight.rectTransform, new Vector2(0, 40), new Vector2(820, 1000));
            var rightPortrait = CreateFractionImage(right, "Portrait", (new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f)));
            rightPortrait.preserveAspect = true;
            Place(rightPortrait.rectTransform, new Vector2(0, 20), new Vector2(700, 900));

            // --- name plates ---
            (RectTransform plate, Text name, Text tag, List<Graphic> frame) Plate(string n, float x, Color accent, TextAnchor align)
            {
                var g = new GameObject(n, typeof(RectTransform));
                g.transform.SetParent(root.transform, false);
                Place(g.GetComponent<RectTransform>(), new Vector2(x, -405), new Vector2(760, 150));
                var f = g.AddComponent<Image>();
                f.color = new Color(0.01f, 0.02f, 0.05f, 0.85f);
                f.raycastTarget = false;
                var fr = AddNeonFrame(g.transform, accent, true);
                var tag = MonoText(g.transform, "Tag", "", 24, new Color(TextLight.r, TextLight.g, TextLight.b, 0.8f), mono,
                    new Vector2(0, 38), new Vector2(680, 34));
                tag.alignment = align;
                var name = MonoText(g.transform, "Name", "", 76, accent, mono, new Vector2(0, -16), new Vector2(680, 90));
                name.alignment = align;
                var sh = name.gameObject.AddComponent<Shadow>();
                sh.effectColor = new Color(0f, 0f, 0f, 0.9f);
                sh.effectDistance = new Vector2(4, -4);
                return (g.GetComponent<RectTransform>(), name, tag, fr);
            }
            var lp = Plate("PlayerPlate", -480, Cyan, TextAnchor.MiddleLeft);
            var rp = Plate("EnemyPlate", 480, CampaignRed, TextAnchor.MiddleRight);

            // --- VS ---
            var vs = new GameObject("VS", typeof(RectTransform));
            vs.transform.SetParent(root.transform, false);
            Place(vs.GetComponent<RectTransform>(), new Vector2(0, 60), new Vector2(560, 400));
            var vsGlow = CreateFractionImage(vs.transform, "Glow", (Vector2.zero, Vector2.one));
            vsGlow.sprite = glow;
            vsGlow.color = new Color(1f, 1f, 1f, 0.6f);
            vsGlow.rectTransform.offsetMin = new Vector2(-80f, -40f);
            vsGlow.rectTransform.offsetMax = new Vector2(80f, 40f);
            var vsText = MonoText(vs.transform, "Text", "VS", 300, Color.white, mono, Vector2.zero, Vector2.zero);
            FitFraction(vsText.rectTransform, Vector2.zero, Vector2.one);
            var cyanEdge = vsText.gameObject.AddComponent<Shadow>();          // chromatic split: cyan one way, red the other
            cyanEdge.effectColor = new Color(Cyan.r, Cyan.g, Cyan.b, 0.9f);
            cyanEdge.effectDistance = new Vector2(-9, 4);
            var redEdge = vsText.gameObject.AddComponent<Shadow>();
            redEdge.effectColor = new Color(CampaignRed.r, CampaignRed.g, CampaignRed.b, 0.9f);
            redEdge.effectDistance = new Vector2(9, -4);
            vsText.gameObject.AddComponent<GlitchText>();


            var scan = CreateFullscreenRaw(canvas, "Scanlines", LoadRepeatingTexture(FxFolder + "Scanlines.png", FilterMode.Point),
                new Rect(0, 0, 1f, 270f), new Color(1f, 1f, 1f, 0.10f));
            var vignette = CreateFractionImage(canvas, "Vignette", (Vector2.zero, Vector2.one));
            vignette.sprite = LoadSprite(FxFolder + "Vignette.png");
            var flash = CreateFractionImage(canvas, "Flash", (Vector2.zero, Vector2.one));
            flash.color = new Color(1f, 1f, 1f, 0f);

            // --- who can appear: every fighter (their character select idle frame) and every enemy ---
            var screen = new GameObject("VersusScreen").AddComponent<VersusScreen>();
            var so = new SerializedObject(screen);
            int fighters = PlaceholderFighters.Length;
            var portraits = new Sprite[fighters];
            var mirrored = so.FindProperty("fighterMirrored");
            var names = so.FindProperty("fighterNames");
            var accents = so.FindProperty("fighterAccents");
            mirrored.arraySize = names.arraySize = accents.arraySize = fighters;
            for (int i = 0; i < fighters; i++)
            {
                var f = PlaceholderFighters[i];
                var frames = LoadMenuFrames(f.folder);
                portraits[i] = frames?.idle.FirstOrDefault() ?? frames?.standUp.LastOrDefault();
                // Fighters drawn on the right of the locker room face left, into the room: mirror them to face the enemy.
                bool faceLeft = frames != null && (frames.layout.rect[0] + frames.layout.rect[2]) / 2f > 512f;
                mirrored.GetArrayElementAtIndex(i).boolValue = faceLeft;
                names.GetArrayElementAtIndex(i).stringValue = f.name;
                accents.GetArrayElementAtIndex(i).colorValue = f.accent;
            }
            SetArray(so.FindProperty("fighterPortraits"), portraits);
            int enemies = CampaignRoster.Count;
            var enemyPortraits = new Sprite[enemies];
            var isSilhouette = so.FindProperty("enemyIsSilhouette");
            isSilhouette.arraySize = enemies;
            for (int i = 0; i < enemies; i++)
            {
                enemyPortraits[i] = EnemyPortrait(i, out bool sil);
                isSilhouette.GetArrayElementAtIndex(i).boolValue = sil;
            }
            SetArray(so.FindProperty("enemyPortraits"), enemyPortraits);

            so.FindProperty("shakeRoot").objectReferenceValue = root.GetComponent<RectTransform>();
            so.FindProperty("leftSide").objectReferenceValue = left;
            so.FindProperty("rightSide").objectReferenceValue = right;
            so.FindProperty("leftPortrait").objectReferenceValue = leftPortrait;
            so.FindProperty("rightPortrait").objectReferenceValue = rightPortrait;
            so.FindProperty("rightBacklight").objectReferenceValue = backlight;
            var leftAccents = new List<Graphic> { leftGlow };
            leftAccents.AddRange(lp.frame);
            SetArray(so.FindProperty("leftAccents"), leftAccents.ToArray());
            so.FindProperty("leftPlate").objectReferenceValue = lp.plate;
            so.FindProperty("rightPlate").objectReferenceValue = rp.plate;
            so.FindProperty("leftName").objectReferenceValue = lp.name;
            so.FindProperty("leftTag").objectReferenceValue = lp.tag;
            so.FindProperty("rightName").objectReferenceValue = rp.name;
            so.FindProperty("rightTag").objectReferenceValue = rp.tag;
            so.FindProperty("vs").objectReferenceValue = vs.GetComponent<RectTransform>();
            SetArray(so.FindProperty("vsGraphics"), new Graphic[] { vsText, vsGlow });
            so.FindProperty("flash").objectReferenceValue = flash;
            SetArray(so.FindProperty("streaksLeft"), streaksL);
            SetArray(so.FindProperty("streaksRight"), streaksR);
            so.FindProperty("slideSound").objectReferenceValue = LoadClip("GlitchHit");
            so.FindProperty("slamSound").objectReferenceValue = LoadClip("RevealBoom");
            so.FindProperty("outSound").objectReferenceValue = LoadClip("Combat/HitHeavy");
            so.ApplyModifiedPropertiesWithoutUndo();
            Save(scene, SceneNames.Versus);
        }

        /// <summary>Imports a character image as a crisp sprite whose pivot sits at the feet.</summary>
        private static Sprite ImportCharacterSprite(string path, float pixelsPerUnit, Vector2 pivot)
        {
            if (!(AssetImporter.GetAtPath(path) is TextureImporter importer))
            {
                Debug.LogWarning($"Character art not found at {path}.");
                return null;
            }
            // Only re-import when a setting differs: there are thousands of frames, and re-importing each one (and so
            // repacking its atlas) on every regenerate made it slow.
            if (ApplySpriteSettings(importer, pixelsPerUnit, pivot)) importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Sprite>(path);
        }

        /// <summary>
        /// Gives a whole folder's worth of frames their sprite settings in one batch, before they are loaded one by
        /// one. New frames come in with default settings; fixing them one at a time re-imports each straight away,
        /// and each re-import repacks the frames' atlas from scratch (about 10 s each: a fighter's new frames took
        /// most of an hour). In a batch Unity imports them together and packs the atlas once.
        /// </summary>
        private static void PrepareCharacterSprites(IEnumerable<string> paths, float pixelsPerUnit, Vector2 pivot)
        {
            var toFix = paths.Select(p => AssetImporter.GetAtPath(p) as TextureImporter)
                .Where(i => i != null && !SpriteSettingsUpToDate(i, pixelsPerUnit, pivot)).ToList();
            if (toFix.Count == 0) return;
            AssetDatabase.StartAssetEditing();
            try
            {
                foreach (var importer in toFix)
                {
                    ApplySpriteSettings(importer, pixelsPerUnit, pivot);
                    importer.SaveAndReimport();            // queued until StopAssetEditing
                }
            }
            finally
            {
                AssetDatabase.StopAssetEditing();
            }
        }

        private static bool SpriteSettingsUpToDate(TextureImporter importer, float pixelsPerUnit, Vector2 pivot)
        {
            var settings = new TextureImporterSettings();
            importer.ReadTextureSettings(settings);
            return importer.textureType == TextureImporterType.Sprite &&
                   importer.spriteImportMode == SpriteImportMode.Single &&
                   Mathf.Approximately(importer.spritePixelsPerUnit, pixelsPerUnit) &&
                   !importer.mipmapEnabled && importer.alphaIsTransparency &&
                   importer.textureCompression == TextureImporterCompression.Uncompressed &&
                   settings.spriteAlignment == (int)SpriteAlignment.Custom &&
                   (settings.spritePivot - pivot).sqrMagnitude < 1e-10f;
        }

        /// <summary>Sets a character sprite's import settings; false if they were already right (nothing to do).</summary>
        private static bool ApplySpriteSettings(TextureImporter importer, float pixelsPerUnit, Vector2 pivot)
        {
            if (SpriteSettingsUpToDate(importer, pixelsPerUnit, pivot)) return false;
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.spritePixelsPerUnit = pixelsPerUnit;
            importer.mipmapEnabled = false;
            importer.alphaIsTransparency = true;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            var settings = new TextureImporterSettings();
            importer.ReadTextureSettings(settings);
            settings.spriteAlignment = (int)SpriteAlignment.Custom;
            settings.spritePivot = pivot;
            importer.SetTextureSettings(settings);
            return true;
        }

        private const string ArenaBackgroundPath = "Assets/Art/Backgrounds/TrainingRoom.png";
        private const string UnlitSpriteMaterial =
            "Packages/com.unity.render-pipelines.universal/Runtime/Materials/Sprite-Unlit-Default.mat";
        // The arena art is 1920x1080 at 108 px per unit, so it exactly fills the 10-unit-tall camera.
        private const float ArenaPixelsPerUnit = 108f;
        // Where the fighters' feet touch the floor: toward the front of the training mat (pixel row 860 of 1080;
        // the mat's neon border runs from about row 745 at the back to 935 at the front).
        private const float ArenaGroundY = 5f - 860f / ArenaPixelsPerUnit;

        // Each fighter's side-view arena sprites live in ArenaFrames next to their character select art
        // (SENTRY's are made by Tools/make_fighter1_arena_frames.py).

        [System.Serializable]
        private class ArenaFramesLayout
        {
            public float[] pivot;
            public float pixelsPerUnit = 100f;
            public float idleFps = 12f, runFps = 24f, crouchFps = 24f;
            public float runSpeed = 5.5f, crouchWalkSpeed = 2.5f;
            public int crouchWalkMatch = 6;
            public int subframes = 1;
            public float attackFps = 36f, blockFps = 30f;
            public float uppercutFps = 60f, kickFps = 60f, backflipFps = 48f;
            public int punchHit = 8, uppercutHit = 30, kickHit = 36;
            public float[] backflipAir;
            public float[] eye;
            // Fighters with their own K chain (Kick1 / Kick2 / Kick3), a sweep (DownKick) and a special pose (Piston).
            public float sweepFps = 48f, specialFps = 48f;
            public int chain2Hit = 10, chain3Hit = 17, sweepHit = 15;
            // Piston Strike: the sole when the leg locks out (units from the feet) and its timing in seconds.
            public float[] pistonFoot;
            public float pistonCharge = 0.35f, pistonHold = 0.16f, pistonRetract = 0.12f;
            // While the special charges: the Piston frame held, and the raised leg's joints and the standing foot in it
            // (units from the feet), where the charge's glow and steam go.
            public int pistonHoldFrame = 12;
            public float[] pistonHip, pistonKnee, pistonAnkle, pistonStandingFoot;
            // Pistol Shot: where the bullet leaves her hand in the special's pose (units from the feet).
            public float[] muzzle;
            // Measured from the renders where the frames come from a render script that records them (0 / empty:
            // keep TrainingFighter's values): how far ahead each move connects, and how high the foot / fist is.
            public float attackReach, uppercutReach, kickReach, sweepReach;
            public float[] impactHeights;
            public float sweepImpactHeight = -1f;
        }

        // EyeTrack.json (Tools/fighter1_arena_frames.py eyetrack): the eye in every frame, for EyeLightning.
        [System.Serializable]
        private class EyeTrackFrame
        {
            public string name;
            public float x, y, depth;
        }

        [System.Serializable]
        private class EyeTrackFile
        {
            public EyeTrackFrame[] frames;
        }

        /// <summary>
        /// Training arena: SENTRY (side-view frames driven by TrainingFighter), a holographic sparring
        /// dummy made from the same frames, and the HUD (health, energy, special, dummy health, popups).
        /// </summary>
        [System.Serializable]
        private class DeathFramesLayout
        {
            public float[] pivot;
            public float pixelsPerUnit = ArenaPixelsPerUnit;
            public float fps = 30f;
        }

        /// <summary>
        /// The campaign knockout fall (Death_NN, made by Tools/make_death_frames.py): DeathFrames next to ArenaFrames,
        /// cropped to its own box (a lying body is wide) with its own pivot. None if the fighter has no such folder.
        /// </summary>
        private static (Sprite[] frames, float fps) LoadDeathFrames(string arenaFolder)
        {
            string folder = Path.GetDirectoryName(arenaFolder).Replace('\\', '/') + "/DeathFrames";
            string json = folder + "/Death.json";
            if (!SceneFingerprint.Exists(json)) return (new Sprite[0], 30f);
            var layout = JsonUtility.FromJson<DeathFramesLayout>(SceneFingerprint.Read(json));
            var pivot = layout.pivot?.Length == 2 ? new Vector2(layout.pivot[0], layout.pivot[1]) : new Vector2(0.5f, 0f);
            SceneFingerprint.Folder(folder);
            var paths = AssetDatabase.FindAssets("t:Texture2D", new[] { folder })
                .Select(AssetDatabase.GUIDToAssetPath)
                .Where(path => Path.GetFileName(path).StartsWith("Death_"))
                .OrderBy(path => path, System.StringComparer.Ordinal)
                .ToArray();
            PrepareCharacterSprites(paths, layout.pixelsPerUnit, pivot);
            var frames = paths.Select(path => ImportCharacterSprite(path, layout.pixelsPerUnit, pivot))
                .Where(sprite => sprite != null).ToArray();
            if (frames.Length > 0) EnsureFrameAtlas(folder, tightPacking: true);
            return (frames, layout.fps);
        }

        /// <summary>A fighter's arena frames folder: ArenaFrames next to their character select art.</summary>
        private static string ArenaFolderFor(string fighterFolder) => fighterFolder + "/ArenaFrames";

        private static bool HasArenaFrames(string fighterFolder) =>
            SceneFingerprint.Exists(ArenaFolderFor(fighterFolder) + "/Arena.json");

        /// <summary>
        /// One fighter's training kit, built under <paramref name="kitRoot"/>: the fighter (side-view frames driven
        /// by TrainingFighter), their special, and a hologram test dummy made from their own frames. Returns false if
        /// the fighter has no arena frames.
        /// </summary>
        private static bool AddTrainingFighter(Scene scene, Material unlit, TrainingHud hud, string framesFolder,
                                               string fighterName, Transform kitRoot)
        {
            string json = framesFolder + "/Arena.json";
            if (!SceneFingerprint.Exists(json))
            {
                Debug.LogWarning($"Training fighter frames missing in {framesFolder}. " +
                                 "Run Tools/fighter1_arena_frames.py and Tools/make_fighter1_arena_frames.py.");
                return false;
            }
            var layout = JsonUtility.FromJson<ArenaFramesLayout>(SceneFingerprint.Read(json));
            var pivot = layout.pivot?.Length == 2 ? new Vector2(layout.pivot[0], layout.pivot[1]) : new Vector2(0.5f, 0f);
            SceneFingerprint.Folder(framesFolder);               // added or removed frames change the scene
            var paths = AssetDatabase.FindAssets("t:Texture2D", new[] { framesFolder })
                .Select(AssetDatabase.GUIDToAssetPath)
                .OrderBy(path => path, System.StringComparer.Ordinal)
                .ToArray();
            PrepareCharacterSprites(paths, layout.pixelsPerUnit, pivot);      // new frames: one batch, one atlas pack
            Sprite[] Group(string prefix) => paths
                .Where(path => Path.GetFileName(path).StartsWith(prefix + "_"))
                .Select(path => ImportCharacterSprite(path, layout.pixelsPerUnit, pivot))
                .Where(sprite => sprite != null)
                .ToArray();
            var idle = Group("Idle");
            var run = Group("Run");
            var jump = Group("Jump");
            var crouch = Group("Crouch");
            var crouchWalk = Group("CrouchWalk");
            Sprite[] GroupOr(string prefix, string fallback) => Group(prefix) is var g && g.Length > 0 ? g : Group(fallback);
            // SENTRY's frames are named Punch / Uppercut / Kick; a kicker's are Kick1 / UpKick / ForwardKick. SOUL's
            // own chain and sweep are Chain2 / Chain3 / Sweep.
            var attack = GroupOr("Punch", "Kick1");          // K (the first hit of the chain)
            var chain2 = GroupOr("Kick2", "Chain2");
            var chain3 = GroupOr("Kick3", "Chain3");
            var uppercut = GroupOr("Uppercut", "UpKick");    // W + K
            var kick = GroupOr("Kick", "ForwardKick");       // A / D + K
            var backflip = Group("Backflip");                // S + K
            var sweep = GroupOr("DownKick", "Sweep");        // S + K for fighters without a backflip
            var special = GroupOr("Piston", "Rush");         // the pose while the special runs (Piston Strike / Soul Rush)
            var block = Group("Block");
            var blockHit = Group("BlockHit");
            var holoIdle = Group("HoloIdle");          // bright scanlined copies for the sparring dummy
            EnsureFrameAtlas(framesFolder, tightPacking: true);   // drawn by SpriteRenderers: trimmed to the outline
            var (death, deathFps) = LoadDeathFrames(framesFolder);

            var fighter = new GameObject(fighterName);
            fighter.transform.SetParent(kitRoot, false);
            fighter.transform.position = new Vector3(-3.5f, ArenaGroundY, 0f);

            // Soft shadow on the floor under his feet.
            var shadowSprite = LoadSprite(FxFolder + "Glow.png");
            Transform shadow = null;
            if (shadowSprite != null)
            {
                var shadowRenderer = new GameObject("Shadow").AddComponent<SpriteRenderer>();
                shadowRenderer.transform.SetParent(fighter.transform, false);
                shadowRenderer.sprite = shadowSprite;
                shadowRenderer.color = new Color(0f, 0f, 0f, 0.6f);
                shadowRenderer.sortingOrder = 5;
                if (unlit != null) shadowRenderer.sharedMaterial = unlit;
                var size = shadowSprite.bounds.size;
                shadowRenderer.transform.localScale = new Vector3(1.9f / size.x, 0.35f / size.y, 1f);
                shadow = shadowRenderer.transform;
            }

            var body = new GameObject("Body").AddComponent<SpriteRenderer>();
            body.transform.SetParent(fighter.transform, false);
            body.sprite = idle.Length > 0 ? idle[0] : null;
            body.sortingOrder = 10;
            // Unlit: the scene has no 2D lights and the frames already have their lighting rendered in.
            if (unlit != null) body.sharedMaterial = unlit;

            // His look: blue lightning crackling off his eye, following the eye through every frame.
            string trackPath = framesFolder + "/EyeTrack.json";
            if (FighterTuning.HasEyeLightning(fighterName) && SceneFingerprint.Exists(trackPath) && shadowSprite != null)
            {
                var track = JsonUtility.FromJson<EyeTrackFile>(SceneFingerprint.Read(trackPath));
                if (track?.frames != null && track.frames.Length > 0)
                {
                    var lightning = new GameObject("EyeLightning");
                    lightning.transform.SetParent(fighter.transform, false);
                    var stance = track.frames.FirstOrDefault(f => f.name == "Idle_000") ?? track.frames[0];
                    var eyeLightning = lightning.AddComponent<EyeLightning>();
                    eyeLightning.Configure(body, unlit, shadowSprite,
                        track.frames.Select(f => f.name).ToArray(),
                        track.frames.Select(f => new Vector3(f.x, f.y, f.depth)).ToArray(),
                        new Vector2(stance.x, stance.y));
                }
            }


            // Sparring dummy and HUD only once there are attacks to use them with; until then he just moves.
            bool combat = true;    // the hologram test dummy (it only takes hits) and its health bar
            var dummy = combat
                ? AddTrainingDummy(scene, unlit, shadowSprite,
                    holoIdle.Length > 0 ? holoIdle : idle,
                    holoIdle.Length > 0 ? layout.idleFps / 2f : layout.idleFps)
                : null;
            if (dummy != null) dummy.transform.SetParent(kitRoot, true);

            var controller = fighter.AddComponent<TrainingFighter>();
            var so = new SerializedObject(controller);
            so.FindProperty("body").objectReferenceValue = body;
            SetArray(so.FindProperty("idle"), idle);
            SetArray(so.FindProperty("run"), run);
            SetArray(so.FindProperty("jump"), jump);
            so.FindProperty("moveSpeed").floatValue = layout.runSpeed;
            SetArray(so.FindProperty("crouch"), crouch);
            SetArray(so.FindProperty("crouchWalk"), crouchWalk);
            so.FindProperty("crouchWalkFps").floatValue = layout.runFps;
            so.FindProperty("crouchWalkSpeed").floatValue = layout.crouchWalkSpeed;
            so.FindProperty("crouchWalkMatch").intValue = layout.crouchWalkMatch;
            so.FindProperty("groundAcceleration").floatValue = 80f;     // quick starts and stops: less foot sliding
            so.FindProperty("groundDeceleration").floatValue = 100f;
            // Frame-index settings were tuned for 24 fps frames; in-betweens double the frame count.
            int sub = Mathf.Max(1, layout.subframes);
            so.FindProperty("landingCrouchFrame").intValue = 6 * sub;
            so.FindProperty("landingRecoverFps").floatValue = 45f * sub;
            so.FindProperty("idleFps").floatValue = layout.idleFps;
            so.FindProperty("runFps").floatValue = layout.runFps;
            so.FindProperty("crouchFps").floatValue = layout.crouchFps;
            so.FindProperty("shadow").objectReferenceValue = shadow;
            SetArray(so.FindProperty("attack"), attack);
            SetArray(so.FindProperty("uppercut"), uppercut);
            SetArray(so.FindProperty("kick"), kick);
            SetArray(so.FindProperty("backflip"), backflip);
            so.FindProperty("uppercutFps").floatValue = layout.uppercutFps;
            so.FindProperty("kickFps").floatValue = layout.kickFps;
            so.FindProperty("backflipFps").floatValue = layout.backflipFps;
            so.FindProperty("attackHitFrame").intValue = layout.punchHit;
            so.FindProperty("uppercutHitFrame").intValue = layout.uppercutHit;
            so.FindProperty("kickHitFrame").intValue = layout.kickHit;
            if (layout.backflipAir?.Length == 2)
                so.FindProperty("backflipAirFrames").vector2IntValue = new Vector2Int((int)layout.backflipAir[0], (int)layout.backflipAir[1]);
            SetArray(so.FindProperty("chain2"), chain2);
            SetArray(so.FindProperty("chain3"), chain3);
            SetArray(so.FindProperty("sweep"), sweep);
            SetArray(so.FindProperty("special"), special);
            so.FindProperty("chain2HitFrame").intValue = layout.chain2Hit;
            so.FindProperty("chain3HitFrame").intValue = layout.chain3Hit;
            so.FindProperty("sweepHitFrame").intValue = layout.sweepHit;
            so.FindProperty("sweepFps").floatValue = layout.sweepFps;
            so.FindProperty("specialFps").floatValue = layout.specialFps;
            void SetIfMeasured(string field, float value)
            {
                if (value > 0f) so.FindProperty(field).floatValue = value;
            }
            SetIfMeasured("attackReach", layout.attackReach);
            SetIfMeasured("uppercutReach", layout.uppercutReach);
            SetIfMeasured("kickReach", layout.kickReach);
            SetIfMeasured("sweepReach", layout.sweepReach);
            if (layout.impactHeights?.Length == 4)
                so.FindProperty("impactHeights").vector4Value = new Vector4(layout.impactHeights[0], layout.impactHeights[1],
                                                                            layout.impactHeights[2], layout.impactHeights[3]);
            if (layout.sweepImpactHeight >= 0f) so.FindProperty("sweepImpactHeight").floatValue = layout.sweepImpactHeight;
            SetArray(so.FindProperty("block"), block);
            SetArray(so.FindProperty("blockHit"), blockHit);
            SetArray(so.FindProperty("death"), death);
            so.FindProperty("deathFps").floatValue = deathFps;
            so.FindProperty("attackFps").floatValue = layout.attackFps;
            so.FindProperty("blockFps").floatValue = layout.blockFps;
            so.FindProperty("opponent").objectReferenceValue = dummy;
            so.FindProperty("hud").objectReferenceValue = hud;

            // Movement and combat sounds (Tools/make_combat_sfx.py).
            var steps = so.FindProperty("footsteps");
            steps.arraySize = 3;
            for (int k = 0; k < 3; k++) steps.GetArrayElementAtIndex(k).objectReferenceValue = CombatClip($"Footstep{k + 1}");
            so.FindProperty("jumpSound").objectReferenceValue = CombatClip("Jump");
            so.FindProperty("landSound").objectReferenceValue = CombatClip("Land");
            so.FindProperty("crouchSound").objectReferenceValue = CombatClip("Crouch");
            so.FindProperty("whooshLight").objectReferenceValue = CombatClip("WhooshLight");
            so.FindProperty("whooshHeavy").objectReferenceValue = CombatClip("WhooshHeavy");
            so.FindProperty("backflipSound").objectReferenceValue = CombatClip("Backflip");
            so.FindProperty("hitLight").objectReferenceValue = CombatClip("HitPunch");
            so.FindProperty("hitHeavy").objectReferenceValue = CombatClip("HitHeavy");
            so.FindProperty("holoHit").objectReferenceValue = CombatClip("HoloHit");
            so.FindProperty("blockRaise").objectReferenceValue = CombatClip("BlockRaise");
            so.FindProperty("blockImpact").objectReferenceValue = CombatClip("BlockImpact");

            // Special (L): the eye laser, from the eye position found by Tools/fighter1_arena_frames.py.
            var beam = ImportCharacterSprite(FxFolder + "LaserBeam.png", 100f, new Vector2(0.5f, 0.5f));
            if (beam != null && shadowSprite != null && idle.Length > 0 && layout.eye?.Length == 2 &&
                !FighterTuning.UsesSoulRush(fighterName))         // SOUL's special is the rush
            {
                var frameSize = idle[0].rect.size;
                var eye = new Vector2((layout.eye[0] - pivot.x) * frameSize.x / layout.pixelsPerUnit,
                                      (layout.eye[1] - pivot.y) * frameSize.y / layout.pixelsPerUnit);
                var laserGo = new GameObject("EyeLaser");
                laserGo.transform.SetParent(fighter.transform, false);
                var laser = laserGo.AddComponent<EyeLaser>();
                var lso = new SerializedObject(laser);
                lso.FindProperty("beamSprite").objectReferenceValue = beam;
                lso.FindProperty("glowSprite").objectReferenceValue = shadowSprite;
                lso.FindProperty("ringSprite").objectReferenceValue =
                    ImportCharacterSprite(FxFolder + "LaserRing.png", 100f, new Vector2(0.5f, 0.5f));
                lso.FindProperty("material").objectReferenceValue = unlit;
                lso.FindProperty("eyeOffset").vector2Value = eye;
                lso.FindProperty("chargeSound").objectReferenceValue = CombatClip("LaserCharge");
                lso.FindProperty("fireSound").objectReferenceValue = CombatClip("LaserBeam");
                lso.ApplyModifiedPropertiesWithoutUndo();
                so.FindProperty("eyeLaser").objectReferenceValue = laser;
            }

            // Special (L): Piston Strike, for fighters whose Arena.json says where the sole is when the leg locks out.
            if (layout.pistonFoot?.Length == 2 && layout.eye?.Length != 2)
            {
                var pistonGo = new GameObject("PistonStrike");
                pistonGo.transform.SetParent(fighter.transform, false);
                var piston = pistonGo.AddComponent<PistonStrike>();
                var pso = new SerializedObject(piston);
                pso.FindProperty("square").objectReferenceValue = LoadSprite(FxFolder + "WhiteSquare.png");
                pso.FindProperty("glow").objectReferenceValue = shadowSprite;
                pso.FindProperty("ring").objectReferenceValue =
                    ImportCharacterSprite(FxFolder + "LaserRing.png", 100f, new Vector2(0.5f, 0.5f));
                pso.FindProperty("material").objectReferenceValue = unlit;
                pso.FindProperty("footOffset").vector2Value = new Vector2(layout.pistonFoot[0], layout.pistonFoot[1]);
                // pistonCharge is when the leg locks out in the frames. The charge-up itself (PistonStrike.chargeSeconds)
                // is longer: he holds the chambered pose until it is done.
                pso.FindProperty("poseHitFrame").intValue = Mathf.RoundToInt(layout.pistonCharge * layout.specialFps);
                pso.FindProperty("body").objectReferenceValue = body.transform;
                pso.FindProperty("poseHoldFrame").intValue = layout.pistonHoldFrame;
                void Point(string field, float[] v)
                {
                    if (v?.Length == 2) pso.FindProperty(field).vector2Value = new Vector2(v[0], v[1]);
                }
                Point("chargeHip", layout.pistonHip);
                Point("chargeKnee", layout.pistonKnee);
                Point("chargeFoot", layout.pistonAnkle);
                Point("standingFoot", layout.pistonStandingFoot);
                pso.FindProperty("holdSeconds").floatValue = Mathf.Max(0.05f, layout.pistonHold - 0.06f);   // minus the stroke
                pso.FindProperty("retractSeconds").floatValue = layout.pistonRetract;
                pso.FindProperty("chargeSound").objectReferenceValue = CombatClip("BlockRaise");
                pso.FindProperty("fireSound").objectReferenceValue = CombatClip("WhooshHeavy");
                pso.ApplyModifiedPropertiesWithoutUndo();
                so.FindProperty("pistonStrike").objectReferenceValue = piston;
            }

            // Special (L): AQUASTAR's Pistol Shot, a bullet (see PistolShot). Its muzzle is measured from her hand in the
            // special's pose (Arena.json); without it the component's default is used.
            if (fighterName == AquaStarName)
            {
                var shotGo = new GameObject("PistolShot");
                shotGo.transform.SetParent(fighter.transform, false);
                var shot = shotGo.AddComponent<PistolShot>();
                var sho = new SerializedObject(shot);
                sho.FindProperty("square").objectReferenceValue = LoadSprite(FxFolder + "WhiteSquare.png");
                sho.FindProperty("glow").objectReferenceValue = shadowSprite;
                sho.FindProperty("ring").objectReferenceValue =
                    ImportCharacterSprite(FxFolder + "LaserRing.png", 100f, new Vector2(0.5f, 0.5f));
                sho.FindProperty("material").objectReferenceValue = unlit;
                if (layout.muzzle?.Length == 2) sho.FindProperty("muzzleOffset").vector2Value = new Vector2(layout.muzzle[0], layout.muzzle[1]);
                sho.FindProperty("fireSound").objectReferenceValue = CombatClip("HitHeavy");     // placeholder: no gunshot sound yet
                sho.FindProperty("impactSound").objectReferenceValue = CombatClip("HoloHit");
                sho.ApplyModifiedPropertiesWithoutUndo();
                so.FindProperty("pistolShot").objectReferenceValue = shot;
            }

            // Special (L): SOUL's Soul Rush, a dash through the target leaving afterimages (see SoulRush).
            if (FighterTuning.UsesSoulRush(fighterName))
            {
                var rushGo = new GameObject("SoulRush");
                rushGo.transform.SetParent(fighter.transform, false);
                var rush = rushGo.AddComponent<SoulRush>();
                var rso = new SerializedObject(rush);
                rso.FindProperty("body").objectReferenceValue = body;
                rso.FindProperty("square").objectReferenceValue = LoadSprite(FxFolder + "WhiteSquare.png");
                rso.FindProperty("glow").objectReferenceValue = shadowSprite;
                rso.FindProperty("material").objectReferenceValue = unlit;
                rso.FindProperty("chargeSound").objectReferenceValue = CombatClip("BlockRaise");
                rso.FindProperty("dashSound").objectReferenceValue = CombatClip("WhooshHeavy");
                FighterTuning.ApplySoulRush(fighterName, rso);
                rso.ApplyModifiedPropertiesWithoutUndo();
                so.FindProperty("soulRush").objectReferenceValue = rush;
            }

            // The fighter's own stats (reach, damage, knockback...): Assets/Scripts/Editor/FighterTuning.cs.
            FighterTuning.Apply(fighterName, so);
            so.ApplyModifiedPropertiesWithoutUndo();

            if (dummy != null)
            {
                var dso = new SerializedObject(dummy);
                dso.FindProperty("target").objectReferenceValue = controller;
                dso.FindProperty("hud").objectReferenceValue = hud;
                dso.FindProperty("koSound").objectReferenceValue = CombatClip("DummyKO");
                dso.FindProperty("resetSound").objectReferenceValue = CombatClip("DummyReset");
                dso.ApplyModifiedPropertiesWithoutUndo();
            }
            return true;
        }

        /// <summary>Translucent neon copy of the fighter, facing the player, for sparring.</summary>
        private static TrainingDummy AddTrainingDummy(Scene scene, Material unlit, Sprite glow,
                                                      Sprite[] idle, float idleFps)
        {
            var go = new GameObject("HoloDummy");
            SceneManager.MoveGameObjectToScene(go, scene);
            go.transform.position = new Vector3(3.5f, ArenaGroundY, 0f);

            if (glow != null)
            {
                var pad = new GameObject("Projector").AddComponent<SpriteRenderer>();   // glowing floor pad
                pad.transform.SetParent(go.transform, false);
                pad.sprite = glow;
                pad.color = new Color(0.2f, 0.85f, 1f, 0.45f);
                pad.sortingOrder = 5;
                if (unlit != null) pad.sharedMaterial = unlit;
                var size = glow.bounds.size;
                pad.transform.localScale = new Vector3(2.2f / size.x, 0.4f / size.y, 1f);
            }

            var body = new GameObject("Body").AddComponent<SpriteRenderer>();
            body.transform.SetParent(go.transform, false);
            body.sprite = idle.Length > 0 ? idle[0] : null;
            body.sortingOrder = 8;
            if (unlit != null) body.sharedMaterial = unlit;

            var dummy = go.AddComponent<TrainingDummy>();
            var so = new SerializedObject(dummy);
            so.FindProperty("body").objectReferenceValue = body;
            SetArray(so.FindProperty("idle"), idle);
            so.FindProperty("idleFps").floatValue = idleFps;
            so.ApplyModifiedPropertiesWithoutUndo();
            return dummy;
        }

        /// <summary>
        /// SENTRY's status panel (top left) in the menus' neon-terminal style: a dark panel (no border); his name,
        /// unit tag and HP readout; a segmented neon health bar with a glow
        /// and a pale damage trail behind it; a thin energy bar (the laser needs it full) and the laser's
        /// status. With <paramref name="withDummy"/>, the sparring dummy's bar (top right). Popups use the mono font.
        /// </summary>
        private class StatusPanel
        {
            public RectTransform health, lag, energy;
            public Image glow;
            public Text hp, special, name, tag;
        }

        /// <summary>
        /// A see-through status panel in a top corner: name, tag and HP readout; a 10-block neon health bar (one
        /// block per 10 HP) with a glow and a pale damage trail; optionally a thin energy bar and a status line.
        /// </summary>
        private static StatusPanel BuildStatusPanel(Transform parent, Font mono, Sprite glow, string name, string tag,
                                                    Color accent, bool right, bool withEnergy, int maxHp)
        {
            var result = new StatusPanel();
            var panel = new GameObject(name + "Panel", typeof(RectTransform)).AddComponent<Image>();
            panel.transform.SetParent(parent, false);
            panel.color = new Color(PanelFill.r, PanelFill.g, PanelFill.b, 0.1f);    // see-through: the room shows behind
            panel.raycastTarget = false;
            var prt = panel.rectTransform;
            var corner = right ? new Vector2(1f, 1f) : new Vector2(0f, 1f);
            prt.anchorMin = prt.anchorMax = prt.pivot = corner;
            prt.anchoredPosition = new Vector2(right ? -36f : 36f, -36f);
            prt.sizeDelta = new Vector2(640f, withEnergy ? 150f : 104f);
            panel.gameObject.AddComponent<UiEntrance>().Configure(0.2f, new Vector2(right ? 70f : -70f, 0f));

            // Layout is mirrored on the right-hand panel; x is measured from the panel's outer edge.
            float X(float x) => right ? 640f - x : x;
            var Near = right ? TextAnchor.MiddleRight : TextAnchor.MiddleLeft;
            var Far = right ? TextAnchor.MiddleLeft : TextAnchor.MiddleRight;
            Text Label(string n, string text, int size, Color color, float x, float y, float w, TextAnchor align)
            {
                var label = MonoText(panel.transform, n, text, size, color, mono, Vector2.zero, new Vector2(w, size * 1.4f));
                var r = label.rectTransform;
                r.anchorMin = r.anchorMax = new Vector2(0f, 1f);
                r.pivot = new Vector2(align == TextAnchor.MiddleRight ? 1f : 0f, 0.5f);
                r.anchoredPosition = new Vector2(X(x), y);
                label.alignment = align;
                return label;
            }
            var title = Label("Name", name, 36, accent, 30f, -30f, 320f, Near);
            title.gameObject.AddComponent<Shadow>().effectColor = new Color(0f, 0f, 0f, 0.8f);
            result.name = title;
            float tagX = 30f + Mathf.Max(name.Length, 6) * 20f + 14f;         // mono: about 20 units per character at 36
            result.tag = Label("Tag", tag, 18, new Color(0.55f, 0.65f, 0.75f, 0.9f), tagX, -34f, 220f, Near);
            result.hp = Label("HP", $"HP {maxHp} / {maxHp}", 20, TextLight, 616f, -32f, 220f, Far);

            // A track with a solid frame behind it, FrameWidth units wider on every side. (Not an Outline effect:
            // its 1-unit offset copies fall between pixels when the canvas is scaled down, so edges vanish.)
            const float FrameWidth = 2f;
            RectTransform Track(string n, float y, float height, float width, Color frameColor)
            {
                var frame = new GameObject(n + "Frame", typeof(RectTransform)).AddComponent<Image>();
                frame.transform.SetParent(panel.transform, false);
                frame.color = frameColor;
                frame.raycastTarget = false;
                var fr = frame.rectTransform;
                fr.anchorMin = fr.anchorMax = new Vector2(0f, 1f);
                fr.pivot = new Vector2(right ? 1f : 0f, 1f);
                fr.anchoredPosition = new Vector2(X(30f) + (right ? FrameWidth : -FrameWidth), y + FrameWidth);
                fr.sizeDelta = new Vector2(width + FrameWidth * 2f, height + FrameWidth * 2f);
                var image = new GameObject(n, typeof(RectTransform)).AddComponent<Image>();
                image.transform.SetParent(panel.transform, false);
                image.color = new Color(0.01f, 0.02f, 0.04f, 0.95f);
                image.raycastTarget = false;
                var r = image.rectTransform;
                r.anchorMin = r.anchorMax = new Vector2(0f, 1f);
                r.pivot = new Vector2(right ? 1f : 0f, 1f);
                r.anchoredPosition = new Vector2(X(30f), y);
                r.sizeDelta = new Vector2(width, height);
                return r;
            }
            RectTransform Fill(Transform p, string n, Color color, float inset)
            {
                var f = new GameObject(n, typeof(RectTransform)).AddComponent<Image>();
                f.transform.SetParent(p, false);
                f.color = color;
                f.raycastTarget = false;
                var r = f.rectTransform;
                r.anchorMin = Vector2.zero;
                r.anchorMax = Vector2.one;
                r.offsetMin = new Vector2(inset, inset);
                r.offsetMax = new Vector2(-inset, -inset);
                return r;
            }

            if (glow != null)
            {
                result.glow = new GameObject("HealthGlow", typeof(RectTransform)).AddComponent<Image>();
                result.glow.transform.SetParent(panel.transform, false);
                result.glow.sprite = glow;
                result.glow.color = new Color(accent.r, accent.g, accent.b, 0.35f);
                result.glow.raycastTarget = false;
                var g = result.glow.rectTransform;
                g.anchorMin = g.anchorMax = new Vector2(0f, 1f);
                g.pivot = new Vector2(0.5f, 0.5f);
                g.anchoredPosition = new Vector2(320f, -75f);
                g.sizeDelta = new Vector2(586f + 60f, 30f + 44f);
            }
            var healthTrack = Track("HealthBar", -60f, 30f, 586f, new Color(accent.r, accent.g, accent.b, 0.7f));
            result.lag = Fill(healthTrack, "DamageTrail", Color.Lerp(accent, Color.white, 0.75f) * new Color(1f, 1f, 1f, 0.75f), 4f);
            result.health = Fill(healthTrack, "Fill", accent, 4f);
            var shine = Fill(result.health, "Shine", Color.Lerp(accent, Color.white, 0.6f) * new Color(1f, 1f, 1f, 0.45f), 0f);
            shine.anchorMin = new Vector2(0f, 0.62f);
            int blocks = Mathf.Max(1, maxHp / 10);                            // one block per 10 HP
            for (int i = 1; i < blocks; i++)
            {
                var d = new GameObject("Segment", typeof(RectTransform)).AddComponent<Image>();
                d.transform.SetParent(healthTrack, false);
                d.color = new Color(0.01f, 0.02f, 0.04f, 0.9f);
                d.raycastTarget = false;
                var r = d.rectTransform;
                r.anchorMin = new Vector2(i / (float)blocks, 0f);
                r.anchorMax = new Vector2(i / (float)blocks, 1f);
                r.sizeDelta = new Vector2(3f, 0f);
            }

            if (withEnergy)
            {
                var energyTrack = Track("EnergyBar", -100f, 12f, 420f, new Color(Cyan.r, Cyan.g, Cyan.b, 0.5f));
                result.energy = Fill(energyTrack, "Fill", Cyan, 2f);
                Label("EnergyTag", "NRG", 16, new Color(0.55f, 0.65f, 0.75f, 0.9f), 460f, -106f, 60f, Near);
                result.special = Label("SpecialLabel", "", 18, TextLight, 30f, -130f, 420f, Near);
            }
            return result;
        }

        /// <summary>
        /// Arena HUD: SENTRY's status panel (top left: health, energy, laser status) and, with
        /// <paramref name="withDummy"/>, the test dummy's (top right: health). Popups use the mono font.
        /// </summary>
        // The HUD's panel colours (name, health bar, its frame and glow): green for the player whoever is picked, red for
        // the opponent. TrainingHud paints the same at runtime, so scenes built before this match too.
        private static readonly Color PlayerHudColor = new Color(0.2f, 1f, 0.45f);
        private static readonly Color OpponentHudColor = new Color(1f, 0.2f, 0.25f);

        private static TrainingHud AddTrainingHud(Transform canvas, bool withDummy)
        {
            var mono = AssetDatabase.LoadAssetAtPath<Font>(MonoFontPath) ?? _font;
            var glow = LoadSprite(FxFolder + "Glow.png");
            var hudGo = new GameObject("TrainingHud", typeof(RectTransform));
            hudGo.transform.SetParent(canvas, false);
            FitFraction(hudGo.GetComponent<RectTransform>(), Vector2.zero, Vector2.one);
            var hud = hudGo.AddComponent<TrainingHud>();
            var t = hudGo.transform;

            var player = BuildStatusPanel(t, mono, glow, "SENTRY", "// UNIT 01", PlayerHudColor, false, true, 100);
            var dummy = withDummy
                ? BuildStatusPanel(t, mono, glow, "HOLO DUMMY", "// TARGET", OpponentHudColor, true, false, 100)
                : null;

            var popup = MonoText(t, "PopupTemplate", "", 36, Color.white, mono, Vector2.zero, new Vector2(500, 70));
            popup.gameObject.AddComponent<Outline>().effectColor = new Color(0f, 0f, 0f, 0.85f);

            var so = new SerializedObject(hud);
            so.FindProperty("playerNameText").objectReferenceValue = player.name;
            so.FindProperty("playerTagText").objectReferenceValue = player.tag;
            so.FindProperty("playerHealthFill").objectReferenceValue = player.health;
            so.FindProperty("playerHealthLag").objectReferenceValue = player.lag;
            so.FindProperty("playerHealthGlow").objectReferenceValue = player.glow;
            so.FindProperty("playerHealthText").objectReferenceValue = player.hp;
            so.FindProperty("playerEnergyFill").objectReferenceValue = player.energy;
            so.FindProperty("specialLabel").objectReferenceValue = player.special;
            so.FindProperty("dummyHealthFill").objectReferenceValue = dummy?.health;
            so.FindProperty("dummyHealthLag").objectReferenceValue = dummy?.lag;
            so.FindProperty("dummyHealthText").objectReferenceValue = dummy?.hp;
            so.FindProperty("popupTemplate").objectReferenceValue = popup;
            so.ApplyModifiedPropertiesWithoutUndo();
            return hud;
        }


        /// <summary>
        /// Training arena in the training room: SENTRY runs with A / D, jumps with W and crouches with S.
        /// </summary>
        // Each fighter's training kit is its own scene here (Kit_NAME), loaded next to the arena for the picked fighter only.
        private const string KitFolder = "Assets/Scenes/Kits";

        /// <summary>
        /// One scene per fighter with arena frames: their training kit (the fighter, their hologram dummy, their
        /// special), saved switched off for TrainingSetup to load, connect and switch on. Kit scenes of fighters no
        /// longer on the roster are deleted. Returns each kit's fighter index, name, HUD special name and scene name.
        /// </summary>
        private static List<(int index, string name, string special, string sceneName)> BuildTrainingKits(Material unlit)
        {
            Directory.CreateDirectory(KitFolder);
            var kits = new List<(int index, string name, string special, string sceneName)>();
            for (int i = 0; i < PlaceholderFighters.Length; i++)
            {
                var f = PlaceholderFighters[i];
                if (!HasArenaFrames(f.folder)) continue;
                var kitScene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                var kitRoot = new GameObject($"Kit_{f.name}");
                SceneManager.MoveGameObjectToScene(kitRoot, kitScene);
                // No HUD in a kit scene: TrainingSetup connects the arena's HUD when it loads the kit.
                if (!AddTrainingFighter(kitScene, unlit, null, ArenaFolderFor(f.folder), f.name, kitRoot.transform))
                    continue;
                string special = FighterTuning.SpecialName(f.name) ??
                    (kitRoot.GetComponentInChildren<EyeLaser>(true) != null ? "LASER"
                    : kitRoot.GetComponentInChildren<PistonStrike>(true) != null ? "PISTON"
                    : kitRoot.GetComponentInChildren<PistolShot>(true) != null ? "PISTOL"
                    : kitRoot.GetComponentInChildren<SoulRush>(true) != null ? "RUSH" : "SPECIAL");
                kitRoot.SetActive(false);             // TrainingSetup switches it on once it's connected
                string sceneName = $"Kit_{f.name}";
                string path = $"{KitFolder}/{sceneName}.unity";
                EditorSceneManager.SaveScene(kitScene, path);
                SceneFingerprint.AlsoScene(path);     // its art counts toward the arena scene's changes
                kits.Add((i, f.name, special, sceneName));
            }
            // Kit scenes left over from fighters who are no longer on the roster.
            foreach (var old in Directory.GetFiles(KitFolder, "Kit_*.unity"))
                if (!kits.Any(k => Path.GetFileNameWithoutExtension(old) == k.sceneName))
                    AssetDatabase.DeleteAsset(old.Replace('\\', '/'));
            return kits;
        }

        private static void BuildGameplay()
        {
            var kits = BuildTrainingKits(AssetDatabase.LoadAssetAtPath<Material>(UnlitSpriteMaterial));
            var (scene, canvas) = NewMenuScene();

            // Background: a world-space sprite behind the fighters.
            var bgSprite = ImportCharacterSprite(ArenaBackgroundPath, ArenaPixelsPerUnit, new Vector2(0.5f, 0.5f));
            if (bgSprite != null)
            {
                var bg = new GameObject("ArenaBackground").AddComponent<SpriteRenderer>();
                bg.sprite = bgSprite;
                bg.sortingOrder = -100;
                // Unlit: the scene has no 2D lights and the art already has its lighting painted in.
                var unlit = AssetDatabase.LoadAssetAtPath<Material>(UnlitSpriteMaterial);
                if (unlit != null) bg.sharedMaterial = unlit;
                AddArenaAmbience(scene, unlit);
            }
            else
            {
                Debug.LogWarning($"Arena background missing at {ArenaBackgroundPath}.");
            }


            // Training room ambience (Tools/make_arena_ambience.py): hum, vents, the city outside, neon, holograms.
            var roomTone = new GameObject("TrainingRoomAmbience", typeof(AudioSource));
            SceneManager.MoveGameObjectToScene(roomTone, scene);
            roomTone.AddComponent<RogueProtocol.Audio.AmbientLoop>().Configure(LoadClip("TrainingRoomAmbience"), 0.45f);

            // HUD (neon-terminal style), filled in for the picked fighter by TrainingSetup.
            var unlitMat = AssetDatabase.LoadAssetAtPath<Material>(UnlitSpriteMaterial);
            var hud = AddTrainingHud(canvas, true);

            // Impact effects (sparks, flash, ring, shake) where hits connect, shared by every fighter.
            var impactGo = new GameObject("ImpactFx");
            SceneManager.MoveGameObjectToScene(impactGo, scene);
            var iso = new SerializedObject(impactGo.AddComponent<ImpactFx>());
            iso.FindProperty("glow").objectReferenceValue = LoadSprite(FxFolder + "Glow.png");
            iso.FindProperty("ring").objectReferenceValue = ImportCharacterSprite(FxFolder + "LaserRing.png", 100f, new Vector2(0.5f, 0.5f));
            iso.FindProperty("material").objectReferenceValue = unlitMat;
            iso.ApplyModifiedPropertiesWithoutUndo();

            // The fighters' kits: TrainingSetup loads the picked one's scene next to the arena.
            var setupGo = new GameObject("TrainingSetup");
            SceneManager.MoveGameObjectToScene(setupGo, scene);
            var setup = setupGo.AddComponent<TrainingSetup>();
            var sso = new SerializedObject(setup);
            var kitsProp = sso.FindProperty("kits");
            kitsProp.arraySize = kits.Count;
            for (int k = 0; k < kits.Count; k++)
            {
                var e = kitsProp.GetArrayElementAtIndex(k);
                e.FindPropertyRelative("fighterIndex").intValue = kits[k].index;
                e.FindPropertyRelative("fighterName").stringValue = kits[k].name;
                e.FindPropertyRelative("unitTag").stringValue = $"// UNIT {k + 1:00}";   // playable fighters: 01, 02, ...
                e.FindPropertyRelative("specialName").stringValue = kits[k].special;
                e.FindPropertyRelative("sceneName").stringValue = kits[k].sceneName;
            }
            sso.FindProperty("hud").objectReferenceValue = hud;
            sso.ApplyModifiedPropertiesWithoutUndo();
            if (kits.Count == 0) Debug.LogWarning("No fighter has arena frames: the training arena is empty.");

            var mono = AssetDatabase.LoadAssetAtPath<Font>(MonoFontPath) ?? _font;
            AddControlsBar(canvas, mono, new[] { ("A D", "RUN"), ("W", "JUMP"), ("S", "CROUCH"), ("J", "BLOCK"), ("K", "ATTACK"), ("L", "SPECIAL") });
            var quit = CreateNeonButton(canvas, "QuitButton", "MAIN MENU", new Vector2(740, -462), false, mono, 0.4f,
                LoadClip("UiHover"), LoadClip("UiClick"), new Vector2(320, 84));

            var arenaMenu = new GameObject("ArenaMenu").AddComponent<ArenaMenu>();
            Assign(arenaMenu, "quitButton", quit);

            // P (or Start) pauses the fight: RESUME / SETTINGS / quit.
            var pause = new SerializedObject(new GameObject("PauseMenu").AddComponent<PauseMenu>());
            pause.FindProperty("font").objectReferenceValue = mono;
            pause.FindProperty("hoverSound").objectReferenceValue = LoadClip("UiHover");
            pause.FindProperty("clickSound").objectReferenceValue = LoadClip("UiClick");
            pause.FindProperty("pauseSound").objectReferenceValue = LoadClip("GlitchHit");
            pause.ApplyModifiedPropertiesWithoutUndo();

            // Combat simulation boot as the arena loads: readout, scan-line render-in, neon on, dummy built, FIGHT!
            var introGo = new GameObject("TrainingIntro");
            SceneManager.MoveGameObjectToScene(introGo, scene);
            var intro = new SerializedObject(introGo.AddComponent<TrainingIntro>());
            intro.FindProperty("font").objectReferenceValue = mono;
            intro.FindProperty("setup").objectReferenceValue = setup;
            var ambienceRoot = scene.GetRootGameObjects().FirstOrDefault(g => g.name == "ArenaAmbience");
            intro.FindProperty("ambienceRoot").objectReferenceValue = ambienceRoot != null ? ambienceRoot.transform : null;
            var reveal = new[] { hud.gameObject, canvas.Find("Controls")?.gameObject, quit.gameObject }
                .Where(g => g != null).ToArray();
            var revealProp = intro.FindProperty("revealAfter");
            revealProp.arraySize = reveal.Length;
            for (int k = 0; k < reveal.Length; k++) revealProp.GetArrayElementAtIndex(k).objectReferenceValue = reveal[k];
            intro.FindProperty("typeSound").objectReferenceValue = LoadClip("TypeClick");
            intro.FindProperty("beepSound").objectReferenceValue = LoadClip("BootBeep");
            intro.FindProperty("scanSound").objectReferenceValue = LoadClip("NeonPowerOn");
            intro.FindProperty("fightSound").objectReferenceValue = LoadClip("RevealBoom");
            intro.ApplyModifiedPropertiesWithoutUndo();
            Save(scene, SceneNames.Gameplay);
        }

        /// <summary>Arena art pixel (1920x1080, from the top-left) to world position: the art is centred on the
        /// origin at ArenaPixelsPerUnit.</summary>
        private static Vector3 ArenaPx(float x, float y) =>
            new Vector3((x - 960f) / ArenaPixelsPerUnit, (540f - y) / ArenaPixelsPerUnit, 0f);

        /// <summary>
        /// Brings the training room to life, all world-space sprites between the background (order -100) and the
        /// fighter: humming ceiling lights (one stuttering), wall light strips, buzzing neon signs (the red COMBAT
        /// SIMULATION sign cuts out more often), pulsing holo target projectors with rising sparks, a scan line over
        /// the left hologram screen, breathing floor neon, flying cars outside the window (clipped to the glass)
        /// and dust drifting through the light. Positions are pixels of the 1920x1080 art.
        /// </summary>
        private static void AddArenaAmbience(Scene scene, Material unlit)
        {
            var glow = LoadSprite(FxFolder + "Glow.png");
            if (glow == null) return;
            var root = new GameObject("ArenaAmbience");
            SceneManager.MoveGameObjectToScene(root, scene);

            SpriteRenderer Glow(string name, float x0, float y0, float x1, float y1, Color color, int order)
            {
                var sr = new GameObject(name).AddComponent<SpriteRenderer>();
                sr.transform.SetParent(root.transform, false);
                sr.sprite = glow;
                sr.color = new Color(color.r, color.g, color.b, 0f);
                sr.sortingOrder = order;
                if (unlit != null) sr.sharedMaterial = unlit;
                sr.transform.position = ArenaPx((x0 + x1) / 2f, (y0 + y1) / 2f);
                var size = glow.bounds.size;
                sr.transform.localScale = new Vector3((x1 - x0) / ArenaPixelsPerUnit / size.x,
                                                      (y1 - y0) / ArenaPixelsPerUnit / size.y, 1f);
                return sr;
            }
            void Flicker(SpriteRenderer sr, float alpha, float stutters) =>
                sr.gameObject.AddComponent<SpriteFlicker>().Configure(alpha, stutters);
            void Pulse(SpriteRenderer sr, float min, float max, float period, float phase) =>
                sr.gameObject.AddComponent<SpritePulse>().Configure(min, max, period, phase);

            var coolWhite = new Color(0.8f, 0.92f, 1f);
            var cyan = new Color(0.25f, 0.9f, 1f);
            var pink = new Color(1f, 0.35f, 0.85f);
            var red = new Color(1f, 0.2f, 0.25f);

            // Ceiling lights (the left one is failing) and the slanted wall strips.
            Flicker(Glow("CeilingLight", 860, 30, 1065, 90, new Color(0.8f, 0.75f, 1f), -60), 0.5f, 0.04f);
            Flicker(Glow("CeilingLightLeft", 380, 85, 555, 130, coolWhite, -60), 0.4f, 0.6f);
            Flicker(Glow("CeilingLightRight", 1385, 85, 1560, 130, coolWhite, -60), 0.4f, 0.05f);
            Flicker(Glow("WallStripLeft", 130, 160, 260, 225, cyan, -60), 0.35f, 0.08f);
            Flicker(Glow("WallStripRight", 1665, 175, 1810, 225, new Color(0.4f, 0.6f, 1f), -60), 0.35f, 0.08f);

            // Neon signs in the city and on the wall.
            Flicker(Glow("Sign_RogueProtocol", 370, 235, 550, 385, pink, -62), 0.3f, 0.05f);
            Flicker(Glow("Sign_Bogue", 585, 275, 735, 332, cyan, -62), 0.3f, 0.12f);
            Flicker(Glow("Sign_GenCorp", 1345, 325, 1490, 422, cyan, -62), 0.32f, 0.07f);
            Flicker(Glow("Sign_Cybernetics", 1405, 445, 1575, 542, new Color(0.85f, 0.4f, 1f), -62), 0.3f, 0.06f);
            Flicker(Glow("Sign_CombatSimulation", 1690, 355, 1925, 505, red, -62), 0.38f, 0.25f);
            Flicker(Glow("RightMonitor", 1770, 640, 1900, 725, cyan, -62), 0.25f, 0.2f);

            // Left hologram screen: a soft glow and a scan line sweeping down it.
            Flicker(Glow("HoloScreen", 0, 265, 240, 490, cyan, -62), 0.22f, 0.15f);
            var scan = Glow("HoloScreenScan", 15, 0, 225, 14, new Color(0.6f, 1f, 1f), -61);
            scan.gameObject.AddComponent<SpriteScanLine>().Configure(ArenaPx(120, 290), ArenaPx(120, 465), 1.3f, 2.8f, 0.55f, 0.6f);

            // Holo target projectors: cones breathing out of step, sparks rising off them.
            Pulse(Glow("HoloConeA", 560, 500, 668, 670, cyan, -58), 0.15f, 0.45f, 2.2f, 0f);
            Pulse(Glow("HoloConeB", 707, 500, 815, 670, cyan, -58), 0.15f, 0.45f, 2.2f, 0.5f);
            foreach (var (name, x) in new[] { ("HoloSparksA", 613f), ("HoloSparksB", 760f) })
            {
                var sparks = new GameObject(name);
                sparks.transform.SetParent(root.transform, false);
                var lo = ArenaPx(x - 35f, 665f);
                var hi = ArenaPx(x + 35f, 520f);
                sparks.AddComponent<FloatingMotes>().Configure(glow, unlit, 8,
                    Rect.MinMaxRect(lo.x, lo.y, hi.x, hi.y), new Vector2(0.03f, 0.07f), new Vector2(0.03f, 0.35f),
                    new Color(0.6f, 1f, 1f, 0.8f), -57);
            }

            // Floor neon around the training mat: slow breathing, cool on the left, warm on the right.
            Pulse(Glow("FloorNeonBackLeft", 250, 730, 960, 765, cyan, -70), 0.12f, 0.32f, 4f, 0f);
            Pulse(Glow("FloorNeonBackRight", 960, 730, 1640, 765, pink, -70), 0.12f, 0.32f, 4f, 0.25f);
            Pulse(Glow("FloorNeonFrontLeft", 0, 925, 960, 965, cyan, -70), 0.12f, 0.3f, 4f, 0.5f);
            Pulse(Glow("FloorNeonFrontRight", 960, 925, 1920, 965, red, -70), 0.12f, 0.3f, 4f, 0.75f);

            // Flying cars outside, only visible through the window glass.
            var square = ImportCharacterSprite(FxFolder + "WhiteSquare.png", 8f, new Vector2(0.5f, 0.5f));
            var carLights = LoadSprite(FxFolder + "CarLights.png");
            var carTrail = LoadSprite(FxFolder + "CarTrail.png");
            if (square != null && carLights != null && carTrail != null)
            {
                var window = new GameObject("WindowMask").AddComponent<SpriteMask>();
                window.transform.SetParent(root.transform, false);
                window.sprite = square;
                window.transform.position = ArenaPx((352f + 1585f) / 2f, (215f + 625f) / 2f);
                window.transform.localScale = new Vector3((1585f - 352f) / ArenaPixelsPerUnit, (625f - 215f) / ArenaPixelsPerUnit, 1f);
                var traffic = new GameObject("SkyTraffic");
                traffic.transform.SetParent(root.transform, false);
                var lo = ArenaPx(352f, 470f);
                var hi = ArenaPx(1585f, 250f);
                traffic.AddComponent<SkyTraffic>().Configure(carLights, carTrail, unlit, 6,
                    Rect.MinMaxRect(lo.x, lo.y, hi.x, hi.y), -85);
            }

            // Dust drifting through the light in front of the window.
            var dust = new GameObject("Dust");
            dust.transform.SetParent(root.transform, false);
            var dlo = ArenaPx(300f, 800f);
            var dhi = ArenaPx(1650f, 250f);
            dust.AddComponent<FloatingMotes>().Configure(glow, unlit, 40, Rect.MinMaxRect(dlo.x, dlo.y, dhi.x, dhi.y),
                new Vector2(0.03f, 0.08f), new Vector2(0.08f, 0.06f), new Color(0.75f, 0.88f, 1f, 0.45f), -40);
        }

        /// <summary>Bottom-left controls: each key as a small framed keycap, then what it does.</summary>
        private static void AddControlsBar(Transform canvas, Font mono, (string keys, string action)[] entries)
        {
            var bar = new GameObject("Controls", typeof(RectTransform));
            bar.transform.SetParent(canvas, false);
            var brt = bar.GetComponent<RectTransform>();
            brt.anchorMin = brt.anchorMax = brt.pivot = new Vector2(0f, 0f);
            brt.anchoredPosition = new Vector2(48f, 40f);
            brt.sizeDelta = new Vector2(900f, 56f);
            bar.AddComponent<UiEntrance>().Configure(0.35f, new Vector2(-60f, 0f));

            const float cap = 46f, gap = 8f, groupGap = 40f;
            float x = 0f;
            foreach (var (keys, action) in entries)
            {
                foreach (var key in keys.Split(' '))
                {
                    var keycap = new GameObject($"Key_{key}", typeof(RectTransform)).AddComponent<Image>();
                    keycap.transform.SetParent(bar.transform, false);
                    keycap.color = PanelFill;
                    keycap.raycastTarget = false;
                    var krt = keycap.rectTransform;
                    krt.anchorMin = krt.anchorMax = krt.pivot = new Vector2(0f, 0.5f);
                    krt.anchoredPosition = new Vector2(x, 0f);
                    krt.sizeDelta = new Vector2(cap, cap);
                    AddNeonFrame(keycap.transform, Cyan, false);
                    var label = MonoText(keycap.transform, "Key", key, 26, Cyan, mono, Vector2.zero, Vector2.zero);
                    FitFraction(label.rectTransform, Vector2.zero, Vector2.one);
                    x += cap + gap;
                }
                var act = MonoText(bar.transform, $"Action_{action}", action, 24, TextLight, mono, Vector2.zero, new Vector2(200f, cap));
                var art = act.rectTransform;
                art.anchorMin = art.anchorMax = art.pivot = new Vector2(0f, 0.5f);
                art.anchoredPosition = new Vector2(x + 4f, 0f);
                act.alignment = TextAnchor.MiddleLeft;
                x += 4f + action.Length * 14f + groupGap;   // mono: about 14 units per character at size 24
            }
        }

        // ---------- Building blocks ----------

        private static (Scene scene, Transform canvas) NewMenuScene()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var camGo = new GameObject("Main Camera") { tag = "MainCamera" };
            var cam = camGo.AddComponent<Camera>();
            cam.orthographic = true;
            cam.orthographicSize = 5f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Background;
            camGo.transform.position = new Vector3(0, 0, -10);
            camGo.AddComponent<AudioListener>(); // needed to hear the menu music

            var canvasGo = new GameObject("Canvas");
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;
            canvasGo.AddComponent<GraphicRaycaster>();

            var esGo = new GameObject("EventSystem");
            esGo.AddComponent<EventSystem>();
            esGo.AddComponent<InputSystemUIInputModule>();

            return (scene, canvasGo.transform);
        }

        private static Text CreateText(Transform parent, string name, string content, int size, Color color,
            Vector2 position, Vector2 dimensions)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            Place(go.GetComponent<RectTransform>(), position, dimensions);

            var text = go.AddComponent<Text>();
            text.font = _font;
            text.text = content;
            text.fontSize = size;
            text.fontStyle = FontStyle.Bold;
            text.color = color;
            text.alignment = TextAnchor.MiddleCenter;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.raycastTarget = false;
            return text;
        }

        private static Button CreateButton(Transform parent, string name, string label, Vector2 position,
            Vector2? dimensions = null)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            Place(go.GetComponent<RectTransform>(), position, dimensions ?? new Vector2(480, 100));

            var image = go.AddComponent<Image>();
            image.sprite = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/UISprite.psd");
            image.type = Image.Type.Sliced;
            image.color = ButtonFill;

            var outline = go.AddComponent<Outline>();
            outline.effectColor = Cyan;
            outline.effectDistance = new Vector2(3, -3);

            var button = go.AddComponent<Button>();
            var colors = button.colors;
            colors.highlightedColor = new Color(0.6f, 1f, 1f);
            colors.pressedColor = Magenta;
            colors.selectedColor = new Color(0.6f, 1f, 1f);
            colors.disabledColor = new Color(0.4f, 0.4f, 0.4f, 0.5f);
            button.colors = colors;

            var text = CreateText(go.transform, "Label", label, 40, TextLight, Vector2.zero, Vector2.zero);
            var rt = text.rectTransform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.sizeDelta = Vector2.zero;

            return button;
        }

        private static void Place(RectTransform rt, Vector2 position, Vector2 size)
        {
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = position;
            rt.sizeDelta = size;
        }

        private static void Assign(Object target, string field, Object value)
        {
            var so = new SerializedObject(target);
            so.FindProperty(field).objectReferenceValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void Save(Scene scene, string sceneName)
        {
            EditorSceneManager.SaveScene(scene, PathFor(sceneName));
        }

        private static string PathFor(string sceneName) => $"{SceneFolder}/{sceneName}.unity";
    }
}
