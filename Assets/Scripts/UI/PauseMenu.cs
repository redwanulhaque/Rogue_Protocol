using System;
using System.Collections.Generic;
using RogueProtocol.Audio;
using RogueProtocol.Core;
using RogueProtocol.Gameplay;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace RogueProtocol.UI
{
    /// <summary>
    /// The fight's pause menu. P (or Start on a gamepad) pauses (<see cref="GamePause"/>) and shows RESUME, SETTINGS
    /// and a way out (campaign: ABORT MISSION, back to the chain of command; training: QUIT TO MENU). P or Escape
    /// resumes. Only while the fight is on: not during the intro or after a knockout (the fighter's input is locked).
    /// Keys: W/S or Up/Down pick, Enter or Space presses; mouse works too. Builds its overlay in code when opened.
    /// In a campaign fight a settings (gear) button sits at the top of the screen between the two health bars and opens the
    /// same menu (shown only while the menu could open: the fight is on).
    /// </summary>
    public class PauseMenu : MonoBehaviour
    {
        private static readonly Color Cyan = new Color(0.0f, 0.95f, 1.0f);
        private static readonly Color Magenta = new Color(1.0f, 0.15f, 0.75f);
        private static readonly Color TextLight = new Color(0.90f, 0.95f, 1.0f);
        private static readonly Color PanelFill = new Color(0.02f, 0.04f, 0.09f, 1f); // opaque: UI blends in linear space here

        [SerializeField] private Font font;
        [SerializeField] private AudioClip hoverSound;
        [SerializeField] private AudioClip clickSound;
        [Tooltip("Played as the game pauses and resumes.")]
        [SerializeField] private AudioClip pauseSound;

        private class Row
        {
            public Image Marker;
            public Text Label;
            public Action Press;
        }

        private GameObject _overlay;
        private CanvasGroup _group;
        private readonly List<Row> _rows = new List<Row>();
        private int _selected;
        private float _openedAt;
        private TrainingFighter _fighter;
        private TrainingIntro _intro;

        private bool IsOpen => _overlay != null;
        private GameObject _topButton;            // campaign: SETTINGS between the health bars

        private void Start()
        {
            if (GameSession.GameType == GameType.Campaign) BuildTopButton();
        }

        private void OnDestroy()
        {
            if (_topButton != null) Destroy(_topButton);
        }

        private void OnDisable()
        {
            if (IsOpen) Close(false);
        }

        private void Update()
        {
            if (_topButton != null) _topButton.SetActive(!IsOpen && !SettingsPanel.IsOpen && CanPause());
            if (SettingsPanel.IsOpen) return;               // settings handles its own keys; we're back when it closes
            var k = Keyboard.current;
            var pad = Gamepad.current;
            bool toggle = (k != null && k.pKey.wasPressedThisFrame) || (pad != null && pad.startButton.wasPressedThisFrame);

            if (!IsOpen)
            {
                if (toggle && CanPause()) Open();
                return;
            }

            _group.alpha = Mathf.Clamp01((Time.unscaledTime - _openedAt) / 0.12f);
            if (Time.unscaledTime - _openedAt < 0.05f) return;   // not the press that opened it
            bool back = toggle || (k != null && k.escapeKey.wasPressedThisFrame) || (pad != null && pad.buttonEast.wasPressedThisFrame);
            if (back)
            {
                Close(true);
                return;
            }
            bool up = (k != null && (k.wKey.wasPressedThisFrame || k.upArrowKey.wasPressedThisFrame)) ||
                      (pad != null && pad.dpad.up.wasPressedThisFrame);
            bool down = (k != null && (k.sKey.wasPressedThisFrame || k.downArrowKey.wasPressedThisFrame)) ||
                        (pad != null && pad.dpad.down.wasPressedThisFrame);
            bool press = (k != null && (k.enterKey.wasPressedThisFrame || k.numpadEnterKey.wasPressedThisFrame ||
                                        k.spaceKey.wasPressedThisFrame)) ||
                         (pad != null && pad.buttonSouth.wasPressedThisFrame);
            if (up) Select(_selected - 1, true);
            else if (down) Select(_selected + 1, true);
            else if (press) _rows[_selected].Press?.Invoke();
        }

        /// <summary>Only mid-fight: the fighter is in and taking input (not the intro, not after a knockout).</summary>
        private bool CanPause()
        {
            if (_intro == null) _intro = FindAnyObjectByType<TrainingIntro>();
            if (_intro != null && !_intro.Finished) return false;
            if (_fighter == null) _fighter = FindAnyObjectByType<TrainingFighter>();
            return _fighter != null && _fighter.isActiveAndEnabled && !_fighter.InputLocked;
        }

        private void Open()
        {
            GamePause.Set(true);
            if (pauseSound != null) UiAudio.Play(pauseSound, 0.5f);
            Build();
        }

        private void Close(bool resume)
        {
            if (_overlay != null) Destroy(_overlay);
            _overlay = null;
            _rows.Clear();
            if (resume)
            {
                if (pauseSound != null) UiAudio.Play(pauseSound, 0.5f, 1.25f);
                GamePause.Set(false);
            }
        }

        private void OpenSettings()
        {
            if (_overlay != null) _overlay.SetActive(false);
            SettingsPanel.Open(font, hoverSound, clickSound, () =>
            {
                if (_overlay != null) _overlay.SetActive(true);
                _openedAt = Time.unscaledTime;             // the Escape that closed settings isn't a resume
            });
        }

        private void Leave()
        {
            Close(false);
            GamePause.Set(false);
            bool campaign = GameSession.GameType == GameType.Campaign;
            SceneLoader.Load(campaign ? SceneNames.Campaign : SceneNames.MainMenu);
        }

        // ---------------------------------------------------------------- building

        private void Build()
        {
            _overlay = new GameObject("PauseMenu", typeof(RectTransform));
            var canvas = _overlay.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 790; // over the fight's UI, under the settings panel and the scene fader
            var scaler = _overlay.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;
            _overlay.AddComponent<GraphicRaycaster>();
            _group = _overlay.AddComponent<CanvasGroup>();
            _group.alpha = 0f;
            _openedAt = Time.unscaledTime;
            if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);

            var dim = NewImage(_overlay.transform, "Dim", new Color(0f, 0.01f, 0.03f, 0.75f));
            Stretch(dim.rectTransform);

            var panel = NewImage(_overlay.transform, "PausePanel", PanelFill).transform;
            Place((RectTransform)panel, Vector2.zero, new Vector2(620, 540));
            AddFrame(panel, Cyan);
            var title = NewText(panel, "Title", "PAUSED", 64, Cyan, TextAnchor.MiddleCenter);
            Place(title.rectTransform, new Vector2(0, 185), new Vector2(560, 80));
            var rule = NewImage(panel, "Rule", new Color(Cyan.r, Cyan.g, Cyan.b, 0.35f));
            Place(rule.rectTransform, new Vector2(0, 132), new Vector2(520, 2));

            bool campaign = GameSession.GameType == GameType.Campaign;
            AddButton(panel, "RESUME", 40f, () => Close(true));
            AddButton(panel, "SETTINGS", -70f, OpenSettings);
            AddButton(panel, campaign ? "ABORT MISSION" : "QUIT TO MENU", -180f, Leave);
            Select(0, false);
        }

        /// <summary>
        /// The SETTINGS button at the top of the screen, between the two health bars, in the HUD's style: a dark
        /// panel in a cyan frame with corner brackets around a gear icon.
        /// </summary>
        private void BuildTopButton()
        {
            _topButton = new GameObject("SettingsButtonCanvas", typeof(RectTransform));
            var canvas = _topButton.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 60;                         // over the fight's HUD, under the pause menu
            var scaler = _topButton.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;
            _topButton.AddComponent<GraphicRaycaster>();

            var root = NewImage(_topButton.transform, "SettingsButton", new Color(0.02f, 0.05f, 0.1f, 0.85f));
            var rt = root.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 1f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.anchoredPosition = new Vector2(0f, -85f);     // centred on the health bars (94-128 from the top)
            rt.sizeDelta = new Vector2(52f, 52f);
            AddFrame(root.transform, Cyan, 0.5f);
            var gear = NewImage(root.transform, "Gear", Cyan);
            gear.sprite = GearSprite();
            gear.preserveAspect = true;
            Stretch(gear.rectTransform);
            gear.rectTransform.offsetMin = new Vector2(9f, 9f);
            gear.rectTransform.offsetMax = new Vector2(-9f, -9f);
            gear.raycastTarget = false;

            var button = root.gameObject.AddComponent<Button>();
            button.targetGraphic = root;
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            var c = button.colors;
            c.highlightedColor = new Color(0.75f, 1.6f, 1.7f);
            c.pressedColor = Magenta;
            c.colorMultiplier = 1.5f;
            c.fadeDuration = 0.08f;
            button.colors = c;
            button.onClick.AddListener(() =>
            {
                if (IsOpen || !CanPause()) return;
                UiAudio.Play(clickSound, 0.6f);
                if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
                Open();
            });
            root.gameObject.AddComponent<PointerHover>().Entered = () =>
            {
                gear.rectTransform.localRotation *= Quaternion.Euler(0f, 0f, -22.5f);   // a tooth's turn
                UiAudio.Play(hoverSound, 0.35f);
            };
            _topButton.SetActive(false);
        }

        private static Sprite _gear;

        /// <summary>A white gear (8 teeth, a hole in the middle), antialiased, drawn once and tinted by the Image.</summary>
        private static Sprite GearSprite()
        {
            if (_gear != null) return _gear;
            const int n = 128;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var px = new Color32[n * n];
            float c = (n - 1) * 0.5f, outer = n * 0.48f, body = n * 0.36f, hole = n * 0.16f;
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float dx = x - c, dy = y - c, r = Mathf.Sqrt(dx * dx + dy * dy);
                float ang = Mathf.Atan2(dy, dx) * Mathf.Rad2Deg;
                float local = Mathf.Repeat(ang + 22.5f, 45f) - 22.5f;            // angle from the nearest tooth's centre
                float halfTooth = Mathf.Rad2Deg * (n * 0.075f) / Mathf.Max(r, 1f); // teeth keep a steady width
                float ring = body - r;                                           // inside the gear's body
                float tooth = Mathf.Min(outer - r, (halfTooth - Mathf.Abs(local)) * Mathf.Deg2Rad * r);
                float edge = Mathf.Min(Mathf.Max(ring, tooth), r - hole);        // distance in from the nearest edge
                byte a = (byte)(Mathf.Clamp01(edge + 0.5f) * 255f);
                px[y * n + x] = new Color32(255, 255, 255, a);
            }
            tex.SetPixels32(px);
            tex.Apply();
            _gear = Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), 100f);
            return _gear;
        }

        private void AddButton(Transform parent, string label, float y, Action press)
        {
            var root = NewImage(parent, label + "Button", new Color(Cyan.r, Cyan.g, Cyan.b, 0.04f));
            Place(root.rectTransform, new Vector2(0, y), new Vector2(440, 80));
            AddFrame(root.transform, Cyan, 0.45f);
            var marker = NewImage(root.transform, "Marker", Cyan);
            var mrt = marker.rectTransform;
            mrt.anchorMin = Vector2.zero; mrt.anchorMax = new Vector2(0, 1);
            mrt.offsetMin = new Vector2(0, 8); mrt.offsetMax = new Vector2(5, -8);
            var text = NewText(root.transform, "Label", label, 34, TextLight, TextAnchor.MiddleCenter);
            Stretch(text.rectTransform);

            var row = new Row { Marker = marker, Label = text };
            void Press() { UiAudio.Play(clickSound, 0.6f); press(); }
            row.Press = Press;
            int index = _rows.Count;
            _rows.Add(row);

            var button = root.gameObject.AddComponent<Button>();
            button.targetGraphic = root;
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            var c = button.colors;
            c.highlightedColor = new Color(0.75f, 1.6f, 1.7f);
            c.pressedColor = Magenta;
            c.colorMultiplier = 1.5f;
            c.fadeDuration = 0.08f;
            button.colors = c;
            button.onClick.AddListener(Press);
            root.gameObject.AddComponent<PointerHover>().Entered = () => Select(index, true);
        }

        private void Select(int index, bool sound)
        {
            if (_rows.Count == 0) return;
            index = (index + _rows.Count) % _rows.Count;
            if (sound && index != _selected) UiAudio.Play(hoverSound, 0.35f, UnityEngine.Random.Range(0.97f, 1.03f));
            _selected = index;
            for (int i = 0; i < _rows.Count; i++)
            {
                bool on = i == _selected;
                _rows[i].Marker.enabled = on;
                _rows[i].Label.color = on ? Cyan : TextLight;
            }
        }

        // ---------------------------------------------------------------- helpers

        /// <summary>Thin border with bright corner brackets, like the rest of the menus.</summary>
        private static void AddFrame(Transform parent, Color accent, float alpha = 0.35f)
        {
            void Bar(Vector2 aMin, Vector2 aMax, Vector2 oMin, Vector2 oMax, float a)
            {
                var img = NewImage(parent, "Frame", new Color(accent.r, accent.g, accent.b, a));
                img.raycastTarget = false;
                var rt = img.rectTransform;
                rt.anchorMin = aMin; rt.anchorMax = aMax; rt.offsetMin = oMin; rt.offsetMax = oMax;
            }
            Bar(new Vector2(0, 1), Vector2.one, new Vector2(0, -2), Vector2.zero, alpha);
            Bar(Vector2.zero, new Vector2(1, 0), Vector2.zero, new Vector2(0, 2), alpha);
            Bar(Vector2.zero, new Vector2(0, 1), Vector2.zero, new Vector2(2, 0), alpha);
            Bar(new Vector2(1, 0), Vector2.one, new Vector2(-2, 0), Vector2.zero, alpha);

            const float arm = 30f, thick = 3f;
            for (int cx = 0; cx <= 1; cx++)
            for (int cy = 0; cy <= 1; cy++)
            {
                var corner = new Vector2(cx, cy);
                float sx = cx == 0 ? 1f : -1f, sy = cy == 0 ? 1f : -1f;
                Bar(corner, corner, new Vector2(Mathf.Min(0, sx * arm), Mathf.Min(0, sy * thick)),
                    new Vector2(Mathf.Max(0, sx * arm), Mathf.Max(0, sy * thick)), 0.9f);
                Bar(corner, corner, new Vector2(Mathf.Min(0, sx * thick), Mathf.Min(0, sy * arm)),
                    new Vector2(Mathf.Max(0, sx * thick), Mathf.Max(0, sy * arm)), 0.9f);
            }
        }

        private static Image NewImage(Transform parent, string name, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var image = go.AddComponent<Image>();
            image.color = color;
            return image;
        }

        private Text NewText(Transform parent, string name, string content, int size, Color color, TextAnchor align)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var text = go.AddComponent<Text>();
            text.font = font != null ? font : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.text = content;
            text.fontSize = size;
            text.color = color;
            text.alignment = align;
            text.raycastTarget = false;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            return text;
        }

        private static void Place(RectTransform rt, Vector2 position, Vector2 size)
        {
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = position;
            rt.sizeDelta = size;
        }

        private static void Stretch(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
        }

        /// <summary>Mouse-over picks the row, so keys and mouse share one highlight.</summary>
        private class PointerHover : MonoBehaviour, IPointerEnterHandler
        {
            public Action Entered;
            public void OnPointerEnter(PointerEventData eventData) => Entered?.Invoke();
        }
    }
}
