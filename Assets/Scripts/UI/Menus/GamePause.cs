using System;
using System.Collections.Generic;
using UnityEngine;

namespace Combat.UI
{
    // Stops game time and all game sound while anything holds it. Interface sound and music play on through ignoreListenerPause.
    public static class GamePause
    {
        private static readonly HashSet<object> owners = new HashSet<object>();
        private static float timeScale = 1f;

        public static bool Paused => owners.Count > 0;
        // The game just paused or went on.
        public static event Action Changed;

        public static void Push(object owner)
        {
            if (owner == null || !owners.Add(owner) || owners.Count != 1) return;
            timeScale = Time.timeScale;
            Time.timeScale = 0f;
            AudioListener.pause = true;
            Changed?.Invoke();
        }

        public static void Pop(object owner)
        {
            if (owner == null || !owners.Remove(owner) || owners.Count != 0) return;
            Time.timeScale = timeScale;
            AudioListener.pause = false;
            Changed?.Invoke();
        }

        // Play mode stopped while paused: the next session starts running.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetState()
        {
            if (Paused) Time.timeScale = timeScale;
            owners.Clear();
            AudioListener.pause = false;
        }
    }
}
