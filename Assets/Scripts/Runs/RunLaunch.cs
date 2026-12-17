using UnityEngine;

namespace Combat.Runs
{
    // Tier picked in the hub (and a map, from tools), carried across the load to the Dungeon's RunManager.
    public static class RunLaunch
    {
        public const string HubScene = "Hub";
        public const string DungeonScene = "Dungeon";

        private static int pending;
        private static MapSO pendingMap;

        public static bool HasPending => pending > 0;
        public static bool HasMap => pendingMap != null;

        // The next run loads this map instead of a random one from the pool.
        public static void RequestMap(MapSO map) => pendingMap = map;

        public static MapSO TakeMap()
        {
            var map = pendingMap;
            pendingMap = null;
            return map;
        }

        public static void Request(int tier) => pending = Mathf.Max(0, tier);

        public static void Clear()
        {
            pending = 0;
            pendingMap = null;
        }

        public static bool TryTake(out int tier)
        {
            tier = pending;
            pending = 0;
            return tier > 0;
        }

        // Nothing carries over between play sessions, even with domain reload off.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetState() => Clear();
    }
}
