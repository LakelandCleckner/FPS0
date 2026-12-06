using System.Collections.Generic;
using UnityEngine;
using Combat.Armor;
using Combat.Perks;
using Combat.Stats;
using Combat.Weapons;

namespace Combat.Affixes
{
    // The active affix library, set by the scene's StatBootstrap. Edit mode reads it from the scene.
    public static class AffixLibrary
    {
        private static AffixLibrarySO active;

        public static AffixLibrarySO Active
        {
            get
            {
                if (active == null)
                {
                    var boot = Object.FindFirstObjectByType<StatBootstrap>();
                    if (boot != null) active = boot.Affixes;
                }
                return active;
            }
            set => active = value;
        }

        public static float GreaterMultiplier => Active != null ? Active.greaterMultiplier : 1.5f;

        // x1 at item level 1, rising evenly to the library's ramp at max item level.
        public static float LevelRamp(int itemLevel)
        {
            float ramp = Active != null ? Active.levelRampAtMax : 10f;
            int max = Combat.Progression.ItemScaling.MaxLevel;
            if (max <= 1) return ramp;
            float t = (Combat.Progression.ItemScaling.Clamp(itemLevel) - 1) / (float)(max - 1);
            return 1f + (ramp - 1f) * t;
        }

        // Rolled affixes, or a Mythic's fixed ones.
        public static void RollFor(WeaponSO weapon, Rarity rarity, List<AffixRoll> into)
        {
            into.Clear();
            if (weapon == null) return;
            if (weapon.mythic) { CopyFixed(weapon.fixedAffixes, into); return; }
            if (Active != null) Active.Roll(weapon, rarity, into);
        }

        public static void RollFor(ArmorSO armor, Rarity rarity, List<AffixRoll> into)
        {
            into.Clear();
            if (armor == null) return;
            if (armor.mythic) { CopyFixed(armor.fixedAffixes, into); return; }
            if (Active != null) Active.Roll(armor, rarity, into);
        }

        // Keeps the rolls and fills the extra slots a higher rarity opens. Mythics keep their fixed ones.
        public static void RaiseFor(WeaponSO weapon, Rarity rarity, List<AffixRoll> into)
        {
            if (weapon == null || weapon.mythic || Active == null) return;
            Active.Raise(weapon, rarity, into);
        }

        public static void RaiseFor(ArmorSO armor, Rarity rarity, List<AffixRoll> into)
        {
            if (armor == null || armor.mythic || Active == null) return;
            Active.Raise(armor, rarity, into);
        }

        // New affixes a group would roll at this rarity on top of the given ones; 0 for Mythics.
        public static int OpenSlotsFor(WeaponSO weapon, Rarity rarity, IReadOnlyList<AffixRoll> have, AffixGroup group)
            => weapon == null || weapon.mythic || Active == null ? 0 : Active.OpenSlots(weapon, rarity, have, group);

        public static int OpenSlotsFor(ArmorSO armor, Rarity rarity, IReadOnlyList<AffixRoll> have, AffixGroup group)
            => armor == null || armor.mythic || Active == null ? 0 : Active.OpenSlots(armor, rarity, have, group);

        private static void CopyFixed(List<AffixRoll> fixedAffixes, List<AffixRoll> into)
        {
            if (fixedAffixes == null) return;
            foreach (var f in fixedAffixes)
                if (f != null && f.affix != null) into.Add(new AffixRoll(f.affix, f.greater));
        }
    }
}
