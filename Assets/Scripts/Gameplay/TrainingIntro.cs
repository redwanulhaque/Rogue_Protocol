using System.Collections;
using RogueProtocol.Audio;
using RogueProtocol.Core;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace RogueProtocol.Gameplay
{
    /// <summary>
    /// "Combat simulation boot" as the training arena loads (about 3.5 s; any key skips it):
    /// a terminal readout types in over black (COMBAT SIMULATION // INITIALIZING, the picked fighter, the opponent,
    /// a loading bar); a cyan scan line sweeps down and the room renders in behind it, first as a glowing wireframe
    /// grid, then the real art; the room's neon and screens flicker on one by one; the hologram dummy builds up from
    /// its pad while the fighter drops in from above and lands with a heavy impact (dust ring, shake); READY... then
    /// FIGHT! flashes; then the HUD and controls slide in and the fighter can move.
    /// Campaign fights get their own entrance instead (see RunCampaign): black while the fighter and the stage load,
    /// a close-up on the enemy, then the camera pulls back to the stage as the fighter walks in, then ENGAGE!
    /// Builds its own overlay canvas at runtime.
    /// </summary>
    public class TrainingIntro : MonoBehaviour
    {
        [SerializeField] private Font font;
        [SerializeField] private TrainingSetup setup;
        [Tooltip("Room effects (neon, screens...) that flicker on one by one.")]
        [SerializeField] private Transform ambienceRoot;
        [Tooltip("Shown (and slid in) after FIGHT!: the HUD, the controls bar, the menu button.")]
        [SerializeField] private GameObject[] revealAfter;
        [SerializeField] private AudioClip typeSound;
        [SerializeField] private AudioClip beepSound;
        [SerializeField] private AudioClip scanSound;
        [SerializeField] private AudioClip fightSound;
        [SerializeField] private bool playIntro = true;
        [Tooltip("How far above his spot the fighter drops in from (world units; off the top of the screen).")]
        [SerializeField] private float dropHeight = 11f;

        private static readonly Color Cyan = new Color(0f, 0.95f, 1f);
        private Image _black, _blackBottom, _scan, _flash;
        private Camera _cam;
        private Vector3 _camHome;
        private float _camHomeSize;
        private bool _camMoved;
        private RawImage _grid;
        private Text _terminal, _banner;
        private RectTransform _barFill;
        private GameObject _barRoot, _canvasGo;
        private Texture2D _gridTex;
        private bool _skipped, _done;

        /// <summary>The intro is over (or off): the fight is on.</summary>
        public bool Finished => !playIntro || _done;
        private TrainingFighter _fighter;
        private TrainingDummy _dummy;

        private static bool Campaign => GameSession.GameType == GameType.Campaign;

        private void Awake()
        {
            if (!playIntro) return;
            foreach (var go in revealAfter)
                if (go != null) go.SetActive(false);                 // they slide in after FIGHT!
            if (ambienceRoot != null)
                foreach (Transform child in ambienceRoot)
                    if (child.GetComponent<SpriteRenderer>() != null) child.gameObject.SetActive(false);
            Build();
        }

        private void Start()
        {
            if (!playIntro) return;
            if (Campaign) StartCoroutine(RunCampaign());
            else StartCoroutine(Run(setup != null && setup.Active != null ? setup.Active.fighterName : "FIGHTER"));
        }

        /// <summary>
        /// Waits until the picked fighter's kit (its own scene, loading while the readout plays over black) is in,
        /// then takes hold of the fighter (out of sight above, until his entrance) and the dummy (not built yet).
        /// </summary>
        private IEnumerator WaitForKit()
        {
            while (setup != null && !setup.Ready) yield return null;
            if (setup == null || setup.Root == null) yield break;
            _fighter = setup.Root.GetComponentInChildren<TrainingFighter>(true);
            _dummy = setup.Root.GetComponentInChildren<TrainingDummy>(true);
            if (_fighter != null)
            {
                _fighter.InputLocked = true;
                if (!Campaign) _fighter.HoldAbove(dropHeight);           // the campaign's fighter walks in instead
            }
            if (_dummy != null && !Campaign) _dummy.SetMaterialized(0f);   // the campaign's enemy is just there
        }

        private void Update()
        {
            if (_done || _skipped) return;
            var kb = Keyboard.current;
            var mouse = Mouse.current;
            if ((kb != null && kb.anyKey.wasPressedThisFrame) || (mouse != null && mouse.leftButton.wasPressedThisFrame) ||
                ControlBindings.AnyPadButtonPressed())
                _skipped = true;
        }

        // ---------------------------------------------------------------- sequence

        private IEnumerator Run(string fighterName)
        {
            // 1. Terminal readout over black.
            string[] lines =
            {
                "COMBAT SIMULATION // INITIALIZING",
                $"FIGHTER    {fighterName.ToUpperInvariant()}",
                // Campaign fights use this arena until the enemies themselves exist: name the enemy picked.
                GameSession.GameType == GameType.Campaign && !string.IsNullOrEmpty(GameSession.EnemyName)
                    ? $"OPPONENT   {GameSession.EnemyName} (SIM)" : "OPPONENT   HOLO DUMMY",
                "ARENA      TRAINING ROOM",
            };
            string shown = "";
            foreach (var line in lines)
            {
                for (int i = 1; i <= line.Length; i++)
                {
                    _terminal.text = shown + line.Substring(0, i) + "_";
                    if (i % 3 == 0) Play(typeSound, 0.25f, Random.Range(0.95f, 1.1f));
                    if (_skipped) { Finish(); yield break; }
                    yield return Wait(0.012f);
                }
                shown += line + "\n";
                _terminal.text = shown;
                Play(beepSound, 0.25f);
                yield return Wait(0.06f);
            }
            _barRoot.SetActive(true);
            for (float t = 0f; t < 0.35f; t += Time.unscaledDeltaTime)
            {
                if (_skipped) { Finish(); yield break; }
                SetBar(t / 0.35f);
                yield return null;
            }
            SetBar(1f);
            yield return WaitForKit();                     // usually in already: it loads during the readout
            if (_skipped) { Finish(); yield break; }
            yield return Wait(0.1f);

            // 2. Scan line sweeps down; the room renders in behind it, as a wireframe first.
            Play(scanSound, 0.45f);
            _terminal.enabled = false;
            _barRoot.SetActive(false);
            _scan.gameObject.SetActive(true);             // the line and its glow
            _grid.enabled = true;
            StartCoroutine(FlickerOnRoom(0.25f, 1.0f));
            if (_dummy != null) StartCoroutine(BuildDummy(0.45f, 0.8f));
            const float sweep = 0.75f;
            for (float t = 0f; t < sweep; t += Time.unscaledDeltaTime)
            {
                if (_skipped) { Finish(); yield break; }
                float k = t / sweep;
                float y = 1f - k * k * (3f - 2f * k);                      // 1 (top) -> 0 (bottom), eased
                SetBand(_black.rectTransform, 0f, y);                      // still black below the line
                SetBand(_grid.rectTransform, y, 1f);                       // wireframe above it
                SetBand(_scan.rectTransform, y - 0.012f, y + 0.012f);
                yield return null;
            }
            _black.enabled = false;
            _scan.gameObject.SetActive(false);
            if (_fighter != null) _fighter.DropIn();                       // he drops in as the room settles
            for (float t = 0f; t < 0.5f; t += Time.unscaledDeltaTime)     // the wireframe fades into the real room
            {
                if (_skipped) { Finish(); yield break; }
                _grid.color = new Color(Cyan.r, Cyan.g, Cyan.b, 0.55f * (1f - t / 0.5f));
                yield return null;
            }
            _grid.enabled = false;
            // Wait for the landing (and a beat to let it read), then READY.
            for (float t = 0f; _fighter != null && !_fighter.Grounded && t < 2f; t += Time.unscaledDeltaTime)
            {
                if (_skipped) { Finish(); yield break; }
                yield return null;
            }
            yield return Wait(0.35f);

            // 3. READY... FIGHT!
            yield return Banner("READY", new Color(0.85f, 0.95f, 1f), 0.5f, beepSound);
            if (_skipped) { Finish(); yield break; }
            _flash.enabled = true;
            yield return Banner("FIGHT!", new Color(1f, 0.3f, 0.4f), 0.55f, fightSound);
            Finish();
        }

        /// <summary>
        /// The campaign's entrance: a close-up on the enemy, then the camera pulls back to the whole stage as the
        /// fighter walks in, then ENGAGE!
        /// </summary>
        private IEnumerator RunCampaign()
        {
            // Black until the fighter and the stage are in (they load behind it). Coming out of the VS screen's
            // shatter, its cracked picture covers the screen instead, and breaks away onto the close-up once it's set.
            bool covered = RogueProtocol.UI.Effects.ShatterTransition.Covering;
            bool ready = false;
            if (covered) RogueProtocol.UI.Effects.ShatterTransition.HoldUntil(() => ready || _done);
            yield return WaitForKit();
            if (_skipped) { Finish(); yield break; }

            // The close-up: the enemy on the right third of the screen, framed from the knees up.
            _cam = Camera.main;
            bool zoom = _cam != null && _cam.orthographic && _dummy != null;
            Vector3 wide = Vector3.zero, close = Vector3.zero;
            float wideSize = 5f, closeSize = 5f;
            if (zoom)
            {
                _camHome = _cam.transform.position;
                _camHomeSize = _cam.orthographicSize;
                _camMoved = true;
                wide = _camHome;
                wideSize = _camHomeSize;
                closeSize = wideSize * CloseUpZoom;
                var target = _dummy.Position + Vector3.up * 1.75f;
                close = new Vector3(target.x - closeSize * _cam.aspect * 0.45f, target.y, wide.z);
                SetCamera(close, closeSize * 1.12f);
            }
            const float push = 1.9f;
            float pushed = 0f;
            if (covered)
            {
                // 1. The shatter's pieces fall away straight onto the close-up, which keeps pushing in slowly.
                _black.enabled = false;
                ready = true;
                for (float t = 0f; t < 0.55f; t += Time.unscaledDeltaTime, pushed += Time.unscaledDeltaTime)
                {
                    if (_skipped) { Finish(); yield break; }
                    if (zoom) SetCamera(close, closeSize * Mathf.Lerp(1.12f, 1f, Smooth(pushed / push)));
                    yield return null;
                }
            }
            else
            {
                yield return Wait(0.1f);

                // 1. The black splits open on the close-up, which keeps pushing in slowly.
                Play(scanSound, 0.4f);
                _blackBottom.enabled = true;
                const float open = 0.45f;
                for (float t = 0f; t < open; t += Time.unscaledDeltaTime, pushed += Time.unscaledDeltaTime)
                {
                    if (_skipped) { Finish(); yield break; }
                    float k = Smooth(t / open);
                    SetBand(_black.rectTransform, 0.5f + 0.5f * k, 1f);
                    SetBand(_blackBottom.rectTransform, 0f, 0.5f - 0.5f * k);
                    if (zoom) SetCamera(close, closeSize * Mathf.Lerp(1.12f, 1f, Smooth(pushed / push)));
                    yield return null;
                }
                _black.enabled = _blackBottom.enabled = false;
            }

            // 2. A beat on the close-up, still pushing in.
            for (float t = 0f; t < 0.8f; t += Time.unscaledDeltaTime, pushed += Time.unscaledDeltaTime)
            {
                if (_skipped) { Finish(); yield break; }
                if (zoom) SetCamera(close, closeSize * Mathf.Lerp(1.12f, 1f, Smooth(pushed / push)));
                yield return null;
            }

            // 3. The camera pulls back to the stage, the fighter walks in from the
            //    left edge (from just past the edge of the full view).
            if (_fighter != null)
            {
                float edge = zoom ? wide.x - wideSize * _cam.aspect - 1.2f : _fighter.Position.x - 6f;
                _fighter.WalkIn(Mathf.Max(2f, _fighter.Position.x - edge));
            }
            Vector3 pulledFrom = zoom ? _cam.transform.position : Vector3.zero;
            float pulledFromSize = zoom ? _cam.orthographicSize : 5f;
            const float back = 0.6f;
            for (float t = 0f; t < back; t += Time.unscaledDeltaTime)
            {
                if (_skipped) { Finish(); yield break; }
                if (zoom)
                {
                    float k = Smooth(t / back);
                    SetCamera(Vector3.Lerp(pulledFrom, wide, k), Mathf.Lerp(pulledFromSize, wideSize, k));
                }
                yield return null;
            }
            RestoreCamera();
            for (float t = 0f; _fighter != null && (!_fighter.Grounded || _fighter.WalkingIn) && t < 3f; t += Time.unscaledDeltaTime)
            {
                if (_skipped) { Finish(); yield break; }
                yield return null;
            }

            // 4. ENGAGE!
            _flash.enabled = true;
            yield return Banner("ENGAGE!", new Color(1f, 0.25f, 0.32f), 0.6f, fightSound);
            Finish();
        }

        /// <summary>How much of the stage's height the close-up shows.</summary>
        private const float CloseUpZoom = 0.42f;

        private static float Smooth(float k)
        {
            k = Mathf.Clamp01(k);
            return k * k * (3f - 2f * k);
        }

        private void SetCamera(Vector3 position, float size)
        {
            _cam.transform.position = position;
            _cam.orthographicSize = size;
        }

        private void RestoreCamera()
        {
            if (!_camMoved || _cam == null) return;
            SetCamera(_camHome, _camHomeSize);
            _camMoved = false;
        }

        private IEnumerator Banner(string text, Color color, float seconds, AudioClip sound)
        {
            Play(sound, 0.6f);
            _banner.enabled = true;
            _banner.text = text;
            var home = _banner.rectTransform.anchoredPosition;
            for (float t = 0f; t < seconds; t += Time.unscaledDeltaTime)
            {
                float k = t / seconds;
                _banner.rectTransform.localScale = Vector3.one * Mathf.Lerp(1.6f, 1f, Mathf.Clamp01(k * 5f));   // slams in
                _banner.rectTransform.anchoredPosition = home + (k < 0.15f ? new Vector2(Random.Range(-10f, 10f), 0f) : Vector2.zero);
                var c = color;
                c.a = k < 0.8f ? 1f : 1f - (k - 0.8f) / 0.2f;
                _banner.color = c;
                if (_flash.enabled) _flash.color = new Color(1f, 1f, 1f, 0.5f * (1f - Mathf.Clamp01(k * 4f)));
                if (_skipped) break;
                yield return null;
            }
            _banner.rectTransform.anchoredPosition = home;
            _banner.enabled = false;
        }

        private IEnumerator FlickerOnRoom(float delay, float span)
        {
            if (ambienceRoot == null) yield break;
            yield return Wait(delay);
            var items = new System.Collections.Generic.List<GameObject>();
            foreach (Transform child in ambienceRoot)
                if (child.GetComponent<SpriteRenderer>() != null) items.Add(child.gameObject);
            for (int i = items.Count - 1; i > 0; i--)                     // random order
            {
                int j = Random.Range(0, i + 1);
                (items[i], items[j]) = (items[j], items[i]);
            }
            float step = items.Count > 0 ? span / items.Count : 0f;
            foreach (var go in items)
            {
                // A quick stutter on, like a neon tube catching.
                for (int k = 0; k < 3; k++)
                {
                    go.SetActive(k % 2 == 0);
                    yield return Wait(0.03f);
                }
                go.SetActive(true);
                yield return Wait(Mathf.Max(0f, step - 0.09f));
            }
        }

        private IEnumerator BuildDummy(float delay, float seconds)
        {
            yield return Wait(delay);
            for (float t = 0f; t < seconds; t += Time.unscaledDeltaTime)
            {
                _dummy.SetMaterialized(t / seconds);
                yield return null;
            }
            _dummy.SetMaterialized(1f);
        }

        /// <summary>Everything to its final state: the room, the dummy, the HUD; the fighter can move.</summary>
        private void Finish()
        {
            if (_done) return;
            _done = true;
            StopAllCoroutines();
            RestoreCamera();
            // Skipped before the fighter's kit finished loading: settle it the moment it arrives.
            if (setup != null && !setup.Ready) StartCoroutine(SettleKitWhenLoaded());
            if (ambienceRoot != null)
                foreach (Transform child in ambienceRoot) child.gameObject.SetActive(true);
            if (_dummy != null) _dummy.SetMaterialized(1f);
            // A campaign fight keeps the screen clear: no CAMPAIGN button, and the controls bar only in the first fight
            // (to learn them); training shows both.
            bool campaign = RogueProtocol.Core.GameSession.GameType == RogueProtocol.Core.GameType.Campaign;
            bool firstFight = RogueProtocol.Core.GameSession.EnemyIndex == 0;
            foreach (var go in revealAfter)
                if (go != null)
                    go.SetActive(!campaign || (go.name != "QuitButton" && (go.name != "Controls" || firstFight)));
            if (_fighter != null)
            {
                if (!_fighter.Grounded || _fighter.WalkingIn) _fighter.LandNow();
                _fighter.InputLocked = false;
            }
            if (_canvasGo != null) Destroy(_canvasGo);
            if (_gridTex != null) Destroy(_gridTex);
        }

        private IEnumerator SettleKitWhenLoaded()
        {
            while (!setup.Ready) yield return null;
            if (setup.Root == null) yield break;
            var dummy = setup.Root.GetComponentInChildren<TrainingDummy>(true);
            if (dummy != null) dummy.SetMaterialized(1f);
            var fighter = setup.Root.GetComponentInChildren<TrainingFighter>(true);
            if (fighter != null) fighter.InputLocked = false;
        }

        // ---------------------------------------------------------------- building

        private void Build()
        {
            _canvasGo = new GameObject("TrainingIntroOverlay");
            var canvas = _canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 500;
            var scaler = _canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;
            var root = (RectTransform)_canvasGo.transform;

            _gridTex = new Texture2D(64, 64, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear };
            for (int y = 0; y < 64; y++)
            for (int x = 0; x < 64; x++)
            {
                bool line = x < 2 || y < 2;
                _gridTex.SetPixel(x, y, new Color(1f, 1f, 1f, line ? 1f : 0.04f));
            }
            _gridTex.Apply();
            _grid = Rect("Wireframe", root).gameObject.AddComponent<RawImage>();
            _grid.texture = _gridTex;
            _grid.uvRect = new Rect(0f, 0f, 1920f / 64f, 1080f / 64f);
            _grid.color = new Color(Cyan.r, Cyan.g, Cyan.b, 0.55f);
            _grid.raycastTarget = false;
            _grid.enabled = false;

            _black = Rect("Black", root).gameObject.AddComponent<Image>();
            _black.color = Color.black;
            _blackBottom = Rect("BlackBottom", root).gameObject.AddComponent<Image>();   // campaign: the letterbox's lower half
            _blackBottom.color = Color.black;
            _blackBottom.enabled = false;

            _scan = Rect("ScanLine", root).gameObject.AddComponent<Image>();
            _scan.color = new Color(0.7f, 1f, 1f, 0.95f);
            _scan.raycastTarget = false;
            var scanGlow = Rect("Glow", _scan.rectTransform).gameObject.AddComponent<Image>();
            scanGlow.color = new Color(Cyan.r, Cyan.g, Cyan.b, 0.25f);
            scanGlow.rectTransform.offsetMin = new Vector2(0f, -30f);
            scanGlow.rectTransform.offsetMax = new Vector2(0f, 30f);
            scanGlow.raycastTarget = false;
            _scan.gameObject.SetActive(false);            // shown (line and glow together) only during the sweep

            // The readout and its loading bar form one block in the middle of the screen, as wide as the bar; the
            // lines stay left-aligned inside it so the FIGHTER / OPPONENT / ARENA columns line up.
            _terminal = Label("Terminal", root, 30, Cyan, TextAnchor.UpperLeft);
            var trt = _terminal.rectTransform;
            trt.anchorMin = trt.anchorMax = trt.pivot = new Vector2(0.5f, 0.5f);
            trt.anchoredPosition = new Vector2(0f, 0f);
            trt.sizeDelta = new Vector2(620f, 240f);
            _terminal.lineSpacing = 1.25f;

            _barRoot = new GameObject("LoadBar", typeof(RectTransform));
            _barRoot.transform.SetParent(root, false);
            var brt = (RectTransform)_barRoot.transform;
            brt.anchorMin = brt.anchorMax = brt.pivot = new Vector2(0.5f, 0.5f);
            brt.anchoredPosition = new Vector2(0f, -100f);
            brt.sizeDelta = new Vector2(620f, 18f);
            var track = _barRoot.AddComponent<Image>();
            track.color = new Color(0f, 0.2f, 0.25f, 0.9f);
            _barFill = Rect("Fill", brt);
            _barFill.gameObject.AddComponent<Image>().color = Cyan;
            _barRoot.SetActive(false);

            _flash = Rect("Flash", root).gameObject.AddComponent<Image>();
            _flash.color = new Color(1f, 1f, 1f, 0f);
            _flash.raycastTarget = false;
            _flash.enabled = false;

            _banner = Label("Banner", root, 140, Color.white, TextAnchor.MiddleCenter);
            var bn = _banner.rectTransform;
            bn.anchorMin = bn.anchorMax = bn.pivot = new Vector2(0.5f, 0.5f);
            bn.sizeDelta = new Vector2(1400f, 220f);
            bn.anchoredPosition = new Vector2(0f, 60f);
            var outline = _banner.gameObject.AddComponent<Outline>();
            outline.effectColor = new Color(0f, 0f, 0f, 0.9f);
            outline.effectDistance = new Vector2(4f, -4f);
            _banner.enabled = false;
        }

        private static RectTransform Rect(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
            return rt;
        }

        private Text Label(string name, Transform parent, int size, Color color, TextAnchor align)
        {
            var text = Rect(name, parent).gameObject.AddComponent<Text>();
            text.font = font != null ? font : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.fontSize = size;
            text.color = color;
            text.alignment = align;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.raycastTarget = false;
            return text;
        }

        private void SetBar(float k) => _barFill.anchorMax = new Vector2(Mathf.Clamp01(k), 1f);

        private static void SetBand(RectTransform rt, float yMin, float yMax)
        {
            rt.anchorMin = new Vector2(0f, Mathf.Clamp01(yMin));
            rt.anchorMax = new Vector2(1f, Mathf.Clamp01(yMax));
            rt.offsetMin = rt.offsetMax = Vector2.zero;
        }

        private static IEnumerator Wait(float seconds)
        {
            for (float t = 0f; t < seconds; t += Time.unscaledDeltaTime) yield return null;
        }

        private static void Play(AudioClip clip, float volume, float pitch = 1f)
        {
            if (clip != null) UiAudio.Play(clip, volume, pitch);
        }
    }
}
