using System;
using System.Collections.Generic;
using RogueProtocol.Audio;
using RogueProtocol.Core;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace RogueProtocol.UI
{
    /// <summary>
    /// The options screen, one scrolling list: master / music / effects volume, display mode and the key
    /// bindings (click or Enter on a key, then press the new one); Reset Defaults and Back under it.
    /// Built entirely in code as an overlay above the current scene (no scene setup needed): call <see cref="Open"/>.
    /// Keys: W/S or Up/Down pick a row, A/D or Left/Right change it, Enter presses a button, Escape closes.
    /// Mouse: drag the sliders, click the arrows. Everything is saved as it changes (see <see cref="GameSettings"/>).
    /// </summary>
    public class SettingsPanel : MonoBehaviour
    {
        private static readonly Color Cyan = new Color(0.0f, 0.95f, 1.0f);
        private static readonly Color Magenta = new Color(1.0f, 0.15f, 0.75f);
        private static readonly Color TextLight = new Color(0.90f, 0.95f, 1.0f);
        private static readonly Color TextDim = new Color(0.55f, 0.62f, 0.72f);
        private static readonly Color PanelFill = new Color(0.02f, 0.04f, 0.09f, 1f); // opaque: the project blends UI in linear space, so any see-through leaks a lot

        private const float RowHeight = 74f;
        private const float DisplayApplyDelay = 0.6f; // toggling back and forth quickly shouldn't resize the window each press

        public static bool IsOpen => _open != null;
        private static SettingsPanel _open;

        private class Row
        {
            public RectTransform Root;
            public Text Label;
            public Image Marker;
            public Action<int> Step;  // left / right
            public Action Press;      // Enter (button rows)
        }

        // Every selectable row, top to bottom (the scrolling list, then the buttons under it).
        private readonly List<Row> _rows = new List<Row>();
        private int _selected;

        // The scrolling list: rows are placed from its top edge, _cursor is how far down the next one goes.
        private RectTransform _content, _viewport;
        private float _cursor;

        // Waiting for a key press to rebind this action (-1: not waiting).
        private int _rebinding = -1;
        private int _rebindFrame;
        private readonly Dictionary<ControlAction, Text> _bindingTexts = new Dictionary<ControlAction, Text>();
        private Font _font;
        private AudioClip _hover, _click;
        private Action _onClosed;
        private CanvasGroup _group;
        private float _openedAt;

        private bool _fullscreen;
        private float _applyDisplayAt = -1f;
        private readonly List<Action> _refreshers = new List<Action>();

        /// <summary>Show the settings over the current scene. <paramref name="onClosed"/> runs after it closes.</summary>
        public static SettingsPanel Open(Font font, AudioClip hover, AudioClip click, Action onClosed = null)
        {
            if (_open != null) return _open;
            var go = new GameObject("SettingsPanel");
            var panel = go.AddComponent<SettingsPanel>();
            panel._font = font != null ? font : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            panel._hover = hover;
            panel._click = click;
            panel._onClosed = onClosed;
            panel.Build();
            _open = panel;
            return panel;
        }

        // Domain reload is off in this project: forget a panel from the last Play session.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => _open = null;

        public void Close()
        {
            if (_applyDisplayAt >= 0f) ApplyDisplay();
            GameSettings.Flush();
            if (_open == this) _open = null;
            Destroy(gameObject);
            _onClosed?.Invoke();
        }

        private void OnDestroy()
        {
            if (_open == this) _open = null;
        }

        // ---------------------------------------------------------------- input

        private void Update()
        {
            // Fade in.
            _group.alpha = Mathf.Clamp01((Time.unscaledTime - _openedAt) / 0.15f);

            if (_applyDisplayAt >= 0f && Time.unscaledTime >= _applyDisplayAt) ApplyDisplay();

            var k = Keyboard.current;
            if (k == null || Time.unscaledTime - _openedAt < 0.05f) return; // don't take the key press that opened it
            if (_rebinding >= 0)
            {
                ListenForKey(k);
                return;
            }
            if (k.escapeKey.wasPressedThisFrame || k.backspaceKey.wasPressedThisFrame)
            {
                UiAudio.Play(_click, 0.6f);
                Close();
                return;
            }
            if (k.wKey.wasPressedThisFrame || k.upArrowKey.wasPressedThisFrame) Select(_selected - 1, true, true);
            else if (k.sKey.wasPressedThisFrame || k.downArrowKey.wasPressedThisFrame) Select(_selected + 1, true, true);
            else if (k.aKey.wasPressedThisFrame || k.leftArrowKey.wasPressedThisFrame) StepSelected(-1);
            else if (k.dKey.wasPressedThisFrame || k.rightArrowKey.wasPressedThisFrame) StepSelected(1);
            else if (k.enterKey.wasPressedThisFrame || k.numpadEnterKey.wasPressedThisFrame || k.spaceKey.wasPressedThisFrame)
                _rows[_selected].Press?.Invoke();
        }

        private void StepSelected(int direction)
        {
            var row = _rows[_selected];
            if (row.Step == null) return;
            row.Step(direction);
            UiAudio.Play(_click, 0.35f, direction > 0 ? 1.05f : 0.95f);
        }

        private void Select(int index, bool sound, bool scrollTo = false)
        {
            index = (index + _rows.Count) % _rows.Count;
            if (sound && index != _selected) UiAudio.Play(_hover, 0.35f, UnityEngine.Random.Range(0.97f, 1.03f));
            _selected = index;
            for (int i = 0; i < _rows.Count; i++)
            {
                bool on = i == _selected;
                _rows[i].Marker.enabled = on;
                _rows[i].Label.color = on ? Cyan : TextLight;
            }
            if (scrollTo) ScrollIntoView(_rows[_selected]);
        }

        /// <summary>Keyboard moves: scroll the list so the picked row is fully on screen.</summary>
        private void ScrollIntoView(Row row)
        {
            if (row.Root.parent != _content) return; // the buttons under the list
            const float pad = 12f;
            float half = row.Root.rect.height * 0.5f;
            float top = -row.Root.anchoredPosition.y - half - pad;     // distance from the list's top
            float bottom = -row.Root.anchoredPosition.y + half + pad;
            float view = _viewport.rect.height;
            float offset = _content.anchoredPosition.y;
            bool lastInList = _rows.FindLastIndex(r => r.Root.parent == _content) == _rows.IndexOf(row);
            if (lastInList) offset = float.MaxValue; // all the way down
            else if (top < offset) offset = top;
            else if (bottom > offset + view) offset = bottom - view;
            offset = Mathf.Clamp(offset, 0f, Mathf.Max(0f, _content.rect.height - view));
            _content.anchoredPosition = new Vector2(_content.anchoredPosition.x, offset);
        }

        // ---------------------------------------------------------------- settings

        private void QueueDisplayApply() => _applyDisplayAt = Time.unscaledTime + DisplayApplyDelay;

        private void ApplyDisplay()
        {
            _applyDisplayAt = -1f;
            GameSettings.SetFullscreen(_fullscreen);
        }

        private void ResetDefaults()
        {
            GameSettings.ResetToDefaults();
            ControlBindings.ResetToDefault();
            RefreshAll();
        }

        private void RefreshAll()
        {
            foreach (var refresh in _refreshers) refresh();
        }

        // ---------------------------------------------------------------- rebinding

        private void StartRebind(ControlAction action)
        {
            CancelRebind();
            _rebinding = (int)action;
            _rebindFrame = Time.frameCount;
            _bindingTexts[action].text = "PRESS A KEY...";
            _bindingTexts[action].color = Magenta;
        }

        private void CancelRebind()
        {
            if (_rebinding < 0) return;
            _rebinding = -1;
            RefreshAll();
        }

        private void ListenForKey(Keyboard k)
        {
            if (Time.frameCount == _rebindFrame) return; // the Enter / click that started it
            if (k.escapeKey.wasPressedThisFrame || k.backspaceKey.wasPressedThisFrame)
            {
                UiAudio.Play(_click, 0.35f, 0.9f);
                CancelRebind();
                return;
            }
            foreach (var control in k.allKeys)
            {
                if (control == null || !control.wasPressedThisFrame) continue;
                var key = control.keyCode;
                if (key == Key.None || ControlBindings.IsReserved(key)) continue;
                var action = (ControlAction)_rebinding;
                _rebinding = -1;
                ControlBindings.Rebind(action, key);
                UiAudio.Play(_click, 0.6f, 1.1f);
                RefreshAll();
                return;
            }
        }

        // ---------------------------------------------------------------- layout

        private void Build()
        {
            var canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 800; // above the scene's UI, under the scene fader
            var scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;
            gameObject.AddComponent<GraphicRaycaster>();
            _group = gameObject.AddComponent<CanvasGroup>();
            _group.alpha = 0f;
            _openedAt = Time.unscaledTime;

            if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);

            // Dim the scene and block clicks on it.
            var dim = NewImage(transform, "Dim", new Color(0f, 0.01f, 0.03f, 0.9f));
            Stretch(dim.rectTransform);

            var panel = NewImage(transform, "SettingsPage", PanelFill).transform;
            Place((RectTransform)panel, Vector2.zero, new Vector2(1060, 900));
            AddFrame(panel, Cyan);
            var title = NewText(panel, "Title", "SETTINGS", 60, Cyan, TextAnchor.MiddleLeft);
            Place(title.rectTransform, new Vector2(-30, 370), new Vector2(940, 70));
            var rule = NewImage(panel, "Rule", new Color(Cyan.r, Cyan.g, Cyan.b, 0.35f));
            Place(rule.rectTransform, new Vector2(0, 322), new Vector2(940, 2));

            BuildScrollList(panel, new Vector2(14, -5), new Vector2(990, 630)); // +14: rows line up with the title rule
            _fullscreen = GameSettings.Fullscreen;

            AddSliderRow(_content, "MASTER VOLUME", NextRow(), () => GameSettings.MasterVolume, v => GameSettings.MasterVolume = v);
            AddSliderRow(_content, "MUSIC", NextRow(), () => GameSettings.MusicVolume, v => GameSettings.MusicVolume = v);
            AddSliderRow(_content, "EFFECTS", NextRow(), () => GameSettings.EffectsVolume, v => GameSettings.EffectsVolume = v);
            AddChoiceRow(_content, "DISPLAY MODE", NextRow(),
                () => _fullscreen ? "FULLSCREEN" : "WINDOWED",
                d => { _fullscreen = !_fullscreen; QueueDisplayApply(); });

            AddSectionHeader("KEY BINDINGS");
            foreach (var action in ControlBindings.Actions)
                AddBindingRow(_content, action, NextRow(), RowHeight);

            _cursor += 10f;
            _content.sizeDelta = new Vector2(_content.sizeDelta.x, _cursor);

            AddButtonRow(panel, "RESET DEFAULTS", new Vector2(-200, -380), ResetDefaults);
            AddButtonRow(panel, "BACK", new Vector2(200, -380), Close);

            Select(0, false);
        }

        /// <summary>A masked, vertically scrolling area (mouse wheel / drag, scrollbar on the right).</summary>
        private void BuildScrollList(Transform parent, Vector2 position, Vector2 size)
        {
            var scrollGo = new GameObject("Scroll", typeof(RectTransform));
            scrollGo.transform.SetParent(parent, false);
            Place((RectTransform)scrollGo.transform, position, size);

            var viewportGo = new GameObject("Viewport", typeof(RectTransform), typeof(RectMask2D));
            viewportGo.transform.SetParent(scrollGo.transform, false);
            _viewport = (RectTransform)viewportGo.transform;
            Stretch(_viewport);
            _viewport.offsetMax = new Vector2(-28f, 0f); // room for the scrollbar
            // Wheel and drag anywhere in the list (also between rows).
            var catcher = viewportGo.AddComponent<Image>();
            catcher.color = Color.clear;

            var contentGo = new GameObject("Content", typeof(RectTransform));
            contentGo.transform.SetParent(_viewport, false);
            _content = (RectTransform)contentGo.transform;
            _content.anchorMin = new Vector2(0f, 1f);
            _content.anchorMax = new Vector2(1f, 1f);
            _content.pivot = new Vector2(0.5f, 1f);
            _content.anchoredPosition = Vector2.zero;
            _content.sizeDelta = Vector2.zero;
            _cursor = 0f;

            var barGo = new GameObject("Scrollbar", typeof(RectTransform));
            barGo.transform.SetParent(scrollGo.transform, false);
            var brt = (RectTransform)barGo.transform;
            brt.anchorMin = new Vector2(1f, 0f);
            brt.anchorMax = Vector2.one;
            brt.pivot = new Vector2(1f, 0.5f);
            brt.sizeDelta = new Vector2(8f, 0f);
            var track = barGo.AddComponent<Image>();
            track.color = new Color(Cyan.r, Cyan.g, Cyan.b, 0.12f);
            var area = new GameObject("SlidingArea", typeof(RectTransform));
            area.transform.SetParent(barGo.transform, false);
            Stretch((RectTransform)area.transform);
            var handle = NewImage(area.transform, "Handle", Cyan);
            Stretch(handle.rectTransform);
            var bar = barGo.AddComponent<Scrollbar>();
            bar.handleRect = handle.rectTransform;
            bar.targetGraphic = handle;
            bar.direction = Scrollbar.Direction.BottomToTop;
            bar.navigation = new Navigation { mode = Navigation.Mode.None };
            bar.colors = Tint(bar.colors);

            var scroll = scrollGo.AddComponent<ScrollRect>();
            scroll.viewport = _viewport;
            scroll.content = _content;
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 45f;
            scroll.inertia = false;
            scroll.verticalScrollbar = bar;
            scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.Permanent;
        }

        /// <summary>Distance from the list's top to the centre of the next row, and moves the cursor past it.</summary>
        private float NextRow()
        {
            float centre = _cursor + RowHeight * 0.5f;
            _cursor += RowHeight;
            return centre;
        }

        private void AddSectionHeader(string text)
        {
            _cursor += 22f;
            var header = NewText(_content, "Section_" + text, text, 26, Magenta, TextAnchor.MiddleLeft);
            PlaceFromTop(header.rectTransform, _cursor + 20f, new Vector2(940, 40));
            var line = NewImage(_content, "SectionRule", new Color(Magenta.r, Magenta.g, Magenta.b, 0.35f));
            PlaceFromTop(line.rectTransform, _cursor + 44f, new Vector2(940, 2));
            _cursor += 58f;
        }

        /// <summary>Centre an element <paramref name="fromTop"/> units below the list's top edge.</summary>
        private static void PlaceFromTop(RectTransform rt, float fromTop, Vector2 size)
        {
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 1f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(0f, -fromTop);
            rt.sizeDelta = size;
        }

        private void AddBindingRow(Transform parent, ControlAction action, float y, float height)
        {
            var row = NewRow(parent, ControlBindings.ActionName(action), y, 940f, height);

            var cap = NewImage(row.Root, "Key", new Color(Cyan.r, Cyan.g, Cyan.b, 0.08f));
            Place(cap.rectTransform, new Vector2(190, 0), new Vector2(380, height - 20f));
            AddFrame(cap.transform, Cyan, 0.3f);
            var value = NewText(cap.transform, "Value", "", 28, TextLight, TextAnchor.MiddleCenter);
            Stretch(value.rectTransform);
            _bindingTexts[action] = value;

            var button = cap.gameObject.AddComponent<Button>();
            button.targetGraphic = cap;
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            button.colors = Tint(button.colors);
            void Begin() { Select(_rows.IndexOf(row), false); UiAudio.Play(_click, 0.45f); StartRebind(action); }
            button.onClick.AddListener(Begin);
            row.Press = Begin;

            void Refresh()
            {
                value.text = ControlBindings.KeyName(ControlBindings.KeyFor(action));
                value.color = TextLight;
            }
            Refresh();
            _refreshers.Add(Refresh);
        }

        private Row NewRow(Transform parent, string label, float y, float width = 940f, float height = RowHeight)
        {
            var root = NewImage(parent, label + "Row", new Color(Cyan.r, Cyan.g, Cyan.b, 0.04f));
            if (parent == _content) PlaceFromTop(root.rectTransform, y, new Vector2(width, height - 10f)); // y: from the list's top
            else Place(root.rectTransform, new Vector2(0, y), new Vector2(width, height - 10f));

            var marker = NewImage(root.transform, "Marker", Cyan);
            var mrt = marker.rectTransform;
            mrt.anchorMin = new Vector2(0, 0); mrt.anchorMax = new Vector2(0, 1);
            mrt.offsetMin = new Vector2(0, 8); mrt.offsetMax = new Vector2(5, -8);

            var text = NewText(root.transform, "Label", label, 30, TextLight, TextAnchor.MiddleLeft);
            var trt = text.rectTransform;
            trt.anchorMin = Vector2.zero; trt.anchorMax = new Vector2(0.45f, 1f);
            trt.offsetMin = new Vector2(28, 0); trt.offsetMax = Vector2.zero;

            var row = new Row { Root = root.rectTransform, Label = text, Marker = marker };
            int index = _rows.Count;
            root.gameObject.AddComponent<PointerHover>().Entered = () => Select(index, true);
            _rows.Add(row);
            return row;
        }

        private void AddSliderRow(Transform parent, string label, float y, Func<float> get, Action<float> set)
        {
            var row = NewRow(parent, label, y);

            var sliderGo = new GameObject("Slider", typeof(RectTransform));
            sliderGo.transform.SetParent(row.Root, false);
            Place((RectTransform)sliderGo.transform, new Vector2(130, 0), new Vector2(440, 36));

            var track = NewImage(sliderGo.transform, "Track", new Color(Cyan.r, Cyan.g, Cyan.b, 0.18f));
            CenterBand(track.rectTransform, 6f);

            var fillArea = new GameObject("FillArea", typeof(RectTransform));
            fillArea.transform.SetParent(sliderGo.transform, false);
            CenterBand((RectTransform)fillArea.transform, 6f);
            var fill = NewImage(fillArea.transform, "Fill", Cyan);
            Stretch(fill.rectTransform);

            var handleArea = new GameObject("HandleArea", typeof(RectTransform));
            handleArea.transform.SetParent(sliderGo.transform, false);
            Stretch((RectTransform)handleArea.transform);
            var handle = NewImage(handleArea.transform, "Handle", TextLight);
            handle.rectTransform.sizeDelta = new Vector2(12, 32);

            var slider = sliderGo.AddComponent<Slider>();
            slider.fillRect = fill.rectTransform;
            slider.handleRect = handle.rectTransform;
            slider.targetGraphic = handle;
            slider.direction = Slider.Direction.LeftToRight;
            slider.minValue = 0f;
            slider.maxValue = 1f;
            slider.navigation = new Navigation { mode = Navigation.Mode.None }; // the panel handles keys itself
            slider.colors = Tint(slider.colors);

            var value = NewText(row.Root, "Value", "", 28, Cyan, TextAnchor.MiddleRight);
            Place(value.rectTransform, new Vector2(410, 0), new Vector2(100, 50));

            void Show(float v) => value.text = Mathf.RoundToInt(v * 100f) + "%";
            slider.SetValueWithoutNotify(get());
            Show(get());
            slider.onValueChanged.AddListener(v => { set(v); Show(v); });

            row.Step = d => slider.value = Mathf.Clamp01(Mathf.Round((slider.value + d * 0.05f) * 20f) / 20f);
            _refreshers.Add(() => { slider.SetValueWithoutNotify(get()); Show(get()); });
        }

        private void AddChoiceRow(Transform parent, string label, float y, Func<string> show, Action<int> change,
            float height = RowHeight)
        {
            var row = NewRow(parent, label, y, 940f, height);

            var value = NewText(row.Root, "Value", "", 30, TextLight, TextAnchor.MiddleCenter);
            Place(value.rectTransform, new Vector2(190, 0), new Vector2(380, 50));
            void Refresh() => value.text = show();

            void Change(int d) { change(d); Refresh(); }
            MakeArrow(row.Root, "<", new Vector2(-30, 0), () => { Select(_rows.IndexOf(row), false); Change(-1); });
            MakeArrow(row.Root, ">", new Vector2(410, 0), () => { Select(_rows.IndexOf(row), false); Change(1); });

            row.Step = Change;
            Refresh();
            _refreshers.Add(Refresh);
        }

        private void AddButtonRow(Transform parent, string label, Vector2 position, Action press)
        {
            var row = NewRow(parent, label, position.y, 300f);
            row.Root.anchoredPosition = position;
            row.Label.alignment = TextAnchor.MiddleCenter;
            row.Label.rectTransform.anchorMax = Vector2.one;
            row.Label.rectTransform.offsetMin = Vector2.zero;
            AddFrame(row.Root, Cyan, 0.45f);

            var button = row.Root.gameObject.AddComponent<Button>();
            button.targetGraphic = row.Root.GetComponent<Image>();
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            button.colors = Tint(button.colors);
            void Press() { UiAudio.Play(_click, 0.6f); press(); }
            button.onClick.AddListener(Press);
            row.Press = Press;
        }

        private void MakeArrow(Transform parent, string glyph, Vector2 position, Action onClick)
        {
            var bg = NewImage(parent, "Arrow" + glyph, new Color(Cyan.r, Cyan.g, Cyan.b, 0.08f));
            Place(bg.rectTransform, position, new Vector2(52, 50));
            var text = NewText(bg.transform, "Glyph", glyph, 32, Cyan, TextAnchor.MiddleCenter);
            Stretch(text.rectTransform);
            var button = bg.gameObject.AddComponent<Button>();
            button.targetGraphic = bg;
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            button.colors = Tint(button.colors);
            button.onClick.AddListener(() => { UiAudio.Play(_click, 0.35f); onClick(); });
        }

        // ---------------------------------------------------------------- helpers

        private static ColorBlock Tint(ColorBlock c)
        {
            c.normalColor = Color.white;
            c.highlightedColor = new Color(0.75f, 1.6f, 1.7f);
            c.pressedColor = Magenta;
            c.selectedColor = Color.white;
            c.colorMultiplier = 1.5f;
            c.fadeDuration = 0.08f;
            return c;
        }

        /// <summary>Thin border with bright corner brackets, like the rest of the menus.</summary>
        private static void AddFrame(Transform parent, Color accent, float alpha = 0.35f)
        {
            void Bar(Vector2 aMin, Vector2 aMax, Vector2 oMin, Vector2 oMax, float a)
            {
                var img = NewImage(parent, "Frame", new Color(accent.r, accent.g, accent.b, a));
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
                var c = new Vector2(cx, cy);
                float sx = cx == 0 ? 1f : -1f, sy = cy == 0 ? 1f : -1f;
                Bar(c, c, new Vector2(Mathf.Min(0, sx * arm), Mathf.Min(0, sy * thick)),
                    new Vector2(Mathf.Max(0, sx * arm), Mathf.Max(0, sy * thick)), 0.9f);
                Bar(c, c, new Vector2(Mathf.Min(0, sx * thick), Mathf.Min(0, sy * arm)),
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
            text.font = _font;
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

        private static void CenterBand(RectTransform rt, float height)
        {
            rt.anchorMin = new Vector2(0f, 0.5f);
            rt.anchorMax = new Vector2(1f, 0.5f);
            rt.anchoredPosition = Vector2.zero;
            rt.sizeDelta = new Vector2(0f, height);
        }

        /// <summary>Mouse-over picks the row, so keys and mouse share one highlight.</summary>
        private class PointerHover : MonoBehaviour, IPointerEnterHandler
        {
            public Action Entered;
            public void OnPointerEnter(PointerEventData eventData) => Entered?.Invoke();
        }
    }
}
