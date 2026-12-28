using UnityEngine;

namespace Combat.Runs
{
    // Tier picked in the hub (and a map, from tools), carried across the load to the Dungeon's RunManager.
    public static class RunLaunch
    {
        public const string HubScene = "Hub";
        public const string DungeonScene = "Dungeon";
        public const string MainMenuScene = "MainMenu";

        private static int pending;
        private static MapSO pendingMap;
        private static bool stayAfter;

        public static bool HasPending => pending > 0;
        public static bool HasMap => pendingMap != null;
        public static MapSO PendingMap => pendingMap;

        // The next run loads this map instead of a random one from the pool.
        public static void RequestMap(MapSO map) => pendingMap = map;

        public static MapSO TakeMap()
        {
            var map = pendingMap;
            pendingMap = null;
            return map;
        }

        // stay: the run ends in the Dungeon instead of going back to the hub (tool launches).
        public static void Request(int tier, bool stay = false)
        {
            pending = Mathf.Max(0, tier);
            stayAfter = stay;
        }

        public static void Clear()
        {
            pending = 0;
            pendingMap = null;
            stayAfter = false;
        }

        public static bool TryTake(out int tier) => TryTake(out tier, out _);

        public static bool TryTake(out int tier, out bool stay)
        {
            tier = pending;
            stay = stayAfter;
            pending = 0;
            stayAfter = false;
            return tier > 0;
        }

        // Nothing carries over between play sessions, even with domain reload off.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetState() => Clear();
    }
}
