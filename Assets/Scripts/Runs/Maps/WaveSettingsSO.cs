using UnityEngine;
using Combat.AI;
using Combat.Loading;

namespace Combat.Runs
{
    // How a map run is kept full of enemies: what comes, how many, and from how far.
    [CreateAssetMenu(fileName = "WaveSettings", menuName = "Combat/Runs/Wave Settings")]
    public class WaveSettingsSO : ScriptableObject
    {
        [Header("What comes")]
        [Tooltip("Squad sent in whenever there is room for all of it.")]
        public EnemySquadSO squad;

        [Header("Alive")]
        [Tooltip("Enemies alive at once at tier 1.")]
        [Min(1)] public int aliveAtTierOne = 50;
        [Tooltip("Growth per tier above 1 (0.03 = +3%).")]
        [Min(0f)] public float aliveGrowthPerTier = 0.03f;
        [Tooltip("Never more alive than this at any tier.")]
        [Min(1)] public int maxAlive = 75;
        [Tooltip("Seconds between one squad and the next.")]
        [Min(0f)] public float squadInterval = 0.5f;

        [Header("Where")]
        [Tooltip("Squads never appear closer to the player than this (m).")]
        [Min(0f)] public float minDistance = 25f;
        [Tooltip("Squads never appear farther from the player than this (m).")]
        [Min(1f)] public float maxDistance = 70f;
        [Tooltip("Seconds before the same spot is used again.")]
        [Min(0f)] public float spotCooldown = 6f;

        [Header("Behaviour")]
        [Tooltip("Every squad knows where the player is from the moment it spawns. Off: they have to see or hear the player.")]
        public bool huntPlayer = true;
        [Tooltip("Seconds between position updates to enemies that can't see the player.")]
        [Min(0.1f)] public float huntInterval = 1f;
        [Tooltip("Seconds after a respawn before squads come again.")]
        [Min(0f)] public float respawnGrace = 3f;

        public int AliveTarget(int tier)
            => Mathf.Min(maxAlive, Mathf.RoundToInt(aliveAtTierOne * (1f + aliveGrowthPerTier * (Mathf.Max(1, tier) - 1))));

        // Bodies and effects for a full map.
        public void AddWarmup(WarmupPlan plan)
        {
            plan.Expect(maxAlive);
            if (squad == null || squad.TotalCount == 0) return;
            float perEnemy = (float)maxAlive / squad.TotalCount;
            foreach (var m in squad.members)
                if (m.IsSet) plan.AddEnemy(m.Def, Mathf.CeilToInt(perEnemy * Mathf.Max(1, m.count)));
        }

        private void OnValidate()
        {
            maxDistance = Mathf.Max(maxDistance, minDistance + 1f);
        }
    }
}
