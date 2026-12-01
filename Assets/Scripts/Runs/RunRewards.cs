using UnityEngine;
using Combat.Enemies;
using Combat.Loadout;
using Combat.Progression;

namespace Combat.Runs
{
    // Clear rewards: clear XP on the boss kill, then a reward chest and an exit in the boss room.
    // Taking the exit opens the chest if needed, collects drops left behind and ends the run.
    [RequireComponent(typeof(RunManager), typeof(RunRooms))]
    public class RunRewards : MonoBehaviour
    {
        [Tooltip("Found in the scene if empty.")]
        [SerializeField] private PlayerXp xp;
        [SerializeField] private Color chestColor = new Color(0.86f, 0.7f, 0.42f, 1f);
        [SerializeField] private Color exitColor = new Color(0.4f, 0.8f, 1f, 1f);
        [Tooltip("Distance from the boss room's back wall to the exit.")]
        [Min(0f)] [SerializeField] private float exitInset = 0.6f;
        [Tooltip("Distance from the exit to the chest.")]
        [Min(1f)] [SerializeField] private float chestGap = 3.5f;

        private RunManager run;
        private RunRooms rooms;
        private RunChest chest;

        public RunChest Chest => chest;

        private void Awake()
        {
            run = GetComponent<RunManager>();
            rooms = GetComponent<RunRooms>();
            if (xp == null) xp = FindFirstObjectByType<PlayerXp>();
        }

        private void OnEnable()
        {
            run.Cleared += HandleCleared;
            run.Ended += HandleEnded;
        }

        private void OnDisable()
        {
            run.Cleared -= HandleCleared;
            run.Ended -= HandleEnded;
        }

        // Clear XP worth a number of Minor kills at the run tier, more for a deathless run.
        public float ClearXp(int tier, int deaths)
        {
            var s = run.Settings;
            if (s == null || xp == null || xp.Settings == null) return 0f;
            float share = xp.Settings.player != null ? xp.Settings.player.killShare : 1f;
            float amount = xp.Settings.KillXp(EnemyRank.Minor, tier) * share * s.clearXpKills;
            return deaths == 0 ? amount * (1f + s.deathlessXpBonus) : amount;
        }

        public int ChestDrops(int deaths)
        {
            var s = run.Settings;
            if (s == null) return 0;
            return s.rewardDrops + (deaths == 0 ? s.deathlessExtraDrops : 0);
        }

        private void HandleCleared(RunManager r)
        {
            float amount = ClearXp(r.RunTier, r.Deaths);
            if (amount > 0f) xp.AddXp(amount);
            Debug.Log($"[RunRewards] Clear XP {amount:0} (before bonus stats), {ChestDrops(r.Deaths)} chest drops.");

            var room = rooms.BossRoom;
            if (room == null) { Debug.LogWarning("[RunRewards] No boss room; no chest or exit."); return; }
            float back = room.depth * 0.5f - exitInset;
            float chestZ = Mathf.Max(0f, back - chestGap);
            chest = RunChest.Create(room.transform, new Vector3(0f, 0.05f, chestZ), r.Settings.chestLoot, ChestDrops(r.Deaths), chestColor);
            RunExit.Create(room.transform, new Vector3(0f, 0.05f, back), exitColor, _ => r.ExitRun());
        }

        // Chest drops still on the floor go to the player before the room is removed.
        private void HandleEnded(RunManager r)
        {
            if (chest == null) return;
            if (!chest.Opened) chest.Open();
            var inventory = FindFirstObjectByType<PlayerInventory>();
            if (inventory != null)
            {
                int collected = 0;
                foreach (var drop in chest.Spawned)
                    if (drop != null && drop.Collect(inventory.transform.root)) collected++;
                if (collected > 0) Debug.Log($"[RunRewards] Collected {collected} chest drops left behind.");
            }
            chest = null;
        }
    }
}
