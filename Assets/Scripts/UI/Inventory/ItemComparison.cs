using System.Collections.Generic;
using UnityEngine;
using Combat.Armor;
using Combat.Attributes;
using Combat.Perks;
using Combat.Weapons;

namespace Combat.UI
{
    // One line on how a found item compares with what is equipped. Damage is per second and counts equipped armor, attributes and the perks that are always on.
    public sealed class ItemComparison
    {
        private readonly LoadoutView view;
        private readonly WeaponStatKeys keys;
        private readonly PlayerAttributes attributes;
        private readonly WeaponStatPreview preview = new WeaponStatPreview();

        // Without stat keys weapons are compared by level.
        public ItemComparison(LoadoutView view, WeaponStatKeys keys, PlayerAttributes attributes)
        {
            this.view = view;
            this.keys = keys;
            this.attributes = attributes;
        }

        public bool IsEquipped(object item)
            => item is WeaponInstance w ? System.Array.IndexOf(view.Weapons, w) >= 0 : item is ArmorInstance a && view.Armor.Contains(a);

        // better: the item is ahead, not only different.
        public string Describe(object item, out bool better)
        {
            better = false;
            if (item is WeaponInstance w && w.Definition != null) return Weapon(w, out better);
            if (item is ArmorInstance a && a.Definition != null) return Armor(a, out better);
            return "";
        }

        private string Weapon(WeaponInstance w, out bool better)
        {
            var worn = Match(w);
            better = worn == null;
            if (worn == null) return "Nothing equipped in this slot";
            string name = ItemText.Name(worn);
            if (worn.Definition.archetype != w.Definition.archetype)
                return $"Another type than your {name}, {Levels(w.ItemLevel - worn.ItemLevel)}";

            string perks = Same(w.Perks, worn.Perks) ? "" : ", different perks";
            float mine = Damage(w), theirs = Damage(worn);
            if (mine <= 0f || theirs <= 0f)
            {
                better = w.ItemLevel > worn.ItemLevel;
                return $"{Upper(Levels(w.ItemLevel - worn.ItemLevel))} {Than(w.ItemLevel, worn.ItemLevel)} your {name}{perks}";
            }
            int percent = Mathf.RoundToInt((mine / theirs - 1f) * 100f);
            better = percent > 0;
            return percent == 0 ? $"Same damage as your {name}{perks}"
                                : $"{Mathf.Abs(percent)}% {(percent > 0 ? "more" : "less")} damage than your {name}{perks}";
        }

        private string Armor(ArmorInstance a, out bool better)
        {
            int slot = view.ArmorSlots.IndexOf(a.Slot);
            var worn = slot >= 0 ? view.Armor[slot] : null;
            better = worn == null;
            if (worn == null) return "Nothing equipped in this slot";
            string name = ItemText.Name(worn);
            int rarity = a.Rarity.CompareTo(worn.Rarity), level = a.ItemLevel - worn.ItemLevel;
            better = rarity >= 0 && level >= 0 && (rarity > 0 || level > 0);
            string perks = Same(a.Perks, worn.Perks) ? "" : ", different perks";
            if (rarity == 0) return $"{Upper(Levels(level))} {Than(level, 0)} your {name}{perks}";
            return $"{(rarity > 0 ? "Higher" : "Lower")} rarity than your {name}, {Levels(level)}";
        }

        // The equipped weapon of the same archetype, wherever it is; else the one in the slot this weapon belongs to.
        private WeaponInstance Match(WeaponInstance w)
        {
            foreach (var e in view.Weapons)
                if (e != null && e != w && e.Definition != null && e.Definition.archetype == w.Definition.archetype) return e;
            var there = view.Weapons[w.Definition.InventorySlot];
            return there != w && there != null && there.Definition != null ? there : null;
        }

        private float Damage(WeaponInstance w)
            => preview.Build(w, view.EquippedArmor(), keys, attributes) ? preview.Get(keys.weaponDamage).Final * preview.Get(keys.rpm).Final : 0f;

        // The same perks in any order.
        private static bool Same(IReadOnlyList<PerkSO> a, IReadOnlyList<PerkSO> b)
        {
            var left = new List<PerkSO>(b);
            foreach (var p in a) if (!left.Remove(p)) return false;
            return left.Count == 0;
        }

        private static string Levels(int more)
            => more == 0 ? "same level" : $"{Mathf.Abs(more)} {(Mathf.Abs(more) == 1 ? "level" : "levels")} {(more > 0 ? "higher" : "lower")}";

        private static string Than(int a, int b) => a == b ? "as" : "than";
        private static string Upper(string s) => char.ToUpperInvariant(s[0]) + s.Substring(1);
    }
}
