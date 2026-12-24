using System.Collections.Generic;
using System.Text;
using UnityEngine;
using Combat.Armor;
using Combat.Loadout;
using Combat.Weapons;

namespace Combat.Saving.EditorTools
{
    // Play mode check: every item the player owns goes to save data, through JSON and back, and must match exactly.
    public static class SaveRoundTrip
    {
        // Logs and returns the result; true when every item matches.
        public static bool Run(out string summary)
        {
            var registry = SaveRegistry.Active;
            if (registry == null)
            {
                summary = "No save registry. Run FPS0/Save/Setup Save.";
                Debug.LogError("[SaveRoundTrip] " + summary);
                return false;
            }

            var weapons = new List<WeaponInstance>();
            var armor = new List<ArmorInstance>();
            Collect(weapons, armor);

            var diffs = new List<string>();
            foreach (var w in weapons)
            {
                var json = JsonUtility.ToJson(ItemSaves.ToData(w));
                if (!ItemSaves.TryRestore(JsonUtility.FromJson<WeaponData>(json), registry, out var back, out var problem))
                    diffs.Add($"{Name(w)}: didn't restore ({problem}).");
                else Compare(w, back, diffs);
            }
            foreach (var a in armor)
            {
                var json = JsonUtility.ToJson(ItemSaves.ToData(a));
                if (!ItemSaves.TryRestore(JsonUtility.FromJson<ArmorData>(json), registry, out var back, out var problem))
                    diffs.Add($"{Name(a)}: didn't restore ({problem}).");
                else Compare(a, back, diffs);
            }

            summary = $"{weapons.Count} weapons, {armor.Count} armor pieces: " + (diffs.Count == 0 ? "all match." : diffs.Count + " differences (see console).");
            if (diffs.Count == 0) Debug.Log("[SaveRoundTrip] " + summary);
            else Debug.LogError("[SaveRoundTrip] " + summary + "\n" + string.Join("\n", diffs));
            return diffs.Count == 0;
        }

        // Equipped, carried and vault items, each once.
        private static void Collect(List<WeaponInstance> weapons, List<ArmorInstance> armor)
        {
            var loadout = Object.FindFirstObjectByType<PlayerLoadout>();
            if (loadout != null)
            {
                for (int i = 0; i < loadout.WeaponSlotCount; i++) Add(weapons, loadout.GetWeapon(i));
                for (int i = 0; i < loadout.ArmorSlotCount; i++) Add(armor, loadout.GetArmor(i));
            }
            var inventory = loadout != null ? loadout.Inventory : Object.FindFirstObjectByType<PlayerInventory>();
            if (inventory != null)
            {
                foreach (var w in inventory.Weapons) Add(weapons, w);
                foreach (var a in inventory.Armor) Add(armor, a);
            }
            var vault = inventory != null ? inventory.GetComponent<PlayerVault>() : null;
            if (vault == null) vault = Object.FindFirstObjectByType<PlayerVault>();
            if (vault != null)
            {
                foreach (var w in vault.Weapons) Add(weapons, w);
                foreach (var a in vault.Armor) Add(armor, a);
            }
        }

        private static void Add<T>(List<T> list, T item) where T : class
        {
            if (item != null && !list.Contains(item)) list.Add(item);
        }

        private static void Compare(WeaponInstance a, WeaponInstance b, List<string> diffs)
        {
            var sb = new StringBuilder();
            Field(sb, "uid", a.Uid, b.Uid);
            Field(sb, "definition", a.Definition, b.Definition);
            Field(sb, "rarity", a.Rarity, b.Rarity);
            Field(sb, "item level", a.ItemLevel, b.ItemLevel);
            Field(sb, "item XP", a.ItemXp, b.ItemXp);
            Field(sb, "magazine", a.magazine, b.magazine);
            Field(sb, "reserves", a.reserves, b.reserves);
            Lists(sb, a.Perks, b.Perks, a.Affixes, b.Affixes);
            if (sb.Length > 0) diffs.Add($"{Name(a)}:{sb}");
        }

        private static void Compare(ArmorInstance a, ArmorInstance b, List<string> diffs)
        {
            var sb = new StringBuilder();
            Field(sb, "uid", a.Uid, b.Uid);
            Field(sb, "definition", a.Definition, b.Definition);
            Field(sb, "rarity", a.Rarity, b.Rarity);
            Field(sb, "item level", a.ItemLevel, b.ItemLevel);
            Field(sb, "item XP", a.ItemXp, b.ItemXp);
            Lists(sb, a.Perks, b.Perks, a.Affixes, b.Affixes);
            if (sb.Length > 0) diffs.Add($"{Name(a)}:{sb}");
        }

        private static void Lists(StringBuilder sb, IReadOnlyList<Combat.Perks.PerkSO> pa, IReadOnlyList<Combat.Perks.PerkSO> pb,
                                  IReadOnlyList<Combat.Affixes.AffixRoll> aa, IReadOnlyList<Combat.Affixes.AffixRoll> ab)
        {
            if (pa.Count != pb.Count) sb.Append($" perk count {pa.Count} vs {pb.Count};");
            else for (int i = 0; i < pa.Count; i++) Field(sb, "perk " + i, pa[i], pb[i]);

            if (aa.Count != ab.Count) { sb.Append($" affix count {aa.Count} vs {ab.Count};"); return; }
            for (int i = 0; i < aa.Count; i++)
            {
                Field(sb, "affix " + i, aa[i]?.affix, ab[i]?.affix);
                Field(sb, "affix " + i + " greater", aa[i] != null && aa[i].greater, ab[i] != null && ab[i].greater);
            }
        }

        private static void Field<T>(StringBuilder sb, string label, T a, T b)
        {
            if (!EqualityComparer<T>.Default.Equals(a, b)) sb.Append($" {label} {a} vs {b};");
        }

        private static string Name(WeaponInstance w) => w.Definition != null ? w.Definition.name : "weapon";
        private static string Name(ArmorInstance a) => a.Definition != null ? a.Definition.name : "armor";
    }
}
