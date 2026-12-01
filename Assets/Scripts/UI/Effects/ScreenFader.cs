using System.Collections;
using UnityEngine;
using RogueProtocol.Core;
using UnityEngine.UI;

namespace RogueProtocol.UI.Effects
{
    /// <summary>
    /// Full-screen black overlay that survives scene loads. Creates itself on first use,
    /// so no scene needs to contain it. Blocks clicks while fading.
    /// </summary>
    public class ScreenFader : MonoBehaviour
    {
        private static ScreenFader _instance;
        private Image _overlay;
        private Coroutine _fade;
        private bool _loading;

        private static ScreenFader Instance
        {
            get
            {
                if (_instance == null) Create();
                return _instance;
            }
        }

        /// <summary>Fade to black, load the scene, fade back in.</summary>
        public static void LoadScene(string sceneName, float duration = 0.35f)
        {
            if (Instance._loading) return; // ignore double clicks mid-transition
            Instance.StartCoroutine(Instance.LoadRoutine(sceneName, duration));
        }

        /// <summary>
        /// Start fully black and fade in (e.g. when the game first opens).
        /// Ignored while a scene transition is running, since that fades in by itself.
        /// </summary>
        public static void FadeFromBlack(float duration)
        {
            var fader = Instance;
            if (fader._loading) return;
            if (fader._fade != null) fader.StopCoroutine(fader._fade);
            fader.SetAlpha(1f);
            fader._fade = fader.StartCoroutine(fader.FadeRoutine(1f, 0f, duration));
        }

        /// <summary>Raised when a fade-out to another scene begins (argument: fade duration).</summary>
        public static event System.Action<float> TransitionStarted;

        /// <summary>For other transitions (e.g. <see cref="CameraFeedTransition"/>) to raise <see cref="TransitionStarted"/>.</summary>
        public static void NotifyTransition(float duration) => TransitionStarted?.Invoke(duration);

        private IEnumerator LoadRoutine(string sceneName, float duration)
        {
            _loading = true;
            TransitionStarted?.Invoke(duration);
            if (_fade != null) { StopCoroutine(_fade); _fade = null; }
            var load = AsyncSceneLoad.Begin(sceneName);        // loads in the background while the screen fades out
            yield return FadeRoutine(GetAlpha(), 1f, duration);
            yield return AsyncSceneLoad.Finish(load, sceneName);
            yield return FadeRoutine(1f, 0f, duration);
            _loading = false;
        }

        private IEnumerator FadeRoutine(float from, float to, float duration)
        {
            _overlay.raycastTarget = true;
            for (float t = 0f; t < duration; t += AsyncSceneLoad.Dt)
            {
                SetAlpha(Mathf.Lerp(from, to, Mathf.SmoothStep(0f, 1f, t / duration)));
                yield return null;
            }
            SetAlpha(to);
            _overlay.raycastTarget = to > 0.01f;
        }

        private float GetAlpha() => _overlay.color.a;
        private void SetAlpha(float a) => _overlay.color = new Color(0f, 0f, 0f, a);

        private static void Create()
        {
            var go = new GameObject("ScreenFader");
            DontDestroyOnLoad(go);

            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 1000; // above every scene's UI
            go.AddComponent<GraphicRaycaster>();

            var overlayGo = new GameObject("Overlay", typeof(RectTransform));
            overlayGo.transform.SetParent(go.transform, false);
            var rt = overlayGo.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = rt.offsetMax = Vector2.zero;

            _instance = go.AddComponent<ScreenFader>();
            _instance._overlay = overlayGo.AddComponent<Image>();
            _instance.SetAlpha(0f);
            _instance._overlay.raycastTarget = false;
        }
    }
}
