using System.Collections;
using RogueProtocol.Core;
using RogueProtocol.UI.Effects;
using UnityEngine;
using UnityEngine.UI;

namespace RogueProtocol.UI
{
    /// <summary>
    /// Scene 1: title screen with Start Game, Settings and Exit.
    /// Start Game dives the camera into the red-lit citadel, flashes, then loads the main menu.
    /// </summary>
    public class IntroMenu : MonoBehaviour
    {
        [SerializeField] private Button startButton;
        [SerializeField] private Button settingsButton;
        [SerializeField] private Button exitButton;

        [Header("Start Game transition: dive into the citadel")]
        [Tooltip("Point in the artwork to dive into (0..1, 0,0 = bottom-left). Default: the red-lit citadel above the title.")]
        [SerializeField] private Vector2 diveTarget = new Vector2(0.503f, 0.746f);
        [SerializeField] private float diveSeconds = 1.5f;
        [SerializeField] private float diveZoom = 9f;
        [SerializeField] private Color flashColor = new Color(0.75f, 1f, 1f);

        private bool _diving;

        private void Awake()
        {
            GameSession.Reset();
            foreach (var b in new[] { startButton, settingsButton, exitButton })
                MenuHighlight.Attach(b);
            startButton.onClick.AddListener(OnStart);
            if (settingsButton != null) settingsButton.onClick.AddListener(OnSettings);
            if (exitButton != null) exitButton.onClick.AddListener(OnExit);
        }

        private void OnStart()
        {
            if (_diving) return;
            StartCoroutine(DiveAndLoad());
        }

        private IEnumerator DiveAndLoad()
        {
            _diving = true;
            foreach (var b in new[] { startButton, settingsButton, exitButton })
                if (b != null) b.interactable = false;

            var animator = FindFirstObjectByType<IntroAnimator>();
            if (animator == null)
            {
                SceneLoader.Load(SceneNames.MainMenu);
                yield break;
            }

            var flash = CreateFlash();
            animator.DiveTarget = diveTarget;
            float logZoom = Mathf.Log(diveZoom);

            for (float t = 0f; t < diveSeconds; t += Time.unscaledDeltaTime)
            {
                float p = t / diveSeconds;
                // A small pull back first (anticipation), then an accelerating dive.
                float pullBack = 1f - 0.04f * Mathf.Sin(Mathf.PI * Mathf.Clamp01(p / 0.25f));
                animator.DiveZoom = Mathf.Exp(logZoom * p * p * p) * pullBack;
                animator.DiveCenter = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(p / 0.7f));

                float f = Mathf.Clamp01((p - 0.65f) / 0.35f);
                flash.color = new Color(flashColor.r, flashColor.g, flashColor.b, f * f);
                yield return null;
            }

            flash.color = flashColor;
            SceneLoader.Load(SceneNames.MainMenu); // fades the flash out to black, then in on the menu
        }

        /// <summary>Full-screen flash above the scene's UI (but under the scene fader).</summary>
        private static Image CreateFlash()
        {
            var go = new GameObject("DiveFlash");
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 900;

            var imageGo = new GameObject("Flash", typeof(RectTransform));
            imageGo.transform.SetParent(go.transform, false);
            var rt = (RectTransform)imageGo.transform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
            var image = imageGo.AddComponent<Image>();
            image.raycastTarget = true; // nothing else is clickable during the dive
            image.color = Color.clear;
            return image;
        }

        private void OnSettings()
        {
            // No settings screen yet.
            Debug.Log("Settings not implemented yet.");
        }

        private void OnExit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }
    }
}
