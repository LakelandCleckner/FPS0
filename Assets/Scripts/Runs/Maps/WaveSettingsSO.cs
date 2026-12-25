using System.Collections.Generic;
using UnityEngine;
using Combat.AI;
using Combat.Enemies;
using Combat.Loading;

namespace Combat.Runs
{
    // How a map run is kept full of enemies: what comes, how many, and from how far.
    [CreateAssetMenu(fileName = "WaveSettings", menuName = "Combat/Runs/Wave Settings")]
    public class WaveSettingsSO : ScriptableObject
    {
        [System.Serializable]
        public class SquadEntry
        {
            public EnemySquadSO squad;
            [Tooltip("How often it comes, against the other squads' weights. 0 = never.")]
            [Min(0f)] public float weight = 10f;

            [Tooltip("First tier it comes at.")]
            [Min(1)] public int fromTier = 1;
            [Tooltip("Last tier it comes at. 0 = no end.")]
            [Min(0)] public int toTier;
            [Tooltip("Its members can roll a higher rank. Off for squads with their ranks already set.")]
            public bool rollRanks;

            public int Size => squad != null && weight > 0f ? squad.TotalCount : 0;
            public bool ComesAt(int tier) => Size > 0 && tier >= fromTier && (toTier <= 0 || tier <= toTier);
        }

        [System.Serializable]
        public class RankRoll
        {
            [Tooltip("Tier layer that gives the rank.")]
            public EnemyModifierSO layer;
            [Tooltip("Chance per enemy at tier 1 (0.1 = 10%).")]
            [Range(0f, 1f)] public float atTierOne;
            [Tooltip("Chance per enemy from the full rank tier on.")]
            [Range(0f, 1f)] public float atFullTier;
        }

        // Spare bodies made on top of each squad's expected share, for when the luck runs one way
        private const float WarmupMargin = 1.5f;

        [Header("What comes")]
        [Tooltip("Squads that can come. The one picked waits until there is room for all of it.")]
        public List<SquadEntry> squads = new List<SquadEntry>();

        [Tooltip("Weight of each squad a map adds to the mix.")]
        [Min(0f)] public float mapSquadWeight = 10f;

        [Header("Ranks")]
        [Tooltip("Chances for a member to come as a higher rank. One roll per enemy, so the chances add up.")]
        public List<RankRoll> rankRolls = new List<RankRoll>();
        [Tooltip("Tier where the rank chances stop growing.")]
        [Min(2)] public int fullRankTier = 30;

        [Header("Alive")]
        [Tooltip("Enemies alive near the player at tier 1.")]
        [Min(1)] public int aliveAtTierOne = 50;
        [Tooltip("Growth per tier above 1 (0.03 = +3%).")]
        [Min(0f)] public float aliveGrowthPerTier = 0.03f;
        [Tooltip("Never more alive than this at any tier, near and far together.")]
        [Min(1)] public int maxAlive = 75;
        [Tooltip("Enemies farther from the player than this keep chasing but leave room for new squads (m).")]
        [Min(1f)] public float nearDistance = 90f;
        [Tooltip("Seconds between one squad and the next.")]
        [Min(0f)] public float squadInterval = 0.5f;

        [Header("Where")]
        [Tooltip("Squads never appear closer to the player than this (m).")]
        [Min(0f)] public float minDistance = 25f;
        [Tooltip("Squads never appear farther from the player than this (m).")]
        [Min(1f)] public float maxDistance = 70f;
        [Tooltip("Seconds before the same spot is used again.")]
        [Min(0f)] public float spotCooldown = 6f;

        [Header("Entries and doors")]
        [Tooltip("Chance a squad climbs, drops in or comes through a door instead of using a spawn point, when both are free. 0-1.")]
        [Range(0f, 1f)] public float entryChance = 0.4f;
        [Tooltip("Seconds between enemies at a climb or drop-in entry. Doors have their own.")]
        [Min(0.1f)] public float entryInterval = 1f;

        [Header("Behaviour")]
        [Tooltip("Every squad knows roughly where the player is from the moment it spawns. Off: they have to see or hear the player.")]
        public bool huntPlayer = true;
        [Tooltip("Seconds between hints to enemies that can't see the player. Each takes a new one only every few seconds.")]
        [Min(0.1f)] public float huntInterval = 1f;
        [Tooltip("Seconds after a respawn before squads come again.")]
        [Min(0f)] public float respawnGrace = 3f;

        [Header("Gunners")]
        [Tooltip("Gunners that may shoot at the player at once. 0 = no limit.")]
        [Min(0)] public int gunnersShooting = 6;
        [Tooltip("With the limit reached, seconds a gunner may shoot before another gets its turn.")]
        [Min(0.5f)] public float gunnerTurn = 4f;
        [Tooltip("Width of the area around the player that gunners fight from (m).")]
        [Min(10f)] public float gunnerArea = 60f;
        [Tooltip("The area follows once the player is this far from its middle (m).")]
        [Min(1f)] public float gunnerAreaFollow = 8f;

        public int AliveTarget(int tier)
            => Mathf.Min(maxAlive, Mathf.RoundToInt(aliveAtTierOne * (1f + aliveGrowthPerTier * (Mathf.Max(1, tier) - 1))));

        // The map's own squads as part of the mix.
        public List<SquadEntry> MapEntries(IEnumerable<EnemySquadSO> mapSquads)
        {
            var list = new List<SquadEntry>();
            if (mapSquads == null) return list;
            foreach (var s in mapSquads)
                if (s != null && !list.Exists(e => e.squad == s)) list.Add(new SquadEntry { squad = s, weight = mapSquadWeight });
            return list;
        }

        // A squad for this tier by weight, out of those no bigger than this; null when none fits. Extra = the map's own.
        public SquadEntry Pick(int tier, int maxSize, List<SquadEntry> extra)
        {
            float total = 0f;
            foreach (var e in Mix(extra)) if (e.ComesAt(tier) && e.Size <= maxSize) total += e.weight;
            float roll = Random.value * total;
            SquadEntry last = null;
            foreach (var e in Mix(extra))
            {
                if (!e.ComesAt(tier) || e.Size > maxSize) continue;
                last = e;
                roll -= e.weight;
                if (roll < 0f) break;
            }
            return last;
        }

        public IEnumerable<SquadEntry> Mix(List<SquadEntry> extra)
        {
            foreach (var e in squads) yield return e;
            if (extra != null) foreach (var e in extra) yield return e;
        }

        public float RankChance(RankRoll r, int tier)
            => Mathf.Lerp(r.atTierOne, r.atFullTier, (Mathf.Max(1, tier) - 1f) / Mathf.Max(1, fullRankTier - 1));

        // The enemy as it is, or with a rank layer on top.
        public EnemySpawnDef RollRank(EnemySpawnDef def, int tier)
        {
            float roll = Random.value;
            foreach (var r in rankRolls)
            {
                if (r.layer == null) continue;
                roll -= RankChance(r, tier);
                if (roll < 0f) return WithLayer(def, r.layer);
            }
            return def;
        }

        private static EnemySpawnDef WithLayer(EnemySpawnDef def, EnemyModifierSO layer)
        {
            var layers = def.modifiers != null ? new List<EnemyModifierSO>(def.modifiers) : new List<EnemyModifierSO>();
            layers.Add(layer);
            return new EnemySpawnDef(def.preset, def.archetype, layers);
        }

        // Bodies and effects for a full map. Covers every tier's squads, since the next run here can be at another tier.
        public void AddWarmup(WarmupPlan plan, List<SquadEntry> extra)
        {
            plan.Expect(maxAlive);
            float total = 0f;
            foreach (var e in Mix(extra)) total += e.weight * e.Size;
            if (total <= 0f) return;
            foreach (var e in Mix(extra))
            {
                if (e.Size == 0) continue;
                float squadsAlive = maxAlive * e.weight / total * WarmupMargin;
                foreach (var m in e.squad.members)
                {
                    if (!m.IsSet) continue;
                    plan.AddEnemy(m.Def, Mathf.Min(maxAlive, Mathf.CeilToInt(squadsAlive * Mathf.Max(1, m.count))));
                    if (!e.rollRanks) continue;
                    // Ranks share the body; one each covers what their layer adds
                    foreach (var r in rankRolls)
                        if (r.layer != null) plan.AddEnemy(WithLayer(m.Def, r.layer), 1);
                }
            }
        }

        private void OnValidate()
        {
            maxDistance = Mathf.Max(maxDistance, minDistance + 1f);
            nearDistance = Mathf.Max(nearDistance, maxDistance);
        }
    }
}
