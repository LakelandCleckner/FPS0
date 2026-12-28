using System.Collections.Generic;
using UnityEngine;
using Combat.Core;
using Combat.Economy;
using Combat.Enemies;
using Combat.Events;
using Combat.Loadout;
using Combat.Loot;
using Combat.Progression;
using Combat.Sources;
using Combat.Weapons;

namespace Combat.Runs
{
    // What the player did and got in the current or last run, for the results screen. RunReturn adds it next to the RunManager.
    public class RunRecord : MonoBehaviour
    {
        private RunManager run;
        private RunRewards rewards;
        private PlayerXp xp;
        private GearXp gear;
        private WeaponEventBus bus;

        // The map's name; null for rooms
        public string MapLabel { get; private set; }
        public int LevelBefore { get; private set; }
        public int LevelAfter => xp != null ? xp.Level : LevelBefore;
        // How full the level was, 0 to 1
        public float LevelProgressBefore { get; private set; }
        public float LevelProgressAfter => xp != null ? xp.Player.Progress : LevelProgressBefore;
        // XP from this level to the next
        public float XpNeeded(int level) => xp != null && xp.Player.Type != null ? xp.Player.Type.Needed(level) : 0f;
        public bool MaxLevel => xp != null && xp.Player.Type != null && xp.Player.Type.IsCapped(xp.Level);
        // All XP the player got, the clear XP included
        public float XpGained { get; private set; }
        public ClearXpParts ClearXp => rewards != null ? rewards.PaidXp : default;
        public int AttributePoints { get; private set; }
        public int Majors { get; private set; }
        public int Elites { get; private set; }
        public int Minibosses { get; private set; }
        public float HighestHit { get; private set; }
        public bool ReachedBoss { get; private set; }
        // Share of the boss's health left when the run failed
        public float BossHealth { get; private set; }

        // Weapon and armor instances, in the order they were picked up
        public IReadOnlyList<object> Items => items;
        public IReadOnlyDictionary<CurrencySO, int> Coins => coins;
        // Mastery levels gained by weapon archetype
        public IReadOnlyDictionary<WeaponArchetypeSO, int> Mastery => mastery;

        private readonly List<object> items = new List<object>();
        private readonly Dictionary<CurrencySO, int> coins = new Dictionary<CurrencySO, int>();
        private readonly Dictionary<WeaponArchetypeSO, int> mastery = new Dictionary<WeaponArchetypeSO, int>();

        // The pellets of one shot, added up per target like the damage numbers
        private readonly Dictionary<ICombatant, float> pellets = new Dictionary<ICombatant, float>();
        private (IDamageSource, int) pelletShot;

        private void Awake()
        {
            run = GetComponent<RunManager>();
            rewards = GetComponent<RunRewards>();
            xp = FindFirstObjectByType<PlayerXp>();
            gear = FindFirstObjectByType<GearXp>();
            if (xp != null) bus = xp.transform.root.GetComponentInChildren<WeaponEventBus>(true);
        }

        private void OnEnable()
        {
            run.Started += HandleStarted;
            run.BossStarted += HandleBoss;
            run.Failed += HandleFailed;
            ItemDrop.Collected += HandleItem;
            CoinDrop.Collected += HandleCoins;
            if (xp != null) { xp.KillAwarded += HandleKill; xp.LevelledUp += HandleLevel; xp.Gained += HandleXp; }
            if (gear != null) gear.MasteryLevelledUp += HandleMastery;
            if (bus != null) bus.Subscribe(WeaponEventType.Hit, HandleHit, null, HitSourceMask.All);
        }

        private void OnDisable()
        {
            run.Started -= HandleStarted;
            run.BossStarted -= HandleBoss;
            run.Failed -= HandleFailed;
            ItemDrop.Collected -= HandleItem;
            CoinDrop.Collected -= HandleCoins;
            if (xp != null) { xp.KillAwarded -= HandleKill; xp.LevelledUp -= HandleLevel; xp.Gained -= HandleXp; }
            if (gear != null) gear.MasteryLevelledUp -= HandleMastery;
            if (bus != null) bus.Unsubscribe(WeaponEventType.Hit, HandleHit);
        }

        private void HandleStarted(RunManager r)
        {
            // Read now, because the map is unloaded when the run ends
            MapLabel = r.Space is RunMaps maps && maps.Current != null ? maps.Current.Map.Label : null;
            LevelBefore = xp != null ? xp.Level : 1;
            LevelProgressBefore = xp != null ? xp.Player.Progress : 0f;
            XpGained = 0f;
            AttributePoints = Majors = Elites = Minibosses = 0;
            HighestHit = BossHealth = 0f;
            ReachedBoss = false;
            items.Clear();
            coins.Clear();
            mastery.Clear();
            pellets.Clear();
            pelletShot = default;
        }

        private void HandleBoss(RunManager r) => ReachedBoss = true;

        // Before Ended, which takes the boss away
        private void HandleFailed(RunManager r)
        {
            var boss = r.Space != null ? r.Space.Boss : null;
            var health = boss != null ? boss.GetComponent<CombatantHealth>() : null;
            BossHealth = health != null ? Mathf.Clamp01(health.CurrentHealth / Mathf.Max(1f, health.MaxHealth)) : 0f;
        }

        private void HandleItem(PlayerInventory inventory, object item, bool toVault)
        {
            if (item != null && !items.Contains(item)) items.Add(item);
        }

        private void HandleCoins(PlayerWallet wallet, CurrencySO currency, int amount)
        {
            if (currency == null) return;
            coins.TryGetValue(currency, out int had);
            coins[currency] = had + amount;
        }

        private void HandleKill(EnemyRank rank, int tier, WeaponDamageSource weapon, float killXp)
        {
            if (!run.InRun) return;
            if (rank == EnemyRank.Major) Majors++;
            else if (rank == EnemyRank.Elite) Elites++;
            else if (rank == EnemyRank.Miniboss) Minibosses++;
        }

        private void HandleXp(float amount) => XpGained += amount;

        private void HandleLevel(int level)
        {
            var s = xp.Settings;
            if (s != null && level <= s.softCap) AttributePoints += s.attributePointsPerLevel;
        }

        private void HandleMastery(WeaponArchetypeSO archetype, int level)
        {
            if (archetype == null) return;
            mastery.TryGetValue(archetype, out int had);
            mastery[archetype] = had + 1;
        }

        private void HandleHit(WeaponEvent e)
        {
            var hit = e.Hit;
            if (hit == null || !run.InRun) return;
            float damage = hit.DamageDealt;
            if (hit.Source == HitSource.Direct && hit.Shot.IsPellet && hit.Target != null)
            {
                var shot = (hit.DamageSource, hit.Shot.ShotId);
                if (!shot.Equals(pelletShot)) { pelletShot = shot; pellets.Clear(); }
                pellets.TryGetValue(hit.Target, out float had);
                damage += had;
                pellets[hit.Target] = damage;
            }
            if (damage > HighestHit) HighestHit = damage;
        }
    }
}
