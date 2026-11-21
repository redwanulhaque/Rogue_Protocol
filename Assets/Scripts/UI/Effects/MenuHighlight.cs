using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace RogueProtocol.UI.Effects
{
    /// <summary>
    /// Neon hover/selection highlight for an invisible hotspot button over painted menu text.
    /// On hover or keyboard/gamepad selection: the highlight glitches in, light lines shoot out
    /// above and below the text, chevrons slide in from the sides, a soft glow breathes behind
    /// it and a shine sweeps across once. Pressing flashes it magenta.
    /// Builds its own visuals (procedural sprites), so it can be added to any button at runtime.
    /// </summary>
    [RequireComponent(typeof(Button))]
    public class MenuHighlight : MonoBehaviour,
        IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler, ISelectHandler, IDeselectHandler
    {
        [SerializeField] private Color color = new Color(0.0f, 0.95f, 1.0f);
        [SerializeField] private Color pressColor = new Color(1.0f, 0.15f, 0.75f);
        [SerializeField] private float fadeInSeconds = 0.18f;
        [SerializeField] private float fadeOutSeconds = 0.15f;

        [Tooltip("Off for hotspots over painted text (the button's own image is hidden). " +
                 "On for buttons that draw their own frame.")]
        [SerializeField] private bool keepButtonGraphic;
        [Tooltip("Parts of the button's own frame that light up to full brightness while highlighted.")]
        [SerializeField] private Graphic[] accents;

        private Button _button;
        private float[] _accentAlpha;
        private RectTransform _root;
        private Image _glow, _topLine, _bottomLine, _leftChevron, _rightChevron, _sweep;
        private bool _hovered, _selected;
        private float _value;          // 0 = off, 1 = fully on
        private float _onSince = -99f; // when it last turned on (glitch-in and sweep)
        private float _pressedAt = -99f;

        private static Sprite _glowSprite, _lineSprite, _chevronSprite, _sweepSprite;

        /// <summary>Adds the highlight to a button (once) and turns off its colour-tint transition.</summary>
        public static MenuHighlight Attach(Button button)
        {
            if (button == null) return null;
            var h = button.GetComponent<MenuHighlight>();
            return h != null ? h : button.gameObject.AddComponent<MenuHighlight>();
        }

        private void Awake()
        {
            _button = GetComponent<Button>();
            _button.transition = Selectable.Transition.None;
            if (!keepButtonGraphic && _button.targetGraphic != null)
                _button.targetGraphic.color = Color.clear; // still takes clicks

            if (accents == null) accents = new Graphic[0];
            _accentAlpha = new float[accents.Length];
            for (int i = 0; i < accents.Length; i++) _accentAlpha[i] = accents[i] != null ? accents[i].color.a : 0f;
            Build();
            Apply(0f);
        }

        public void OnPointerEnter(PointerEventData e) => SetHovered(true);
        public void OnPointerExit(PointerEventData e) => SetHovered(false);
        public void OnSelect(BaseEventData e) { if (!(e is PointerEventData)) SetSelected(true); }
        public void OnDeselect(BaseEventData e) => SetSelected(false);
        public void OnPointerDown(PointerEventData e) { if (_button.IsInteractable()) _pressedAt = Time.unscaledTime; }

        private void SetHovered(bool on) { bool was = IsOn; _hovered = on; if (!was && IsOn) _onSince = Time.unscaledTime; }
        private void SetSelected(bool on) { bool was = IsOn; _selected = on; if (!was && IsOn) _onSince = Time.unscaledTime; }
        private bool IsOn => (_hovered || _selected) && _button.IsInteractable();

        private void OnDisable()
        {
            _hovered = _selected = false;
            _value = 0f;
            Apply(0f);
        }

        private void Update()
        {
            float target = IsOn ? 1f : 0f;
            float speed = 1f / Mathf.Max(target > _value ? fadeInSeconds : fadeOutSeconds, 0.01f);
            _value = Mathf.MoveTowards(_value, target, Time.unscaledDeltaTime * speed);
            Apply(Time.unscaledTime);
        }

        private void Apply(float now)
        {
            float v = 1f - Mathf.Pow(1f - _value, 3f); // ease out
            if (accents != null && _accentAlpha != null)
                for (int i = 0; i < accents.Length; i++)
                    if (accents[i] != null)
                        accents[i].color = WithAlpha(accents[i].color, Mathf.Lerp(_accentAlpha[i], 1f, v));
            _root.gameObject.SetActive(v > 0.001f);
            if (v <= 0.001f) return;

            // Glitch-in: a few frames of jitter and flicker right after turning on.
            float sinceOn = now - _onSince;
            bool glitching = sinceOn < 0.14f;
            float flicker = glitching && Mathf.FloorToInt(sinceOn / 0.03f) % 2 == 1 ? 0.35f : 1f;
            _root.anchoredPosition = glitching ? new Vector2(Random.Range(-6f, 6f), 0f) : Vector2.zero;

            // Press: flash to magenta and back.
            float press = Mathf.Exp(-(now - _pressedAt) * 8f);
            var c = Color.Lerp(color, pressColor, press);

            float breathe = 0.85f + 0.15f * Mathf.Sin(now * 4f);
            _glow.color = WithAlpha(c, (0.32f + 0.25f * press) * v * breathe * flicker);
            _glow.rectTransform.localScale = new Vector3(0.6f + 0.4f * v, 1f, 1f);

            var lineColor = WithAlpha(Color.Lerp(c, Color.white, 0.35f), 0.9f * v * flicker);
            _topLine.color = _bottomLine.color = lineColor;
            _topLine.rectTransform.localScale = _bottomLine.rectTransform.localScale = new Vector3(v, 1f, 1f);

            float slide = Mathf.Lerp(40f, 0f, v) + 3f * Mathf.Sin(now * 6f);
            _leftChevron.rectTransform.anchoredPosition = new Vector2(-14f - slide, 0f);
            _rightChevron.rectTransform.anchoredPosition = new Vector2(14f + slide, 0f);
            _leftChevron.color = _rightChevron.color = WithAlpha(Color.Lerp(c, Color.white, 0.2f), v * flicker);

            // One shine across the text, just after turning on.
            float sweep = Mathf.Clamp01((sinceOn - 0.05f) / 0.4f);
            bool sweeping = sweep > 0f && sweep < 1f;
            _sweep.enabled = sweeping;
            if (sweeping)
            {
                float x = Mathf.Lerp(-0.25f, 1.25f, sweep);
                _sweep.rectTransform.anchorMin = new Vector2(x - 0.12f, -0.2f);
                _sweep.rectTransform.anchorMax = new Vector2(x + 0.12f, 1.2f);
                _sweep.color = WithAlpha(Color.white, 0.35f * Mathf.Sin(sweep * Mathf.PI));
            }
        }

        private void Build()
        {
            EnsureSprites();

            var rootGo = new GameObject("Highlight", typeof(RectTransform));
            rootGo.transform.SetParent(transform, false);
            _root = (RectTransform)rootGo.transform;
            _root.SetAsFirstSibling(); // behind the button's own label and frame
            Stretch(_root, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);

            _glow = MakeImage("Glow", _root, _glowSprite);
            Stretch(_glow.rectTransform, Vector2.zero, Vector2.one, new Vector2(-70f, -22f), new Vector2(70f, 22f));

            // Shine, clipped to the button.
            var clipGo = new GameObject("SweepClip", typeof(RectTransform));
            clipGo.transform.SetParent(_root, false);
            Stretch((RectTransform)clipGo.transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            clipGo.AddComponent<RectMask2D>();
            _sweep = MakeImage("Sweep", clipGo.transform, _sweepSprite);
            _sweep.rectTransform.localEulerAngles = new Vector3(0f, 0f, -18f);
            _sweep.rectTransform.offsetMin = _sweep.rectTransform.offsetMax = Vector2.zero;

            _topLine = MakeImage("TopLine", _root, _lineSprite);
            Stretch(_topLine.rectTransform, new Vector2(-0.08f, 1f), new Vector2(1.08f, 1f), new Vector2(0f, 1f), new Vector2(0f, 4f));
            _bottomLine = MakeImage("BottomLine", _root, _lineSprite);
            Stretch(_bottomLine.rectTransform, new Vector2(-0.08f, 0f), new Vector2(1.08f, 0f), new Vector2(0f, -4f), new Vector2(0f, -1f));

            _leftChevron = MakeChevron("LeftChevron", 0f, true);
            _rightChevron = MakeChevron("RightChevron", 1f, false);
        }

        private Image MakeChevron(string name, float anchorX, bool pointRight)
        {
            var img = MakeImage(name, _root, _chevronSprite);
            var rt = img.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(anchorX, 0.5f);
            rt.sizeDelta = new Vector2(18f, 26f);
            rt.localScale = new Vector3(pointRight ? 1f : -1f, 1f, 1f);
            return img;
        }

        private static Image MakeImage(string name, Transform parent, Sprite sprite)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var img = go.AddComponent<Image>();
            img.sprite = sprite;
            img.raycastTarget = false;
            return img;
        }

        private static void Stretch(RectTransform rt, Vector2 min, Vector2 max, Vector2 offMin, Vector2 offMax)
        {
            rt.anchorMin = min;
            rt.anchorMax = max;
            rt.offsetMin = offMin;
            rt.offsetMax = offMax;
        }

        private static Color WithAlpha(Color c, float a) { c.a = a; return c; }

        // --- procedural sprites (white, shape in the alpha) ---

        private static void EnsureSprites()
        {
            if (_glowSprite != null) return;

            // Soft wide ellipse.
            _glowSprite = MakeSprite(128, 64, (u, v) =>
            {
                float dx = (u - 0.5f) * 2f, dy = (v - 0.5f) * 2f;
                float d = Mathf.Sqrt(dx * dx + dy * dy);
                return Mathf.Pow(Mathf.Clamp01(1f - d), 1.6f);
            });

            // Line that is brightest in the middle and fades out at both ends.
            _lineSprite = MakeSprite(128, 8, (u, v) =>
            {
                float across = 1f - Mathf.Abs(v - 0.5f) * 2f;
                float along = Mathf.Sin(u * Mathf.PI);
                return Mathf.Clamp01(across * 1.6f) * along * along;
            });

            // ">" chevron.
            _chevronSprite = MakeSprite(32, 48, (u, v) =>
            {
                var p = new Vector2(u, v);
                float d = Mathf.Min(SegmentDistance(p, new Vector2(0.2f, 0.92f), new Vector2(0.75f, 0.5f)),
                                    SegmentDistance(p, new Vector2(0.75f, 0.5f), new Vector2(0.2f, 0.08f)));
                return Mathf.Clamp01((0.11f - d) / 0.05f);
            });

            // Soft vertical band for the shine.
            _sweepSprite = MakeSprite(32, 4, (u, v) => Mathf.Pow(Mathf.Sin(u * Mathf.PI), 2f));
        }

        private static float SegmentDistance(Vector2 p, Vector2 a, Vector2 b)
        {
            var ab = b - a;
            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
            return Vector2.Distance(p, a + ab * t);
        }

        private static Sprite MakeSprite(int w, int h, System.Func<float, float, float> alpha)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.DontSave
            };
            var px = new Color32[w * h];
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float a = Mathf.Clamp01(alpha((x + 0.5f) / w, (y + 0.5f) / h));
                px[y * w + x] = new Color32(255, 255, 255, (byte)(a * 255f));
            }
            tex.SetPixels32(px);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f));
        }
    }
}
