using System;
using System.Collections.Generic;
using Combat.Affixes;
using Combat.Armor;
using Combat.Perks;
using Combat.Weapons;

namespace Combat.Saving
{
    // Items to save data and back. A restore fails, and the item is kept as an orphan, if any id doesn't resolve.
    public static class ItemSaves
    {
        // ------------------------------------------------------------------ to data

        public static WeaponData ToData(WeaponInstance w)
        {
            var d = new WeaponData
            {
                uid = w.Uid,
                definition = SaveRegistrySO.IdOf(w.Definition) ?? "",
                rarity = w.Rarity.ToString(),
                itemLevel = w.ItemLevel,
                itemXp = w.ItemXp,
                magazine = w.LoadedRounds,
                reserves = w.reserves,
            };
            foreach (var p in w.Perks) d.perks.Add(SaveRegistrySO.IdOf(p) ?? "");
            foreach (var a in w.Affixes) if (a != null) d.affixes.Add(new AffixData { id = SaveRegistrySO.IdOf(a.affix) ?? "", greater = a.greater });
            return d;
        }

        public static ArmorData ToData(ArmorInstance a)
        {
            var d = new ArmorData
            {
                uid = a.Uid,
                definition = SaveRegistrySO.IdOf(a.Definition) ?? "",
                rarity = a.Rarity.ToString(),
                itemLevel = a.ItemLevel,
                itemXp = a.ItemXp,
            };
            foreach (var p in a.Perks) d.perks.Add(SaveRegistrySO.IdOf(p) ?? "");
            foreach (var x in a.Affixes) if (x != null) d.affixes.Add(new AffixData { id = SaveRegistrySO.IdOf(x.affix) ?? "", greater = x.greater });
            return d;
        }

        // ------------------------------------------------------------------ from data

        public static bool TryRestore(WeaponData d, SaveRegistrySO registry, out WeaponInstance weapon, out string problem)
        {
            weapon = null;
            if (!Common(registry, d?.definition, d?.rarity, d?.perks, d?.affixes, registry != null ? registry.Weapon(d?.definition) : null,
                        out var rarity, out var perks, out var affixes, out problem)) return false;
            weapon = new WeaponInstance(d.uid, registry.Weapon(d.definition), rarity, d.itemLevel, d.itemXp, perks, affixes, d.magazine, d.reserves);
            return true;
        }

        public static bool TryRestore(ArmorData d, SaveRegistrySO registry, out ArmorInstance piece, out string problem)
        {
            piece = null;
            if (!Common(registry, d?.definition, d?.rarity, d?.perks, d?.affixes, registry != null ? registry.Armor(d?.definition) : null,
                        out var rarity, out var perks, out var affixes, out problem)) return false;
            piece = new ArmorInstance(d.uid, registry.Armor(d.definition), rarity, d.itemLevel, d.itemXp, perks, affixes);
            return true;
        }

        // Resolves everything an item points at; the problem names the first id that didn't resolve.
        private static bool Common(SaveRegistrySO registry, string definitionId, string rarityName, List<string> perkIds,
                                   List<AffixData> affixData, UnityEngine.Object definition,
                                   out Rarity rarity, out List<PerkSO> perks, out List<AffixRoll> affixes, out string problem)
        {
            rarity = Rarity.Common;
            perks = new List<PerkSO>();
            affixes = new List<AffixRoll>();
            problem = null;

            if (registry == null) { problem = "no save registry"; return false; }
            if (definition == null) { problem = $"definition '{definitionId}' not found"; return false; }
            if (!Enum.TryParse(rarityName, out rarity)) { problem = $"unknown rarity '{rarityName}'"; return false; }

            if (perkIds != null)
                foreach (var id in perkIds)
                {
                    if (string.IsNullOrEmpty(id)) { perks.Add(null); continue; }
                    var p = registry.Perk(id);
                    if (p == null) { problem = $"perk '{id}' not found"; return false; }
                    perks.Add(p);
                }

            if (affixData != null)
                foreach (var a in affixData)
                {
                    var affix = a != null ? registry.Affix(a.id) : null;
                    if (affix == null) { problem = $"affix '{a?.id}' not found"; return false; }
                    affixes.Add(new AffixRoll(affix, a.greater));
                }
            return true;
        }
    }
}
