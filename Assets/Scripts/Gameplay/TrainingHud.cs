using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace RogueProtocol.Gameplay
{
    /// <summary>
    /// Training arena HUD, in the menus' neon-terminal style: the player's health bar (with a pale "damage" bar that
    /// trails behind and catches up, a numeric readout and a red pulse when low), the energy bar and the special's
    /// status, the dummy's health bar (optional), and floating text (damage,
    /// PARRY!, COUNTER! ...). Bars are Images whose right edge (anchorMax.x) is moved to show the value.
    /// </summary>
    public class TrainingHud : MonoBehaviour
    {
        [Header("Identity (set by TrainingSetup for the picked fighter)")]
        [SerializeField] private Text playerNameText;
        [SerializeField] private Text playerTagText;
        [SerializeField] private string specialName = "SPECIAL";

        [Header("Bars")]
        [SerializeField] private RectTransform playerHealthFill;
        [Tooltip("Optional: pale bar behind the health that drains to it a moment after a hit.")]
        [SerializeField] private RectTransform playerHealthLag;
        [Tooltip("Optional: glow behind the health bar; pulses red when health is low.")]
        [SerializeField] private Image playerHealthGlow;
        [Tooltip("Optional: \"HP 100 / 100\".")]
        [SerializeField] private Text playerHealthText;
        [SerializeField] private float maxHealthShown = 100f;
        [SerializeField] private RectTransform playerEnergyFill;
        [SerializeField] private Text specialLabel;
        [SerializeField] private RectTransform dummyHealthFill;
        [SerializeField] private RectTransform dummyHealthLag;
        [SerializeField] private Text dummyHealthText;
        [SerializeField] private float dummyMaxHealthShown = 100f;
        [Tooltip("Disabled text copied for each popup.")]
        [SerializeField] private Text popupTemplate;

        private Camera _camera;
        private Image _energyImage, _healthImage;
        private float _health = 1f, _lag = 1f, _lagHold;
        private float _dummy = 1f, _dummyLag = 1f, _dummyLagHold;
        private Color _healthColor, _glowColor;
        private static readonly Color EnergyReady = new Color(0.3f, 0.9f, 1f);
        private static readonly Color EnergyCharging = new Color(0.2f, 0.4f, 0.6f);
        private static readonly Color LowHealth = new Color(1f, 0.15f, 0.2f);
        /// <summary>The player's name and health bar, whoever they play.</summary>
        private static readonly Color PlayerGreen = new Color(0.2f, 1f, 0.45f);
        /// <summary>The opponent's name and health bar (the dummy in training, the enemy in the campaign).</summary>
        private static readonly Color EnemyRed = new Color(1f, 0.2f, 0.25f);
        /// <summary>Opacity of the dark box behind each panel (low, so the stage shows through).</summary>
        private const float PanelAlpha = 0.1f;

        private void Awake()
        {
            _camera = Camera.main;
            PaintPanel(playerHealthFill, playerHealthLag, PlayerGreen);
            PaintPanel(dummyHealthFill, dummyHealthLag, EnemyRed);
            if (playerEnergyFill != null) _energyImage = playerEnergyFill.GetComponent<Image>();
            if (playerHealthFill != null) _healthImage = playerHealthFill.GetComponent<Image>();
            if (_healthImage != null) _healthColor = _healthImage.color;
            if (playerHealthGlow != null) _glowColor = playerHealthGlow.color;
            if (popupTemplate != null) popupTemplate.gameObject.SetActive(false);
        }

        /// <summary>
        /// Colours a status panel (built by the scene generator) <paramref name="c"/>: its health fill, the fill's shine,
        /// the damage trail, and the panel's name, bar frame and glow (alphas kept); and makes the dark box behind the
        /// panel see-through. The panel is the fill's track's parent.
        /// </summary>
        private static void PaintPanel(RectTransform fill, RectTransform lag, Color c)
        {
            if (fill == null) return;
            if (fill.TryGetComponent<Image>(out var bar)) bar.color = c;
            var shine = fill.Find("Shine");
            if (shine != null && shine.TryGetComponent<Image>(out var s))
                s.color = Color.Lerp(c, Color.white, 0.6f) * new Color(1f, 1f, 1f, 0.45f);
            if (lag != null && lag.TryGetComponent<Image>(out var trail))
                trail.color = Color.Lerp(c, Color.white, 0.75f) * new Color(1f, 1f, 1f, 0.75f);
            var panel = fill.parent != null ? fill.parent.parent : null;
            if (panel == null) return;
            if (panel.TryGetComponent<Image>(out var box))
                box.color = new Color(box.color.r, box.color.g, box.color.b, PanelAlpha);
            foreach (var n in new[] { "Name", "HealthBarFrame", "HealthGlow" })
            {
                var part = panel.Find(n);
                if (part != null && part.TryGetComponent<Graphic>(out var g)) g.color = new Color(c.r, c.g, c.b, g.color.a);
            }
        }

        public void SetPlayer(float health01, float energy01, float specialCost01, float cooldownLeft, bool counterReady)
        {
            health01 = Mathf.Clamp01(health01);
            if (health01 < _health) _lagHold = 0.45f;          // took a hit: the pale bar waits, then drains
            if (health01 > _lag) _lag = health01;               // healed / reset: no trail
            _health = health01;
            SetFill(playerHealthFill, health01);
            if (playerHealthText != null)
                playerHealthText.text = $"HP {Mathf.CeilToInt(health01 * maxHealthShown)} / {maxHealthShown:0}";

            SetFill(playerEnergyFill, energy01);
            bool ready = energy01 >= specialCost01 && cooldownLeft <= 0f;
            if (_energyImage != null) _energyImage.color = ready ? EnergyReady : EnergyCharging;
            if (specialLabel != null)
            {
                specialLabel.text = counterReady ? "COUNTER READY"
                    : cooldownLeft > 0f ? $"{specialName}  {cooldownLeft:0.0}s"
                    : ready ? $"{specialName} READY  [L]" : $"{specialName}  CHARGING";
                specialLabel.color = counterReady ? new Color(1f, 0.85f, 0.2f) : ready ? EnergyReady : new Color(0.55f, 0.65f, 0.75f);
            }
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            // Damage trail: hold, then drain toward the health.
            if (_lagHold > 0f) _lagHold -= dt;
            else _lag = Mathf.MoveTowards(_lag, _health, 0.7f * dt);
            SetFill(playerHealthLag, _lag);
            if (_dummyLagHold > 0f) _dummyLagHold -= dt;
            else _dummyLag = Mathf.MoveTowards(_dummyLag, _dummy, 0.7f * dt);
            SetFillFromRight(dummyHealthLag, _dummyLag);

            // Low health: the bar and its glow pulse red.
            bool low = _health <= 0.25f;
            float pulse = low ? 0.5f + 0.5f * Mathf.Sin(Time.time * 8f) : 0f;
            if (_healthImage != null) _healthImage.color = Color.Lerp(_healthColor, LowHealth, pulse);
            if (playerHealthGlow != null)
            {
                var g = low ? Color.Lerp(_glowColor, LowHealth, 0.6f) : _glowColor;
                g.a = _glowColor.a * (low ? 0.6f + 0.8f * pulse : 1f);
                playerHealthGlow.color = g;
            }
        }

        /// <summary>The picked fighter's name, unit tag and special.</summary>
        public void SetIdentity(string fighterName, string unitTag, string special)
        {
            if (playerNameText != null) playerNameText.text = fighterName;
            if (playerTagText != null)
            {
                playerTagText.text = unitTag;
                // The tag follows the name, whatever its length (the scene is built with SENTRY's).
                if (playerNameText != null)
                {
                    var nameRect = playerNameText.rectTransform;
                    var tagRect = playerTagText.rectTransform;
                    float nameRight = nameRect.anchoredPosition.x + playerNameText.preferredWidth * (1f - nameRect.pivot.x);
                    tagRect.anchoredPosition = new Vector2(nameRight + 14f, tagRect.anchoredPosition.y);
                }
            }
            if (!string.IsNullOrEmpty(special)) specialName = special.ToUpperInvariant();
        }

        /// <summary>
        /// Campaign: the opponent's name in place of HOLO DUMMY (the panel is built with that text), without the
        /// training dummy's "// TARGET" tag beside it.
        /// </summary>
        public void SetDummyName(string opponent)
        {
            foreach (var text in GetComponentsInChildren<Text>(true))
            {
                if (text.text == "HOLO DUMMY") text.text = opponent;
                else if (text.text == "// TARGET") text.gameObject.SetActive(false);
            }
        }

        public void SetDummy(float health01)
        {
            health01 = Mathf.Clamp01(health01);
            if (health01 < _dummy) _dummyLagHold = 0.45f;
            if (health01 > _dummyLag) _dummyLag = health01;
            _dummy = health01;
            SetFillFromRight(dummyHealthFill, health01);
            if (dummyHealthText != null)
                dummyHealthText.text = $"HP {Mathf.CeilToInt(health01 * dummyMaxHealthShown)} / {dummyMaxHealthShown:0}";
        }

        private static void SetFill(RectTransform fill, float value)
        {
            if (fill == null) return;
            fill.anchorMax = new Vector2(Mathf.Clamp01(value), fill.anchorMax.y);
        }

        /// <summary>For the right-hand (mirrored) bar: it drains toward the right edge.</summary>
        private static void SetFillFromRight(RectTransform fill, float value)
        {
            if (fill == null) return;
            fill.anchorMin = new Vector2(1f - Mathf.Clamp01(value), fill.anchorMin.y);
        }

        /// <summary>Text that pops up at a point in the world, rises and fades.</summary>
        public void Popup(string text, Vector3 worldPosition, Color color, int size)
        {
            if (popupTemplate == null || _camera == null) return;
            var t = Instantiate(popupTemplate, popupTemplate.transform.parent);
            t.gameObject.SetActive(true);
            t.text = text;
            t.color = color;
            t.fontSize = size;
            var start = (Vector2)_camera.WorldToScreenPoint(worldPosition) + new Vector2(Random.Range(-30f, 30f), 0f);
            StartCoroutine(Rise(t, start));
        }

        /// <summary>
        /// A big word across the middle of the screen (DEFEATED) on a dark band: slams in and stays until the scene
        /// ends, or for <paramref name="seconds"/> when given (ROUND 2). <paramref name="under"/>: an optional smaller
        /// line below it, for one that stays.
        /// </summary>
        public void Banner(string text, Color color, int size = 130, string under = null, float seconds = 0f)
        {
            if (popupTemplate == null) return;
            var parent = popupTemplate.transform.parent;

            var band = new GameObject("BannerBand", typeof(RectTransform), typeof(Image));
            band.transform.SetParent(parent, false);
            var bandRect = (RectTransform)band.transform;
            bandRect.anchorMin = new Vector2(0f, 0.5f);
            bandRect.anchorMax = new Vector2(1f, 0.5f);
            bandRect.pivot = new Vector2(0.5f, 0.5f);
            bandRect.anchoredPosition = new Vector2(0f, 40f);
            bandRect.sizeDelta = new Vector2(0f, size * 1.6f);
            var bandImage = band.GetComponent<Image>();
            bandImage.raycastTarget = false;

            var t = Instantiate(popupTemplate, parent);
            t.gameObject.SetActive(true);
            t.text = text;
            t.fontSize = size;
            t.alignment = TextAnchor.MiddleCenter;
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            t.raycastTarget = false;
            var r = t.rectTransform;
            r.anchorMin = r.anchorMax = r.pivot = new Vector2(0.5f, 0.5f);
            r.anchoredPosition = new Vector2(0f, 40f);
            r.sizeDelta = new Vector2(1600f, size * 1.4f);
            if (!string.IsNullOrEmpty(under))
            {
                // Room for the second line: a taller band, with the word moved up in it.
                bandRect.sizeDelta = new Vector2(0f, size * 2.1f);
                r.anchoredPosition += new Vector2(0f, size * 0.25f);
                NewText((RectTransform)parent, under, 34, Color.white, new Vector2(0f, 40f - size * 0.62f))
                    .rectTransform.sizeDelta = new Vector2(1600f, 50f);
            }
            StartCoroutine(Slam(t, color, bandImage, seconds));
        }

        private static readonly Color LifeColor = new Color(1f, 0f, 0.55f);      // neon pink
        private static readonly Color LostLifeColor = new Color(0.35f, 0.4f, 0.5f, 0.45f);
        private Image[] _lives, _lifeGlows;

        /// <summary>Campaign (Medium and Hard): the lives as hearts under the special's status. One that was just lost flashes out.</summary>
        public void SetLives(int left, int max)
        {
            if (specialLabel == null) return;
            bool first = _lives == null;
            if (first)
            {
                _lives = new Image[max];
                _lifeGlows = new Image[max];
                var label = specialLabel.rectTransform;
                for (int i = 0; i < max; i++)
                {
                    var at = new Vector2(15f + i * 38f, -18f);
                    var glow = _lifeGlows[i] = NewImage("LifeGlow", label, new Color(LifeColor.r, LifeColor.g, LifeColor.b, 0.16f));
                    if (playerHealthGlow != null) glow.sprite = playerHealthGlow.sprite;
                    else glow.enabled = false;
                    glow.rectTransform.anchorMin = glow.rectTransform.anchorMax = Vector2.zero;
                    glow.rectTransform.sizeDelta = new Vector2(62f, 62f);
                    glow.rectTransform.anchoredPosition = at;
                    var heart = NewImage("Life", label, LifeColor);
                    heart.sprite = HeartSprite();
                    var r = heart.rectTransform;
                    r.anchorMin = r.anchorMax = Vector2.zero;
                    r.sizeDelta = new Vector2(30f, 30f);
                    r.anchoredPosition = at;
                    _lives[i] = heart;
                }
            }
            for (int i = 0; i < _lives.Length; i++)
            {
                bool had = _lives[i].color == LifeColor;
                _lifeGlows[i].gameObject.SetActive(i < left);
                if (i < left) _lives[i].color = LifeColor;
                else if (first || !had) _lives[i].color = LostLifeColor;
                else StartCoroutine(LoseHeart(_lives[i]));
            }
        }

        private static IEnumerator LoseHeart(Image heart)
        {
            const float life = 0.9f;
            for (float age = 0f; age < life; age += Time.unscaledDeltaTime)
            {
                float k = age / life;
                heart.color = Mathf.Repeat(age * 8f, 1f) < 0.5f ? Color.white : LifeColor;
                heart.transform.localScale = Vector3.one * (1f + 0.6f * Mathf.Sin(k * Mathf.PI));
                yield return null;
            }
            heart.color = LostLifeColor;
            heart.transform.localScale = Vector3.one;
        }

        private static Sprite _heart;

        /// <summary>A white heart, antialiased, drawn once and tinted by the Image.</summary>
        private static Sprite HeartSprite()
        {
            if (_heart != null) return _heart;
            const int n = 64, sub = 4;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                int inside = 0;
                for (int s = 0; s < sub * sub; s++)
                {
                    // The heart curve (x2 + y2 - 1)^3 = x2 y3, which spans about -1.2 .. 1.25.
                    float u = ((x + (s % sub + 0.5f) / sub) / n - 0.5f) * 2.5f;
                    float v = ((y + (s / sub + 0.5f) / sub) / n - 0.5f) * 2.5f + 0.1f;
                    float q = u * u + v * v - 1f;
                    if (q * q * q <= u * u * v * v * v) inside++;
                }
                px[y * n + x] = new Color32(255, 255, 255, (byte)(255 * inside / (sub * sub)));
            }
            tex.SetPixels32(px);
            tex.Apply();
            _heart = Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), 100f);
            return _heart;
        }

        private static IEnumerator Slam(Text t, Color color, Image band, float seconds)
        {
            const float slam = 0.22f;
            for (float age = 0f; seconds <= 0f || age < seconds; age += Time.unscaledDeltaTime)
            {
                float k = Mathf.Clamp01(age / slam);
                if (seconds > 0f) k = Mathf.Min(k, Mathf.Clamp01((seconds - age) / 0.15f));      // and out again
                t.transform.localScale = Vector3.one * Mathf.Lerp(1.8f, 1f, 1f - (1f - k) * (1f - k));
                // In, then a slow glow pulse while it stays up.
                float glow = k < 1f ? k : 0.85f + 0.15f * Mathf.Sin((age - slam) * 4f);
                t.color = new Color(color.r, color.g, color.b, color.a * glow);
                band.color = new Color(0f, 0f, 0f, 0.6f * k);
                band.rectTransform.localScale = new Vector3(1f, Mathf.Lerp(0.2f, 1f, k), 1f);
                yield return null;
            }
            Destroy(t.gameObject);
            Destroy(band.gameObject);
        }

        private static readonly Color ContinueColor = new Color(0.3f, 0.9f, 1f);

        /// <summary>
        /// Campaign win: a CONTINUE sign at the right edge of the screen, in the menus' neon-terminal style (a dark
        /// panel with glowing corner brackets, the word, and chevrons that chase toward the edge). It slides in, then
        /// calls <paramref name="onContinue"/> once, when Enter is pressed or the sign is clicked (the stage also
        /// continues when the player walks off to the right).
        /// </summary>
        public void ShowContinue(System.Action onContinue)
        {
            if (popupTemplate == null) return;
            var parent = popupTemplate.transform.parent;

            var root = new GameObject("ContinuePrompt", typeof(RectTransform)).GetComponent<RectTransform>();
            root.SetParent(parent, false);
            root.anchorMin = root.anchorMax = new Vector2(1f, 0.5f);
            root.pivot = new Vector2(1f, 0.5f);
            root.sizeDelta = new Vector2(330f, 128f);

            var panel = NewImage("Panel", root, new Color(0.02f, 0.05f, 0.09f, 0.78f));
            panel.rectTransform.anchorMin = Vector2.zero;
            panel.rectTransform.anchorMax = Vector2.one;
            panel.rectTransform.sizeDelta = Vector2.zero;
            var edge = NewImage("Edge", root, ContinueColor);         // a bright line down the panel's left side
            edge.rectTransform.anchorMin = new Vector2(0f, 0f);
            edge.rectTransform.anchorMax = new Vector2(0f, 1f);
            edge.rectTransform.pivot = new Vector2(0f, 0.5f);
            edge.rectTransform.sizeDelta = new Vector2(4f, -36f);
            var brackets = new List<Image>();
            foreach (var corner in new[] { new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(1f, 0f), new Vector2(1f, 1f) })
            {
                foreach (var horizontal in new[] { true, false })
                {
                    var b = NewImage("Bracket", root, ContinueColor);
                    var r = b.rectTransform;
                    r.anchorMin = r.anchorMax = r.pivot = corner;
                    r.sizeDelta = horizontal ? new Vector2(26f, 3f) : new Vector2(3f, 26f);
                    brackets.Add(b);
                }
            }

            var word = NewText(root, "CONTINUE", 44, ContinueColor, new Vector2(-50f, 14f));
            var hint = NewText(root, "MOVE RIGHT  //  ENTER", 17, new Color(0.55f, 0.65f, 0.75f), new Vector2(-50f, -30f));

            var chevrons = new Image[3][];
            for (int i = 0; i < 3; i++)
            {
                var c = new GameObject("Chevron", typeof(RectTransform)).GetComponent<RectTransform>();
                c.SetParent(root, false);
                c.anchorMin = c.anchorMax = new Vector2(1f, 0.5f);
                c.anchoredPosition = new Vector2(-96f + i * 24f, 4f);
                chevrons[i] = new[] { ChevronArm(c, 1f), ChevronArm(c, -1f) };
            }
            StartCoroutine(RunContinue(root, panel, brackets, word, hint, chevrons, onContinue));
        }

        private static Image NewImage(string name, Transform parent, Color color)
        {
            var img = new GameObject(name, typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            img.transform.SetParent(parent, false);
            img.color = color;
            img.raycastTarget = false;
            return img;
        }

        private Text NewText(RectTransform parent, string text, int size, Color color, Vector2 at)
        {
            var t = Instantiate(popupTemplate, parent);
            t.gameObject.SetActive(true);
            t.text = text;
            t.fontSize = size;
            t.color = color;
            t.alignment = TextAnchor.MiddleCenter;
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            t.raycastTarget = false;
            var r = t.rectTransform;
            r.anchorMin = r.anchorMax = r.pivot = new Vector2(0.5f, 0.5f);
            r.sizeDelta = new Vector2(300f, size * 1.4f);
            r.anchoredPosition = at;
            r.localScale = Vector3.one;
            return t;
        }

        /// <summary>One arm of a ">" chevron: a bar from the top (or bottom) left to the tip on the right.</summary>
        private static Image ChevronArm(RectTransform chevron, float up)
        {
            var arm = NewImage("Arm", chevron, ContinueColor);
            var r = arm.rectTransform;
            r.sizeDelta = new Vector2(27f, 6f);
            r.anchoredPosition = new Vector2(0f, up * 9f);
            r.localRotation = Quaternion.Euler(0f, 0f, -45f * up);
            return arm;
        }

        private IEnumerator RunContinue(RectTransform root, Image panel, List<Image> brackets,
                                        Text word, Text hint, Image[][] chevrons, System.Action onContinue)
        {
            const float slide = 0.4f;
            var canvas = root.GetComponentInParent<Canvas>();
            var eventCamera = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
            var panelColor = panel.color;
            for (float age = 0f; ; age += Time.unscaledDeltaTime)
            {
                // Slides in from beyond the right edge, with a little overshoot.
                float k = Mathf.Clamp01(age / slide);
                float ease = 1f + 2.2f * Mathf.Pow(k - 1f, 3f) + 1.2f * Mathf.Pow(k - 1f, 2f);
                float bob = k < 1f ? 0f : 6f * Mathf.Sin((age - slide) * 5f);
                root.anchoredPosition = new Vector2(Mathf.Lerp(360f, -36f, ease) + bob, 40f);

                // The brackets and the word glow and pulse; the chevrons light up one after another, toward the edge.
                float pulse = 0.75f + 0.25f * Mathf.Sin(age * 4f);
                foreach (var b in brackets) b.color = new Color(ContinueColor.r, ContinueColor.g, ContinueColor.b, pulse);
                word.color = Color.Lerp(ContinueColor, Color.white, 0.25f * (pulse - 0.5f));
                for (int i = 0; i < chevrons.Length; i++)
                {
                    float phase = Mathf.Repeat(age * 2.2f - i * 0.25f, 1f);
                    float lit = Mathf.Clamp01(1f - phase * 1.6f);
                    foreach (var arm in chevrons[i])
                        arm.color = new Color(ContinueColor.r, ContinueColor.g, ContinueColor.b, 0.25f + 0.75f * lit);
                }
                panel.color = new Color(panelColor.r, panelColor.g, panelColor.b, panelColor.a * k);
                hint.color = new Color(hint.color.r, hint.color.g, hint.color.b, k);

                if (k >= 1f)
                {
                    var kb = Keyboard.current;
                    var mouse = Mouse.current;
                    bool pressed = kb != null && (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame);
                    if (!pressed && mouse != null && mouse.leftButton.wasPressedThisFrame)
                        pressed = RectTransformUtility.RectangleContainsScreenPoint(root, mouse.position.ReadValue(), eventCamera);
                    if (pressed)
                    {
                        onContinue?.Invoke();
                        yield break;
                    }
                }
                yield return null;
            }
        }

        private static IEnumerator Rise(Text t, Vector2 start)
        {
            const float life = 0.9f;
            var color = t.color;
            for (float age = 0f; age < life; age += Time.deltaTime)
            {
                float k = age / life;
                t.rectTransform.position = start + Vector2.up * (90f * Mathf.Sqrt(k));
                t.transform.localScale = Vector3.one * (k < 0.1f ? Mathf.Lerp(1.4f, 1f, k / 0.1f) : 1f);   // pop in
                t.color = new Color(color.r, color.g, color.b, color.a * (k < 0.6f ? 1f : 1f - (k - 0.6f) / 0.4f));
                yield return null;
            }
            Destroy(t.gameObject);
        }
    }
}
