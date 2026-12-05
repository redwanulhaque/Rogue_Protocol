using UnityEngine;

namespace RogueProtocol.Gameplay
{
    /// <summary>
    /// Hit-stop: freezes the game for a split second when a hit lands, so it reads as heavy rather than floaty.
    /// Pauses scaled time (fighters, the dummy); effects that use unscaled time (impact flashes, sparks, the camera
    /// shake, the UI) keep playing through it. Creates itself on first use; restores time when it ends or is destroyed.
    /// </summary>
    public class HitStop : MonoBehaviour
    {
        private static HitStop _instance;
        private float _left;

        /// <summary>Freezes for <paramref name="seconds"/> of real time (overlapping stops take the longest).</summary>
        public static void Trigger(float seconds)
        {
            if (seconds <= 0f) return;
            if (_instance == null) _instance = new GameObject("HitStop").AddComponent<HitStop>();
            _instance._left = Mathf.Max(_instance._left, seconds);
            Time.timeScale = 0f;
        }

        private void Update()
        {
            if (_left <= 0f) return;
            _left -= Time.unscaledDeltaTime;
            if (_left <= 0f && !Core.GamePause.IsPaused) Time.timeScale = 1f;
        }

        private void OnDestroy()
        {
            if (_left > 0f && !Core.GamePause.IsPaused) Time.timeScale = 1f;
            if (_instance == this) _instance = null;
        }
    }
}
