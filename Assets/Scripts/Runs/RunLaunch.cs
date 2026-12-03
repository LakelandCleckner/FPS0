using UnityEngine;

namespace Combat.Runs
{
    // Tier picked in the hub, carried across the load to the Dungeon's RunManager.
    public static class RunLaunch
    {
        public const string HubScene = "Hub";
        public const string DungeonScene = "Dungeon";

        private static int pending;

        public static bool HasPending => pending > 0;

        public static void Request(int tier) => pending = Mathf.Max(0, tier);

        public static void Clear() => pending = 0;

        public static bool TryTake(out int tier)
        {
            tier = pending;
            pending = 0;
            return tier > 0;
        }

        // Nothing carries over between play sessions, even with domain reload off.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetState() => pending = 0;
    }
}
