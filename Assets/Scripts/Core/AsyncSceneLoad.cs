using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace RogueProtocol.Core
{
    /// <summary>
    /// Smooth scene changes for the transitions. <see cref="Begin"/> starts loading the next scene in the background
    /// at low priority, so the outgoing animation keeps its frame rate; <see cref="Finish"/> (once the screen is
    /// covered) loads the rest at full speed, switches scenes and lets the new scene's first frames (Awake / Start,
    /// texture uploads) pass before the reveal. Animations should step by <see cref="Dt"/>, which caps one slow frame
    /// so a fade eases on instead of jumping.
    /// </summary>
    public static class AsyncSceneLoad
    {
        /// <summary>Seconds this frame for transition animations: unscaled, at most 1/30 s.</summary>
        public static float Dt => Mathf.Min(Time.unscaledDeltaTime, 1f / 30f);

        /// <summary>Starts loading in the background (not shown yet). May return null; Finish handles that.</summary>
        public static AsyncOperation Begin(string sceneName)
        {
            Application.backgroundLoadingPriority = ThreadPriority.Low;    // a couple of ms a frame: animations stay smooth
            var op = SceneManager.LoadSceneAsync(sceneName);
            if (op != null) op.allowSceneActivation = false;
            return op;
        }

        /// <summary>True once the scene is loaded and only waiting to be switched to.</summary>
        public static bool Ready(AsyncOperation op) => op == null || op.progress >= 0.9f;

        /// <summary>Loads the rest at full speed, switches to the scene and waits out its first frames.</summary>
        public static IEnumerator Finish(AsyncOperation op, string sceneName)
        {
            Application.backgroundLoadingPriority = ThreadPriority.High;   // the screen is covered: go as fast as possible
            if (op == null)
            {
                SceneManager.LoadScene(sceneName);
            }
            else
            {
                while (op.progress < 0.9f) yield return null;
                op.allowSceneActivation = true;
                while (!op.isDone) yield return null;
            }
            Application.backgroundLoadingPriority = ThreadPriority.Normal;
            // The new scene's Awake / Start and first draw (texture uploads) happen over the next frames: let them
            // pass while the screen is still covered.
            yield return null;
            yield return null;
        }
    }
}
