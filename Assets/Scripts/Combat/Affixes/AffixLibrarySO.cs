using System;
using System.Collections.Generic;
using UnityEngine;
using Combat.Armor;
using Combat.Perks;
using Combat.Weapons;

namespace Combat.Affixes
{
    // Every affix that can roll, and how many roll and how often they're greater.
    [CreateAssetMenu(fileName = "AffixLibrary", menuName = "Combat/Affixes/Affix Library")]
    public class AffixLibrarySO : ScriptableObject
    {
        public List<AffixSO> affixes = new List<AffixSO>();

        [Header("Rolls")]
        [Tooltip("Stat affixes per item at Common, Uncommon, Rare, Legendary, Mythic.")]
        public int[] countByRarity = { 2, 2, 2, 2, 2 };
        [Tooltip("Damage affixes per item at Common, Uncommon, Rare, Legendary, Mythic.")]
        public int[] damageCountByRarity = { 2, 3, 4, 5, 6 };
        [Tooltip("Element affixes per item at Common, Uncommon, Rare, Legendary, Mythic. Only elemental armor can roll them.")]
        public int[] elementCountByRarity = { 0, 0, 0, 1, 1 };
        [Tooltip("Defense affixes per item at Common, Uncommon, Rare, Legendary, Mythic. Only armor rolls them.")]
        public int[] defenseCountByRarity = { 1, 1, 2, 2, 3 };
        [Tooltip("Item level affixes at max item level are this many times their level 1 value, rising evenly.")]
        [Min(1f)] public float levelRampAtMax = 10f;
        [Tooltip("Chance each rolled affix is greater.")]
        [Range(0f, 1f)] public float greaterChance = 0.05f;
        [Min(1f)] public float greaterMultiplier = 1.5f;

        private static readonly List<AffixSO> pool = new List<AffixSO>();
        private static readonly List<AffixRoll> sorted = new List<AffixRoll>();
        private static readonly AffixGroup[] Order = { AffixGroup.Stat, AffixGroup.Defense, AffixGroup.Damage, AffixGroup.Element };

        // The groups in the order they roll and list.
        public static IReadOnlyList<AffixGroup> RollOrder => Order;

        public int CountFor(AffixGroup group, Rarity rarity)
        {
            var counts = group == AffixGroup.Damage ? damageCountByRarity
                       : group == AffixGroup.Element ? elementCountByRarity
                       : group == AffixGroup.Defense ? defenseCountByRarity
                       : countByRarity;
            if (counts == null || counts.Length == 0) return 0;
            return Mathf.Max(0, counts[Mathf.Clamp((int)rarity, 0, counts.Length - 1)]);
        }

        public void Roll(WeaponSO weapon, Rarity rarity, List<AffixRoll> into) => Roll(a => a.CanRollOn(weapon), rarity, into);
        public void Roll(ArmorSO armor, Rarity rarity, List<AffixRoll> into) => Roll(a => a.CanRollOn(armor), rarity, into);

        public void Raise(WeaponSO weapon, Rarity rarity, List<AffixRoll> into) => Raise(a => a.CanRollOn(weapon), rarity, into);
        public void Raise(ArmorSO armor, Rarity rarity, List<AffixRoll> into) => Raise(a => a.CanRollOn(armor), rarity, into);

        // Stat, defense, damage, then element affixes, each group filling its own slots.
        private void Roll(Predicate<AffixSO> eligible, Rarity rarity, List<AffixRoll> into)
        {
            into.Clear();
            foreach (var g in Order) RollGroup(g, eligible, rarity, into);
        }

        // Keeps every roll and fills the extra slots of a higher rarity, then puts the groups back in roll order.
        private void Raise(Predicate<AffixSO> eligible, Rarity rarity, List<AffixRoll> into)
        {
            foreach (var g in Order) RollGroup(g, eligible, rarity, into);
            sorted.Clear();
            foreach (var g in Order)
                foreach (var r in into) if (r != null && r.affix != null && r.affix.group == g) sorted.Add(r);
            foreach (var r in into) if (!sorted.Contains(r)) sorted.Add(r);
            into.Clear();
            into.AddRange(sorted);
            sorted.Clear();
        }

        public int OpenSlots(WeaponSO weapon, Rarity rarity, IReadOnlyList<AffixRoll> have, AffixGroup group) => OpenSlots(group, a => a.CanRollOn(weapon), rarity, have);
        public int OpenSlots(ArmorSO armor, Rarity rarity, IReadOnlyList<AffixRoll> have, AffixGroup group) => OpenSlots(group, a => a.CanRollOn(armor), rarity, have);

        // How many new affixes the group would roll at this rarity on top of the ones it has.
        private int OpenSlots(AffixGroup group, Predicate<AffixSO> eligible, Rarity rarity, IReadOnlyList<AffixRoll> have)
        {
            int count = FillPool(group, eligible, have);
            int open = Mathf.Clamp(CountFor(group, rarity) - count, 0, pool.Count);
            pool.Clear();
            return open;
        }

        // The group's eligible affixes not already on the item go in the pool; returns how many of the group it has.
        private int FillPool(AffixGroup group, Predicate<AffixSO> eligible, IReadOnlyList<AffixRoll> have)
        {
            pool.Clear();
            int count = 0;
            foreach (var r in have) if (r != null && r.affix != null && r.affix.group == group) count++;
            foreach (var a in affixes)
                if (a != null && a.group == group && a.weight > 0f && eligible(a) && !pool.Contains(a) && !Has(have, a)) pool.Add(a);
            return count;
        }

        // Weighted picks from the group's eligible affixes up to its count, skipping ones already on the item; each rolls for greater.
        private void RollGroup(AffixGroup group, Predicate<AffixSO> eligible, Rarity rarity, List<AffixRoll> into)
        {
            int count = CountFor(group, rarity) - FillPool(group, eligible, into);
            for (int n = 0; n < count && pool.Count > 0; n++)
            {
                float total = 0f;
                foreach (var a in pool) total += a.weight;
                float r = UnityEngine.Random.value * total;
                int pick = pool.Count - 1;
                for (int i = 0; i < pool.Count; i++)
                {
                    r -= pool[i].weight;
                    if (r < 0f) { pick = i; break; }
                }
                into.Add(new AffixRoll(pool[pick], UnityEngine.Random.value < greaterChance));
                pool.RemoveAt(pick);
            }
            pool.Clear();
        }

        private static bool Has(IReadOnlyList<AffixRoll> rolls, AffixSO affix)
        {
            foreach (var r in rolls) if (r != null && r.affix == affix) return true;
            return false;
        }
    }
}
