using System;
using System.Collections.Generic;
using UnityEngine;
using Combat.Affixes;
using Combat.Perks;
using Combat.Progression;

namespace Combat.Weapons
{
    // The last finished stage of a staged magazine reload
    public enum ReloadStage { None, MagazineOut, MagazineIn }

    // How far an unfinished staged reload got. Kept while the weapon is stowed, not saved.
    public sealed class ReloadMemory
    {
        public ReloadStage stage;
        public int heldRounds;   // left in the removed magazine; they go into the new one
        public bool fromEmpty;   // the slide or handle has to be worked too

        public void Clear()
        {
            stage = ReloadStage.None;
            heldRounds = 0;
            fromEmpty = false;
        }
    }

    // One owned weapon: the definition plus everything that differs per copy.
    [Serializable]
    public class WeaponInstance
    {
        [SerializeField] private string uid;
        [SerializeField] private WeaponSO definition;
        [SerializeField] private List<PerkSO> perks = new List<PerkSO>();
        [SerializeField] private List<AffixRoll> affixes = new List<AffixRoll>();
        [SerializeField] private Rarity rarity;
        [SerializeField] private int itemLevel = 1;
        [SerializeField] private float itemXp = 0f;

        [Tooltip("Rounds in the magazine. -1 = full on first spawn.")]
        public int magazine = -1;

        [Tooltip("Own reserves, used when the archetype has no ammo pool. -1 = starting reserves.")]
        public int reserves = -1;

        [NonSerialized] private ReloadMemory reload;
        public ReloadMemory Reload => reload ?? (reload = new ReloadMemory());

        // The run this copy did its first draw in, by RunManager.RunNumber. Not saved.
        public int DrawnInRun { get; set; }

        // Rounds in the gun, counting those of a magazine taken out mid-reload
        public int LoadedRounds => magazine + (reload != null ? reload.heldRounds : 0);

        public string Uid => uid;
        public WeaponSO Definition => definition;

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
        public WeaponInstance(WeaponSO definition, RollMode mode = RollMode.Random, Rarity rarity = Rarity.Common, int itemLevel = 1)
        {
            this.definition = definition;
            this.rarity = definition != null && definition.mythic ? Rarity.Mythic : rarity;
            this.itemLevel = ItemScaling.Clamp(itemLevel);
            uid = Guid.NewGuid().ToString("N");
            Reroll(mode);
        }

        // Exact copy from saved data; nothing is rolled.
        public WeaponInstance(string uid, WeaponSO definition, Rarity rarity, int itemLevel, float itemXp,
                              List<PerkSO> perks, List<AffixRoll> affixes, int magazine, int reserves)
        {
            this.uid = string.IsNullOrEmpty(uid) ? Guid.NewGuid().ToString("N") : uid;
            this.definition = definition;
            this.rarity = rarity;
            this.itemLevel = ItemScaling.Clamp(itemLevel);
            this.itemXp = Mathf.Max(0f, itemXp);
            if (perks != null) this.perks.AddRange(perks);
            if (affixes != null) this.affixes.AddRange(affixes);
            this.magazine = magazine;
            this.reserves = reserves;
        }

        // New perks and affixes at the same rarity. Mythic items always use their curated picks.
        public void Reroll(RollMode mode = RollMode.Random)
        {
            AffixLibrary.RollFor(definition, rarity, affixes);
            if (definition == null) { perks.Clear(); return; }
            if (definition.mythic) mode = RollMode.Curated;
            PerkRoll.Roll(definition.ResolvedPerkColumns, definition.curatedRoll, mode, perks, definition.ResolvedIntrinsics, definition.name, rarity, definition.baseDamageType);
        }

        // To a higher rarity. Keep raises the perks within their families and fills new perk columns and affix slots;
        // otherwise everything rerolls at the new rarity. Mythic definitions never change.
        public void RaiseRarity(Rarity to, bool keep)
        {
            if (definition == null || definition.mythic || to <= rarity) return;
            rarity = to;
            if (!keep) { Reroll(); return; }
            AffixLibrary.RaiseFor(definition, rarity, affixes);
            PerkRoll.Raise(definition.ResolvedPerkColumns, perks, definition.ResolvedIntrinsics, definition.name, rarity, definition.baseDamageType);
        }

        // Intrinsic perks, then rolled ones.
        public IEnumerable<PerkSO> AllPerks()
        {
            if (definition != null)
                foreach (var p in definition.ResolvedIntrinsics) yield return p;
            foreach (var p in perks) if (p != null) yield return p;
        }
    }
}