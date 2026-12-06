using System.Collections;
using UnityEngine;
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
        [Tooltip("The frame round the player's health bar (takes the fighter's colour).")]
        [SerializeField] private Graphic playerHealthFrame;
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

        private void Awake()
        {
            _camera = Camera.main;
            if (playerEnergyFill != null) _energyImage = playerEnergyFill.GetComponent<Image>();
            if (playerHealthFill != null) _healthImage = playerHealthFill.GetComponent<Image>();
            if (_healthImage != null) _healthColor = _healthImage.color;
            if (playerHealthGlow != null) _glowColor = playerHealthGlow.color;
            if (popupTemplate != null) popupTemplate.gameObject.SetActive(false);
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

        /// <summary>The picked fighter's name, unit tag, colour (name, health bar, glow) and special.</summary>
        public void SetIdentity(string fighterName, string unitTag, Color accent, string special)
        {
            if (playerNameText != null) { playerNameText.text = fighterName; playerNameText.color = accent; }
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
            if (playerHealthFill != null && playerHealthFill.TryGetComponent<Image>(out var fill))
            {
                fill.color = accent;
                _healthColor = accent;
                var shine = playerHealthFill.Find("Shine");
                if (shine != null && shine.TryGetComponent<Image>(out var s))
                    s.color = Color.Lerp(accent, Color.white, 0.6f) * new Color(1f, 1f, 1f, 0.45f);
            }
            if (playerHealthLag != null && playerHealthLag.TryGetComponent<Image>(out var lag))
                lag.color = Color.Lerp(accent, Color.white, 0.75f) * new Color(1f, 1f, 1f, 0.75f);
            if (playerHealthGlow != null)
            {
                playerHealthGlow.color = new Color(accent.r, accent.g, accent.b, playerHealthGlow.color.a);
                _glowColor = playerHealthGlow.color;
            }
            if (playerHealthFrame != null)
                playerHealthFrame.color = new Color(accent.r, accent.g, accent.b, playerHealthFrame.color.a);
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
        /// ends.
        /// </summary>
        public void Banner(string text, Color color, int size = 130)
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
            StartCoroutine(Slam(t, color, bandImage));
        }

        private static IEnumerator Slam(Text t, Color color, Image band)
        {
            const float slam = 0.22f;
            for (float age = 0f; ; age += Time.unscaledDeltaTime)
            {
                float k = Mathf.Clamp01(age / slam);
                t.transform.localScale = Vector3.one * Mathf.Lerp(1.8f, 1f, 1f - (1f - k) * (1f - k));
                // In, then a slow glow pulse while it stays up.
                float glow = k < 1f ? k : 0.85f + 0.15f * Mathf.Sin((age - slam) * 4f);
                t.color = new Color(color.r, color.g, color.b, color.a * glow);
                band.color = new Color(0f, 0f, 0f, 0.6f * k);
                band.rectTransform.localScale = new Vector3(1f, Mathf.Lerp(0.2f, 1f, k), 1f);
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
