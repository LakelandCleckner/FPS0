using System.Collections.Generic;
using UnityEngine;
using Combat.AI;
using Combat.Enemies;
using Combat.Loading;

namespace Combat.Runs
{
    public enum RunSpaceMode { Rooms, Maps }

    // What a clear pays in XP, by reason.
    public struct ClearXpParts
    {
        public float Clear, Deathless, NewBest;
        public float Total => Clear + Deathless + NewBest;

        public ClearXpParts Times(float factor)
            => new ClearXpParts { Clear = Clear * factor, Deathless = Deathless * factor, NewBest = NewBest * factor };
    }

    // Timer, progress, run space (rooms or maps), death penalties and clear rewards for a run.
    [CreateAssetMenu(fileName = "RunSettings", menuName = "Combat/Runs/Run Settings")]
    public class RunSettingsSO : ScriptableObject
    {
        [Header("Timer")]
        [Tooltip("Seconds to fill the bar and kill the boss.")]
        [Min(1f)] public float timeLimit = 600f;

        [Header("Progress")]
        [Tooltip("Progress needed to open the boss portal in generated rooms.")]
        [Min(1f)] public float progressTarget = 150f;
        [Tooltip("Progress needed to open the boss portal on a map.")]
        [Min(1f)] public float mapProgressTarget = 300f;
        [Tooltip("Progress per kill by rank: Minor, Major, Elite, Miniboss, Boss.")]
        public float[] progressByRank = { 1f, 3f, 5f, 15f, 0f };

        [Header("Run space")]
        [Tooltip("Rooms: endless generated rooms. Maps: a map from the pool loads into the Dungeon.")]
        public RunSpaceMode mode = RunSpaceMode.Rooms;
        [Tooltip("Maps a run picks from in Maps mode.")]
        public List<MapSO> maps = new List<MapSO>();
        [Tooltip("How map runs are kept full of enemies.")]
        public WaveSettingsSO waves;

        [Header("Rooms")]
        [Tooltip("Generator settings for run rooms.")]
        public Combat.Encounters.EncounterRoomSettingsSO roomSettings;
        [Tooltip("Where the first room is built, relative to the run manager.")]
        public Vector3 roomOrigin = new Vector3(0f, 0f, 1000f);
        [Tooltip("Room enemy budget growth per tier above 1 (0.03 = +3%).")]
        [Min(0f)] public float budgetGrowthPerTier = 0.03f;
        [Tooltip("Room budget never goes above this many times the base budget.")]
        [Min(1f)] public float maxBudgetMultiplier = 3f;

        [Header("Warm-up")]
        [Tooltip("Most enemies alive at once. Bodies and effects for this many are made behind the loading screen.")]
        [Min(1)] public int maxEnemies = 100;

        [Header("Boss")]
        [Tooltip("Tier layer that makes a boss.")]
        public EnemyModifierSO bossTier;
        [Tooltip("Archetypes the boss is picked from.")]
        public List<EnemyArchetypeSO> bosses = new List<EnemyArchetypeSO>();
        [Tooltip("Look of the wall that closes a map's boss area.")]
        public Material bossWall;

        [Header("Death")]
        [Tooltip("Seconds lost on death before the boss.")]
        [Min(0f)] public float deathPenalty = 30f;
        [Tooltip("Seconds lost on death during the boss; the boss also heals to full.")]
        [Min(0f)] public float bossDeathPenalty = 60f;
        [Tooltip("Seconds the player stays down before respawning.")]
        [Min(0f)] public float respawnDelay = 1.5f;
        [Tooltip("Seconds of invulnerability after respawning.")]
        [Min(0f)] public float respawnInvulnerability = 2f;

        [Header("Clear rewards")]
        [Tooltip("Clear XP, as this many tier kills of a Minor enemy.")]
        [Min(0f)] public float clearXpKills = 60f;
        [Tooltip("Extra XP for clearing a new highest tier, as this many tier kills of a Minor enemy.")]
        [Min(0f)] public float newBestXpKills = 60f;
        [Tooltip("Extra clear XP for a run with no deaths (0.25 = +25%). Doesn't raise the new highest tier XP.")]
        [Min(0f)] public float deathlessXpBonus = 0.25f;
        [Tooltip("Drops in the reward chest.")]
        [Min(0)] public int rewardDrops = 5;
        [Tooltip("Extra drops for a run with no deaths.")]
        [Min(0)] public int deathlessExtraDrops = 1;
        [Tooltip("What the reward chest rolls from, at the run tier.")]
        public Combat.Loot.LootTableSO chestLoot;
        [Tooltip("Enemy drop table the Run Stone previews rarity odds from.")]
        public Combat.Loot.LootTableSO enemyLoot;
        [Tooltip("Chest Gold and rarity coins. Empty = the chest drops gear only.")]
        public Combat.Economy.EconomySettingsSO economy;

        // Clear XP to the player: Minor kills at the tier (with the player's kill share), more for a deathless run and a new highest tier.
        public ClearXpParts ClearXp(Combat.Progression.XpSettingsSO xp, int tier, int deaths, bool newBest)
        {
            if (xp == null) return default;
            float share = xp.player != null ? xp.player.killShare : 1f;
            float kill = xp.KillXp(EnemyRank.Minor, tier) * share;
            float clear = kill * clearXpKills;
            return new ClearXpParts
            {
                Clear = clear,
                Deathless = deaths == 0 ? clear * deathlessXpBonus : 0f,
                NewBest = newBest ? kill * newBestXpKills : 0f
            };
        }

        public bool UsesMaps => mode == RunSpaceMode.Maps;

        // A random pool map with a scene, or null.
        public MapSO PickMap()
        {
            var pool = maps.FindAll(m => m != null && m.HasScene);
            return pool.Count > 0 ? pool[Random.Range(0, pool.Count)] : null;
        }

        public int ChestDrops(int deaths) => rewardDrops + (deaths == 0 ? deathlessExtraDrops : 0);

        public int RoomBudget(int tier)
        {
            if (roomSettings == null) return 0;
            float m = Mathf.Min(maxBudgetMultiplier, 1f + budgetGrowthPerTier * (Mathf.Max(1, tier) - 1));
            return Mathf.RoundToInt(roomSettings.budget * m);
        }

        // A random boss as an archetype plus the boss tier; unset when there are none.
        public EnemySpawnDef PickBoss()
        {
            var pool = bosses.FindAll(b => b != null);
            if (pool.Count == 0) return default;
            var arch = pool[Random.Range(0, pool.Count)];
            return new EnemySpawnDef(null, arch, bossTier != null ? new List<EnemyModifierSO> { bossTier } : null);
        }

        // The squads of the map asked for, or of every pool map: which one a run gets isn't known yet
        private List<EnemySquadSO> WarmupMapSquads()
        {
            var list = new List<EnemySquadSO>();
            if (RunLaunch.HasMap) list.AddRange(RunLaunch.PendingMap.squads);
            else foreach (var map in maps) if (map != null) list.AddRange(map.squads);
            return list;
        }

        // On a map, what the wave settings send. In rooms, Max Enemies split over the squad pool by how often each member turns up, plus one of every boss.
        public void AddWarmup(WarmupPlan plan)
        {
            plan.AddLootTable(chestLoot);
            // A tool can ask for a map while the settings are on Rooms
            if (waves != null && (UsesMaps || RunLaunch.HasMap)) waves.AddWarmup(plan, waves.MapEntries(WarmupMapSquads()));
            else AddRoomWarmup(plan);

            var layers = bossTier != null ? new List<EnemyModifierSO> { bossTier } : null;
            foreach (var b in bosses)
                if (b != null) plan.AddEnemy(new EnemySpawnDef(null, b, layers), 1, corpses: false);
        }

        private void AddRoomWarmup(WarmupPlan plan)
        {
            plan.Expect(maxEnemies);
            // Same filter the room generator picks waves from
            var pool = roomSettings != null ? roomSettings.squadPool.FindAll(q => q != null && q.Cost > 0) : new List<EnemySquadSO>();
            // Maps mode without wave settings: the map squads join the split
            if (UsesMaps)
                foreach (var map in maps)
                    if (map != null)
                        foreach (var q in map.squads)
                            if (q != null && q.Cost > 0 && !pool.Contains(q)) pool.Add(q);
            foreach (var squad in pool)
            {
                float perEnemy = (float)maxEnemies / (pool.Count * squad.TotalCount);
                foreach (var m in squad.members)
                    if (m.IsSet) plan.AddEnemy(m.Def, Mathf.CeilToInt(perEnemy * Mathf.Max(1, m.count)));
            }
        }

        public float ProgressFor(EnemyRank rank)
        {
            if (progressByRank == null || progressByRank.Length == 0) return 0f;
            return progressByRank[Mathf.Clamp((int)rank, 0, progressByRank.Length - 1)];
        }
    }
}
