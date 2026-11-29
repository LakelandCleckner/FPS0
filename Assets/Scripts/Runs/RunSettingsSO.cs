using UnityEngine;
using Combat.Enemies;

namespace Combat.Runs
{
    // Timer, progress, death penalties and clear rewards for a run.
    [CreateAssetMenu(fileName = "RunSettings", menuName = "Combat/Runs/Run Settings")]
    public class RunSettingsSO : ScriptableObject
    {
        [Header("Timer")]
        [Tooltip("Seconds to fill the bar and kill the boss.")]
        [Min(1f)] public float timeLimit = 600f;

        [Header("Progress")]
        [Tooltip("Progress needed to open the boss portal.")]
        [Min(1f)] public float progressTarget = 150f;
        [Tooltip("Progress per kill by rank: Minor, Major, Elite, Miniboss, Boss.")]
        public float[] progressByRank = { 1f, 3f, 5f, 15f, 0f };

        [Header("Death")]
        [Tooltip("Seconds lost on death before the boss.")]
        [Min(0f)] public float deathPenalty = 30f;
        [Tooltip("Seconds lost on death during the boss; the boss also heals to full.")]
        [Min(0f)] public float bossDeathPenalty = 60f;

        [Header("Clear rewards")]
        [Tooltip("Clear XP, as this many tier kills of a Minor enemy.")]
        [Min(0f)] public float clearXpKills = 30f;
        [Tooltip("Extra clear XP for a run with no deaths (0.25 = +25%).")]
        [Min(0f)] public float deathlessXpBonus = 0.25f;
        [Tooltip("Drops in the reward chest.")]
        [Min(0)] public int rewardDrops = 3;
        [Tooltip("Extra drops for a run with no deaths.")]
        [Min(0)] public int deathlessExtraDrops = 1;

        public float ProgressFor(EnemyRank rank)
        {
            if (progressByRank == null || progressByRank.Length == 0) return 0f;
            return progressByRank[Mathf.Clamp((int)rank, 0, progressByRank.Length - 1)];
        }
    }
}
