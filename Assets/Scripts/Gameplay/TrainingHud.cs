using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace RogueProtocol.Gameplay
{
    /// <summary>
    /// Training arena HUD: the player's health and energy bars (with a marker at the special's cost),
    /// the special's status, the dummy's health bar, and floating text (damage, PARRY!, COUNTER! ...).
    /// Bars are Images whose right edge (anchorMax.x) is moved to show the value.
    /// </summary>
    public class TrainingHud : MonoBehaviour
    {
        [SerializeField] private RectTransform playerHealthFill;
        [SerializeField] private RectTransform playerEnergyFill;
        [Tooltip("Thin line on the energy bar at the special's cost.")]
        [SerializeField] private RectTransform specialCostMarker;
        [SerializeField] private Text specialLabel;
        [SerializeField] private RectTransform dummyHealthFill;
        [Tooltip("Disabled text copied for each popup.")]
        [SerializeField] private Text popupTemplate;

        private Camera _camera;
        private Image _energyImage;
        private static readonly Color EnergyReady = new Color(1f, 0.3f, 0.8f);
        private static readonly Color EnergyCharging = new Color(0.55f, 0.25f, 0.5f);

        private void Awake()
        {
            _camera = Camera.main;
            if (playerEnergyFill != null) _energyImage = playerEnergyFill.GetComponent<Image>();
            if (popupTemplate != null) popupTemplate.gameObject.SetActive(false);
        }

        public void SetPlayer(float health01, float energy01, float specialCost01, float cooldownLeft, bool counterReady)
        {
            SetFill(playerHealthFill, health01);
            SetFill(playerEnergyFill, energy01);
            bool ready = energy01 >= specialCost01 && cooldownLeft <= 0f;
            if (_energyImage != null) _energyImage.color = ready ? EnergyReady : EnergyCharging;
            if (specialCostMarker != null)
            {
                specialCostMarker.anchorMin = new Vector2(specialCost01, 0f);
                specialCostMarker.anchorMax = new Vector2(specialCost01, 1f);
            }
            if (specialLabel != null)
            {
                specialLabel.text = counterReady ? "COUNTER READY"
                    : cooldownLeft > 0f ? $"SPECIAL  {cooldownLeft:0.0}s"
                    : ready ? "SPECIAL READY  [3]" : "SPECIAL  charging";
                specialLabel.color = counterReady ? new Color(1f, 0.85f, 0.2f) : ready ? EnergyReady : new Color(0.7f, 0.7f, 0.8f);
            }
        }

        public void SetDummy(float health01) => SetFill(dummyHealthFill, health01);

        private static void SetFill(RectTransform fill, float value)
        {
            if (fill == null) return;
            fill.anchorMax = new Vector2(Mathf.Clamp01(value), fill.anchorMax.y);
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
