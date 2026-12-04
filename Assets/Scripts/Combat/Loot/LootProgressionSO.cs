using System;
using UnityEngine;
using Combat.Perks;

namespace Combat.Loot
{
    // Rarity gates by tier: each rarity unlocks at a tier and reaches its table weight at a later one.
    [CreateAssetMenu(fileName = "LootProgression", menuName = "Combat/Loot/Loot Progression")]
    public class LootProgressionSO : ScriptableObject
    {
        [Serializable]
        public struct Gate
        {
            [Tooltip("First tier this rarity can drop at.")]
            [Min(1)] public int unlock;
            [Tooltip("Tier it reaches the table's full weight.")]
            [Min(1)] public int full;
        }

        [Tooltip("Common, Uncommon, Rare, Legendary, Mythic.")]
        public Gate[] gates = DefaultGates();

        [Header("Common fade")]
        [Tooltip("Commons keep full weight up to this tier.")]
        [Min(1)] public int commonFadeStart = 30;
        [Tooltip("No Commons from this tier.")]
        [Min(1)] public int commonFadeEnd = 50;

        public const int RarityCount = 5;

        public static Gate[] DefaultGates() => new[]
        {
            new Gate { unlock = 1, full = 1 },
            new Gate { unlock = 5, full = 10 },
            new Gate { unlock = 12, full = 20 },
            new Gate { unlock = 22, full = 35 },
            new Gate { unlock = 35, full = 50 },
        };

        // Multiplier on a rarity's table weight at a tier: 0 before it unlocks, rising to 1 at full weight.
        public float Factor(Rarity r, int tier)
        {
            int i = (int)r;
            if (gates == null || i >= gates.Length) return 1f;
            var g = gates[i];
            float f;
            if (tier < g.unlock) f = 0f;
            else if (tier >= g.full) f = 1f;
            else f = (tier - g.unlock + 1f) / (Mathf.Max(g.full, g.unlock) - g.unlock + 1f);
            if (r == Rarity.Common && tier > commonFadeStart)
                f *= commonFadeEnd > commonFadeStart ? Mathf.Clamp01((float)(commonFadeEnd - tier) / (commonFadeEnd - commonFadeStart)) : 0f;
            return f;
        }

        public bool Unlocked(Rarity r, int tier)
        {
            int i = (int)r;
            return gates == null || i >= gates.Length || tier >= gates[i].unlock;
        }

        // Best rarity unlocked at the tier, at or below the cap.
        public Rarity HighestUnlocked(int tier, Rarity cap = Rarity.Mythic)
        {
            for (int i = (int)cap; i > 0; i--)
                if (Unlocked((Rarity)i, tier)) return (Rarity)i;
            return Rarity.Common;
        }

        // Gated weights for a table, Common to Mythic.
        public void Weights(RarityWeights w, int tier, float[] into)
        {
            into[0] = w.common * Factor(Rarity.Common, tier);
            into[1] = w.uncommon * Factor(Rarity.Uncommon, tier);
            into[2] = w.rare * Factor(Rarity.Rare, tier);
            into[3] = w.legendary * Factor(Rarity.Legendary, tier);
            into[4] = w.mythic * Factor(Rarity.Mythic, tier);
        }

        // Drop odds per rarity (0 to 1) after gating; the fallback rarity gets 1 when every weight is gated out.
        public void Odds(RarityWeights w, int tier, float[] into)
        {
            Weights(w, tier, into);
            float total = 0f;
            for (int i = 0; i < RarityCount; i++) total += into[i];
            if (total <= 0f)
            {
                for (int i = 0; i < RarityCount; i++) into[i] = 0f;
                into[(int)HighestUnlocked(tier)] = 1f;
                return;
            }
            for (int i = 0; i < RarityCount; i++) into[i] /= total;
        }

        // A gated roll; the highest unlocked rarity when every weight is gated out.
        public Rarity Roll(RarityWeights w, int tier)
        {
            var weights = new float[RarityCount];
            Weights(w, tier, weights);
            float total = 0f;
            for (int i = 0; i < RarityCount; i++) total += weights[i];
            if (total <= 0f) return HighestUnlocked(tier);
            float roll = UnityEngine.Random.value * total;
            for (int i = 0; i < RarityCount; i++)
            {
                if (weights[i] <= 0f) continue;
                if ((roll -= weights[i]) < 0f) return (Rarity)i;
            }
            for (int i = RarityCount - 1; i >= 0; i--) if (weights[i] > 0f) return (Rarity)i;
            return Rarity.Common;
        }

        private void OnValidate()
        {
            if (gates == null || gates.Length != RarityCount) Array.Resize(ref gates, RarityCount);
            for (int i = 0; i < gates.Length; i++)
            {
                if (gates[i].unlock < 1) gates[i].unlock = 1;
                if (gates[i].full < gates[i].unlock) gates[i].full = gates[i].unlock;
            }
            if (commonFadeEnd < commonFadeStart) commonFadeEnd = commonFadeStart;
        }
    }
}
