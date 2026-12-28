using System.Collections.Generic;
using UnityEngine;
using Combat.Economy;
using Combat.Loadout;
using Combat.Loot;
using Combat.Progression;

namespace Combat.Runs
{
    // Clear rewards: clear XP on the boss kill, then a reward chest and an exit where the run space puts them (the boss room).
    // Taking the exit opens the chest if needed, collects drops left behind and ends the run.
    [RequireComponent(typeof(RunManager))]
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
        private RunChest chest;
        private readonly List<ItemDrop> left = new List<ItemDrop>();

        public RunChest Chest => chest;
        // Clear XP paid for the current or last run, with the player's XP bonus in it.
        public ClearXpParts PaidXp { get; private set; }

        // Chest drops still on the floor.
        public int DropsLeft
        {
            get
            {
                if (chest == null) return 0;
                chest.Left(left);
                return left.Count;
            }
        }

        private void Awake()
        {
            run = GetComponent<RunManager>();
            if (xp == null) xp = FindFirstObjectByType<PlayerXp>();
        }

        private void OnEnable()
        {
            run.Started += HandleStarted;
            run.Cleared += HandleCleared;
            run.Ended += HandleEnded;
        }

        private void OnDisable()
        {
            run.Started -= HandleStarted;
            run.Cleared -= HandleCleared;
            run.Ended -= HandleEnded;
        }

        private void HandleStarted(RunManager r) => PaidXp = default;

        public int ChestDrops(int deaths) => run.Settings != null ? run.Settings.ChestDrops(deaths) : 0;

        private void HandleCleared(RunManager r)
        {
            var clear = r.Settings != null && xp != null ? r.Settings.ClearXp(xp.Settings, r.RunTier, r.Deaths, r.NewBest) : default;
            if (clear.Total > 0f)
            {
                PaidXp = clear.Times(xp.Bonus(xp.Settings.player));
                xp.AddXp(clear.Total);
            }
            Debug.Log($"[RunRewards] Clear XP {clear.Total:0} (before bonus stats; {clear.NewBest:0} for a new highest tier), {ChestDrops(r.Deaths)} chest drops.");

            var space = r.Space;
            if (space == null || !space.TryGetRewardSpot(exitInset, chestGap, out var parent, out var chestAt, out var exitAt))
            {
                Debug.LogWarning("[RunRewards] No reward spot; no chest or exit.");
                return;
            }
            chest = RunChest.Create(parent, chestAt, r.Settings.chestLoot, ChestDrops(r.Deaths), chestColor,
                                    r.Settings.economy, r.RunTier, r.Deaths);
            RunExit.Create(parent, exitAt, exitColor, _ => r.ExitRun());
        }

        // Chest drops still on the floor go to the player before the room is removed; taking the exit also collects every coin pickup.
        private void HandleEnded(RunManager r)
        {
            // Opened first so its coins are on the floor to collect.
            if (chest != null && !chest.Opened) chest.Open();
            if (r.Current == RunManager.State.Cleared) CollectCoins();
            if (chest == null) return;
            var inventory = FindFirstObjectByType<PlayerInventory>();
            if (inventory != null)
            {
                int collected = 0;
                chest.Left(left);
                foreach (var drop in left)
                    if (drop.Collect(inventory.transform.root)) collected++;
                if (collected > 0) Debug.Log($"[RunRewards] Collected {collected} chest drops left behind.");
            }
            chest = null;
        }

        private static void CollectCoins()
        {
            var wallet = FindFirstObjectByType<PlayerWallet>();
            if (wallet == null) return;
            int collected = 0;
            var coins = new List<CoinDrop>(CoinDrop.Live);
            foreach (var c in coins)
                if (c != null && c.Collect(wallet)) collected++;
            if (collected > 0) Debug.Log($"[RunRewards] Collected {collected} coin pickups left behind.");
        }
    }
}
