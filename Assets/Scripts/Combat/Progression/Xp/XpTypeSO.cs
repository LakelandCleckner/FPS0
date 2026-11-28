using UnityEngine;
using Combat.Stats;

namespace Combat.Progression
{
    // One kind of XP (player, item, mastery...) and its level curve.
    // XP for the next level = baseXp x (1 + growth)^(level - 1) x (1 + ramp x (level - 1)).
    [CreateAssetMenu(fileName = "XpType", menuName = "Combat/Progression/XP Type")]
    public class XpTypeSO : ScriptableObject
    {
        public string id = "";
        public string displayName = "";

        [Header("Curve")]
        [Tooltip("XP for level 1 to 2.")]
        [Min(1f)] public float baseXp = 100f;
        [Tooltip("Growth per level; match kill XP's tier growth to keep kills per level flat.")]
        [Min(0f)] public float growth = 0.08f;
        [Tooltip("Extra per level on top of growth; higher makes each level take more kills than the last.")]
        [Min(0f)] public float ramp = 0f;
        [Tooltip("Highest level. 0 = no cap.")]
        [Min(0)] public int maxLevel = 0;

        [Header("Gain")]
        [Tooltip("Share of kill XP this type receives.")]
        [Min(0f)] public float killShare = 1f;
        [Tooltip("Optional Pool stat on the player that adds a percent to XP gained (0.1 = +10%).")]
        public StatDefinitionSO bonusStat;

        public string DisplayName => string.IsNullOrWhiteSpace(displayName) ? name : displayName;

        public float Needed(int level)
        {
            level = Mathf.Max(1, level);
            return baseXp * Mathf.Pow(1f + growth, level - 1) * (1f + ramp * (level - 1));
        }

        public bool IsCapped(int level) => maxLevel > 0 && level >= maxLevel;

        // Adds XP to a level and XP pair; returns levels gained. XP stops at the cap.
        public int Add(ref int level, ref float xp, float amount)
        {
            if (amount <= 0f || IsCapped(level)) return 0;
            xp += amount;
            int gained = 0;
            while (!IsCapped(level) && xp >= Needed(level))
            {
                xp -= Needed(level);
                level++;
                gained++;
            }
            if (IsCapped(level)) xp = 0f;
            return gained;
        }
    }
}
