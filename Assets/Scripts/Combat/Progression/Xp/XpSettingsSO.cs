using UnityEngine;
using Combat.Enemies;

namespace Combat.Progression
{
    // Kill XP, the tier gap rule for item XP, and what a player level gives.
    [CreateAssetMenu(fileName = "XpSettings", menuName = "Combat/Progression/XP Settings")]
    public class XpSettingsSO : ScriptableObject
    {
        [Header("Types")]
        public XpTypeSO player;
        public XpTypeSO item;
        public XpTypeSO mastery;

        [Header("Kill XP")]
        [Tooltip("XP for a Minor enemy at tier 1.")]
        [Min(0f)] public float baseKillXp = 10f;
        [Tooltip("Multiplier per rank: Minor, Major, Elite, Miniboss, Boss.")]
        public float[] rankMultipliers = { 1f, 2.5f, 3f, 8f, 20f };
        [Tooltip("Kill XP growth per tier.")]
        [Min(0f)] public float tierGrowth = 0.08f;

        [Header("Item XP")]
        [Tooltip("Bonus per tier the dungeon is above the item.")]
        [Min(0f)] public float gapBonusPerTier = 0.25f;
        [Tooltip("Factor when the item is above the tier.")]
        [Range(0f, 1f)] public float aboveTierFactor = 0.1f;

        [Header("Player levels")]
        [Min(0)] public int attributePointsPerLevel = 5;
        [Min(0)] public int talentPointsPerLevel = 1;
        [Tooltip("Levels up to here give attribute and talent points; later levels give non-combat points.")]
        [Min(1)] public int softCap = 100;

        public float RankMultiplier(EnemyRank rank)
        {
            if (rankMultipliers == null || rankMultipliers.Length == 0) return 1f;
            return rankMultipliers[Mathf.Clamp((int)rank, 0, rankMultipliers.Length - 1)];
        }

        public float KillXp(EnemyRank rank, int tier) => baseKillXp * RankMultiplier(rank) * Mathf.Pow(1f + tierGrowth, Mathf.Max(1, tier) - 1);

        public float GapFactor(int itemLevel, int tier)
        {
            int gap = tier - itemLevel;
            return gap >= 0 ? 1f + gapBonusPerTier * gap : aboveTierFactor;
        }
    }
}
