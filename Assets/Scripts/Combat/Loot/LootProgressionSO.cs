using System;
using UnityEngine;
using Combat.Perks;

namespace Combat.Loot
{
    // Per-rarity multipliers a table puts on the rarity bands (1 = the band as authored).
    [Serializable]
    public struct RarityScale
    {
        [Min(0f)] public float common;
        [Min(0f)] public float uncommon;
        [Min(0f)] public float rare;
        [Min(0f)] public float legendary;
        [Min(0f)] public float mythic;

        public static RarityScale One => new RarityScale { common = 1f, uncommon = 1f, rare = 1f, legendary = 1f, mythic = 1f };

        public float this[int i]
        {
            get
            {
                switch (i)
                {
                    case 0: return common;
                    case 1: return uncommon;
                    case 2: return rare;
                    case 3: return legendary;
                    default: return mythic;
                }
            }
        }
    }

    // Rarity bands by tier: each rarity unlocks, rises to its peak, holds, then fades out, so each is the most common for a stretch of tiers.
    [CreateAssetMenu(fileName = "LootProgression", menuName = "Combat/Loot/Loot Progression")]
    public class LootProgressionSO : ScriptableObject
    {
        [Serializable]
        public struct Band
        {
            [Tooltip("First tier this rarity can drop at.")]
            [Min(1)] public int unlock;
            [Tooltip("Tier it reaches its peak weight.")]
            [Min(1)] public int peakFrom;
            [Tooltip("Last tier at its peak weight.")]
            [Min(1)] public int peakTo;
            [Tooltip("Tier its weight reaches 0 after the peak. 0 = it stays at its peak.")]
            [Min(0)] public int goneBy;
            [Tooltip("Weight at its peak, against the other rarities' weights.")]
            [Min(0f)] public float peakWeight;
        }

        [Tooltip("Common, Uncommon, Rare, Legendary, Mythic.")]
        public Band[] bands = DefaultBands();

        public const int RarityCount = 5;

        public static Band[] DefaultBands() => new[]
        {
            new Band { unlock = 1, peakFrom = 1, peakTo = 6, goneBy = 30, peakWeight = 100f },
            new Band { unlock = 4, peakFrom = 10, peakTo = 16, goneBy = 38, peakWeight = 100f },
            new Band { unlock = 10, peakFrom = 20, peakTo = 26, goneBy = 46, peakWeight = 100f },
            new Band { unlock = 18, peakFrom = 32, peakTo = 32, goneBy = 0, peakWeight = 100f },
            new Band { unlock = 30, peakFrom = 50, peakTo = 50, goneBy = 0, peakWeight = 25f },
        };

        // A rarity's band weight at a tier: rising from its unlock, flat across the peak, falling to 0 at gone by.
        public float Weight(Rarity r, int tier)
        {
            int i = (int)r;
            if (bands == null || i >= bands.Length) return 0f;
            var b = bands[i];
            if (tier < b.unlock) return 0f;
            if (tier < b.peakFrom) return b.peakWeight * (tier - b.unlock + 1f) / (b.peakFrom - b.unlock + 1f);
            if (b.goneBy <= 0 || tier <= b.peakTo) return b.peakWeight;
            if (tier >= b.goneBy) return 0f;
            return b.peakWeight * (b.goneBy - tier) / (float)(b.goneBy - b.peakTo);
        }

        public bool Unlocked(Rarity r, int tier)
        {
            int i = (int)r;
            return bands == null || i >= bands.Length || tier >= bands[i].unlock;
        }

        // Best rarity unlocked at the tier, at or below the cap.
        public Rarity HighestUnlocked(int tier, Rarity cap = Rarity.Mythic)
        {
            for (int i = (int)cap; i > 0; i--)
                if (Unlocked((Rarity)i, tier)) return (Rarity)i;
            return Rarity.Common;
        }

        // Band weights times a table's multipliers, Common to Mythic; the best rarity that can drop gets the top boost.
        public void Weights(RarityScale scale, int tier, float[] into, float topBoost = 1f)
        {
            for (int i = 0; i < RarityCount; i++) into[i] = Weight((Rarity)i, tier) * scale[i];
            for (int i = RarityCount - 1; i >= 0; i--)
                if (into[i] > 0f) { into[i] *= Mathf.Max(0f, topBoost); break; }
        }

        // Drop odds per rarity (0 to 1); the fallback rarity gets 1 when every weight is 0.
        public void Odds(RarityScale scale, int tier, float[] into, float topBoost = 1f)
        {
            Weights(scale, tier, into, topBoost);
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

        // A weighted roll; the highest unlocked rarity when every weight is 0.
        public Rarity Roll(RarityScale scale, int tier, float topBoost = 1f)
        {
            var weights = new float[RarityCount];
            Weights(scale, tier, weights, topBoost);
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
            if (bands == null || bands.Length != RarityCount) Array.Resize(ref bands, RarityCount);
            for (int i = 0; i < bands.Length; i++) bands[i] = Clean(bands[i]);
        }

        // Keeps a band in order: unlock, peak from, peak to, gone by.
        public static Band Clean(Band b)
        {
            b.unlock = Mathf.Max(1, b.unlock);
            b.peakFrom = Mathf.Max(b.unlock, b.peakFrom);
            b.peakTo = Mathf.Max(b.peakFrom, b.peakTo);
            if (b.goneBy > 0) b.goneBy = Mathf.Max(b.peakTo + 1, b.goneBy);
            b.peakWeight = Mathf.Max(0f, b.peakWeight);
            return b;
        }
    }
}
