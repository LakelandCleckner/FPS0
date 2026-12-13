using System.Collections.Generic;
using UnityEngine;

namespace Combat.AI
{
    // Sounds enemies can hear (gunfire for now). Each listener checks the distance against its own hearing radius.
    public static class AINoise
    {
        // A list, not an event: an event copies its subscribers every time an enemy dies or spawns
        private static readonly List<EnemyPerception> listeners = new List<EnemyPerception>(128);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => listeners.Clear();

        public static void Listen(EnemyPerception p) => listeners.Add(p);

        public static void StopListening(EnemyPerception p)
        {
            int i = listeners.IndexOf(p);
            if (i < 0) return;
            listeners[i] = listeners[listeners.Count - 1];
            listeners.RemoveAt(listeners.Count - 1);
        }

        // Source is the transform that made it (the player, for gunfire). Backwards, so a listener can drop out mid-loop.
        public static void Emit(Vector3 position, Transform source)
        {
            for (int i = listeners.Count - 1; i >= 0; i--)
                if (i < listeners.Count) listeners[i].HearNoise(position, source);
        }
    }
}
