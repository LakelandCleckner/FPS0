using System.Collections.Generic;
using UnityEngine;
using Combat.AI;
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

            public int Size => squad != null && weight > 0f ? squad.TotalCount : 0;
        }

        // Spare bodies made on top of each squad's expected share, for when the luck runs one way
        private const float WarmupMargin = 1.5f;

        [Header("What comes")]
        [Tooltip("Squads that can come. The one picked waits until there is room for all of it.")]
        public List<SquadEntry> squads = new List<SquadEntry>();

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
        [Tooltip("Every squad knows where the player is from the moment it spawns. Off: they have to see or hear the player.")]
        public bool huntPlayer = true;
        [Tooltip("Seconds between position updates to enemies that can't see the player.")]
        [Min(0.1f)] public float huntInterval = 1f;
        [Tooltip("Seconds after a respawn before squads come again.")]
        [Min(0f)] public float respawnGrace = 3f;

        [Header("Gunners")]
        [Tooltip("Gunners that may shoot at the player at once. 0 = no limit.")]
        [Min(0)] public int gunnersShooting = 6;
        [Tooltip("With the limit reached, seconds a gunner may shoot before another gets its turn.")]
        [Min(0.5f)] public float gunnerTurn = 4f;
        [Tooltip("Width of the area around the player that gunners fight from (m).")]
        [Min(10f)] public float gunnerArea = 30f;
        [Tooltip("The area follows once the player is this far from its middle (m).")]
        [Min(1f)] public float gunnerAreaFollow = 8f;

        public int AliveTarget(int tier)
            => Mathf.Min(maxAlive, Mathf.RoundToInt(aliveAtTierOne * (1f + aliveGrowthPerTier * (Mathf.Max(1, tier) - 1))));

        // A squad by weight, out of those no bigger than this; null when none fits.
        public EnemySquadSO Pick(int maxSize)
        {
            float total = 0f;
            foreach (var e in squads) if (e.Size > 0 && e.Size <= maxSize) total += e.weight;
            float roll = Random.value * total;
            EnemySquadSO last = null;
            foreach (var e in squads)
            {
                if (e.Size == 0 || e.Size > maxSize) continue;
                last = e.squad;
                roll -= e.weight;
                if (roll < 0f) break;
            }
            return last;
        }

        // Bodies and effects for a full map.
        public void AddWarmup(WarmupPlan plan)
        {
            plan.Expect(maxAlive);
            float total = 0f;
            foreach (var e in squads) total += e.weight * e.Size;
            if (total <= 0f) return;
            foreach (var e in squads)
            {
                if (e.Size == 0) continue;
                float squadsAlive = maxAlive * e.weight / total * WarmupMargin;
                foreach (var m in e.squad.members)
                    if (m.IsSet) plan.AddEnemy(m.Def, Mathf.Min(maxAlive, Mathf.CeilToInt(squadsAlive * Mathf.Max(1, m.count))));
            }
        }

        private void OnValidate()
        {
            maxDistance = Mathf.Max(maxDistance, minDistance + 1f);
            nearDistance = Mathf.Max(nearDistance, maxDistance);
        }
    }
}
