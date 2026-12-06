using System;
using System.Collections.Generic;
using UnityEngine;
using Combat.Affixes;
using Combat.Perks;
using Combat.Progression;

namespace Combat.Armor
{
    // One owned armor piece: definition plus its rolled perks. Also the owner its modifiers are registered under.
    [Serializable]
    public class ArmorInstance
    {
        [SerializeField] private string uid;
        [SerializeField] private ArmorSO definition;
        [SerializeField] private List<PerkSO> perks = new List<PerkSO>();
        [SerializeField] private List<AffixRoll> affixes = new List<AffixRoll>();
        [SerializeField] private Rarity rarity;
        [SerializeField] private int itemLevel = 1;
        [SerializeField] private float itemXp = 0f;

        public string Uid => uid;
        public ArmorSO Definition => definition;
        public ArmorSlotSO Slot => definition != null ? definition.slot : null;

        // Rolled picks, one per column (null where a column had nothing to roll).
        public IReadOnlyList<PerkSO> Perks => perks;
        public IReadOnlyList<AffixRoll> Affixes => affixes;
        public Rarity Rarity => rarity;
        public int ItemLevel => Mathf.Max(1, itemLevel);
        public float ItemXp => itemXp;

        public void SetItemLevel(int level) => itemLevel = ItemScaling.Clamp(level);

        // Straight to a level, keeping the progress toward the next one as a fraction.
        public void SetItemLevel(int level, XpTypeSO type)
        {
            int to = ItemScaling.Clamp(level);
            if (type != null) itemXp = type.IsCapped(to) || type.IsCapped(ItemLevel) ? 0f : itemXp / type.Needed(ItemLevel) * type.Needed(to);
            itemLevel = to;
        }

        // Adds item XP; returns levels gained.
        public int AddXp(XpTypeSO type, float amount)
        {
            if (type == null) return 0;
            int level = ItemLevel;
            int gained = type.Add(ref level, ref itemXp, amount);
            itemLevel = ItemScaling.Clamp(level);
            return gained;
        }

        // Mythic definitions are always Mythic.
        public ArmorInstance(ArmorSO definition, RollMode mode = RollMode.Random, Rarity rarity = Rarity.Common, int itemLevel = 1)
        {
            this.definition = definition;
            this.rarity = definition != null && definition.mythic ? Rarity.Mythic : rarity;
            this.itemLevel = ItemScaling.Clamp(itemLevel);
            uid = Guid.NewGuid().ToString("N");
            Reroll(mode);
        }

        // Exact copy from saved data; nothing is rolled.
        public ArmorInstance(string uid, ArmorSO definition, Rarity rarity, int itemLevel, float itemXp,
                             List<PerkSO> perks, List<AffixRoll> affixes)
        {
            this.uid = string.IsNullOrEmpty(uid) ? Guid.NewGuid().ToString("N") : uid;
            this.definition = definition;
            this.rarity = rarity;
            this.itemLevel = ItemScaling.Clamp(itemLevel);
            this.itemXp = Mathf.Max(0f, itemXp);
            if (perks != null) this.perks.AddRange(perks);
            if (affixes != null) this.affixes.AddRange(affixes);
        }

        public override string ToString() => definition != null ? "armor " + definition.name : "armor";

        // New perks and affixes at the same rarity. Mythic items always use their curated picks.
        public void Reroll(RollMode mode = RollMode.Random)
        {
            AffixLibrary.RollFor(definition, rarity, affixes);
            if (definition == null) { perks.Clear(); return; }
            if (definition.mythic) mode = RollMode.Curated;
            PerkRoll.Roll(definition.ResolvedPerkColumns, definition.curatedRoll, mode, perks, definition.intrinsicPerks, definition.name, rarity);
        }

        // To a higher rarity. Keep raises the perks within their families and fills new perk columns and affix slots;
        // otherwise everything rerolls at the new rarity. Mythic definitions never change.
        public void RaiseRarity(Rarity to, bool keep)
        {
            if (definition == null || definition.mythic || to <= rarity) return;
            rarity = to;
            if (!keep) { Reroll(); return; }
            AffixLibrary.RaiseFor(definition, rarity, affixes);
            PerkRoll.Raise(definition.ResolvedPerkColumns, perks, definition.intrinsicPerks, definition.name, rarity);
        }

        // Intrinsic perks, then rolled ones.
        public IEnumerable<PerkSO> AllPerks()
        {
            if (definition != null)
                foreach (var p in definition.intrinsicPerks) if (p != null) yield return p;
            foreach (var p in perks) if (p != null) yield return p;
        }
    }
}