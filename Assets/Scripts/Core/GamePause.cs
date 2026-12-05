using System;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace RogueProtocol.Core
{
    /// <summary>
    /// The game's paused state (the pause menu sets it). Paused: scaled time stops (fighters, the enemy, the fight's
    /// timers), the fight's sounds pause, and fight controls read as released (<see cref="ControlBindings"/>). Effects
    /// and menus that run on unscaled time keep going. Any scene load unpauses.
    /// </summary>
    public static class GamePause
    {
        public static bool IsPaused { get; private set; }

        /// <summary>Raised with the new state whenever it changes.</summary>
        public static event Action<bool> Changed;

        public static void Set(bool paused)
        {
            if (IsPaused == paused) return;
            IsPaused = paused;
            Time.timeScale = paused ? 0f : 1f;
            AudioListener.pause = paused;           // UI sounds ignore this (UiAudio), so the menu still clicks
            Changed?.Invoke(paused);
        }

        // Domain reload is off in this project: start every Play session unpaused.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            IsPaused = false;
            Changed = null;
            AudioListener.pause = false;
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (mode == LoadSceneMode.Single) Set(false);
        }
    }
}
