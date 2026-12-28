using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using Combat.Affixes;
using Combat.Armor;
using Combat.Economy;
using Combat.Loadout;
using Combat.Loot;
using Combat.Perks;
using Combat.Progression;
using Combat.Weapons;

namespace Combat.Saving.EditorTools
{
    // Builds a save for testing: a levelled player, a cleared tier, a full wallet and rolled gear by rarity.
    public static class TestProfile
    {
        [Serializable]
        public class Settings
        {
            public int level = 30;
            public int highestCleared = 30;
            public int attributePoints;
            public int talentPoints;
            [Tooltip("Gear item levels fall in the last this many levels up to the highest cleared tier.")]
            public int levelSpread = 5;
            public int gold = 100000;
            [Tooltip("Of each rarity coin.")]
            public int coins = 50;
            [Tooltip("Per rarity, Common to Mythic.")]
            public int[] weapons = { 8, 8, 6, 4, 2 };
            public int[] armor = { 8, 8, 6, 4, 2 };
            [Tooltip("Equipped and its ammo. Empty = nothing equipped.")]
            public StartingLoadoutSO starter;
            [Tooltip("Pools gear rolls from. Empty = every weapon and armor in the save registry.")]
            public LootTableSO pools;
        }

        // Fills the empty references from the project.
        public static void Defaults(Settings s)
        {
            if (s.starter == null) s.starter = FirstAsset<StartingLoadoutSO>();
            if (s.pools == null)
            {
                var run = FirstAsset<Combat.Runs.RunSettingsSO>();
                if (run != null) s.pools = run.enemyLoot;
            }
        }

        public static SaveData Build(Settings s, SaveRegistrySO reg, List<string> notes)
        {
            if (AffixLibrary.Active == null) AffixLibrary.Active = FirstAsset<AffixLibrarySO>();
            int top = ItemScaling.Clamp(Mathf.Max(1, s.highestCleared));
            var d = new SaveData();
            d.player = new PlayerData { level = Mathf.Max(1, s.level), attributePoints = Mathf.Max(0, s.attributePoints), talentPoints = Mathf.Max(0, s.talentPoints) };
            d.runs.highestCleared = Mathf.Max(0, s.highestCleared);

            Starter(s.starter, top, d);
            Wallet(s, d, notes);

            var weapons = Pool(s.pools != null ? s.pools.weapons : null, reg.weapons);
            var armor = Pool(s.pools != null ? s.pools.armor : null, reg.armor);
            var mode = s.pools != null ? s.pools.rollMode : RollMode.Random;
            int made = 0;
            foreach (Rarity r in Enum.GetValues(typeof(Rarity)))
            {
                int i = (int)r;
                bool mythic = r == Rarity.Mythic;
                var w = weapons.FindAll(x => x.mythic == mythic);
                var a = armor.FindAll(x => x.mythic == mythic);
                int nw = s.weapons != null && i < s.weapons.Length ? s.weapons[i] : 0;
                int na = s.armor != null && i < s.armor.Length ? s.armor[i] : 0;
                if (nw > 0 && w.Count == 0) notes.Add($"No {r} weapons in the pools; skipped {nw}.");
                if (na > 0 && a.Count == 0) notes.Add($"No {r} armor in the pools; skipped {na}.");
                for (int k = 0; k < nw && w.Count > 0; k++, made++)
                    d.carriedWeapons.Add(ItemSaves.ToData(new WeaponInstance(w[UnityEngine.Random.Range(0, w.Count)], mode, r, Level(top, s.levelSpread))));
                for (int k = 0; k < na && a.Count > 0; k++, made++)
                    d.carriedArmor.Add(ItemSaves.ToData(new ArmorInstance(a[UnityEngine.Random.Range(0, a.Count)], mode, r, Level(top, s.levelSpread))));
            }
            notes.Add($"{made} items (what doesn't fit carried goes to the vault on load).");
            return d;
        }

        // Marks a save made in bulk, until the game saves it.
        private const string BulkMark = "test";

        public static bool IsBulk(SaveData d) => d.slot == BulkMark;

        // Writes many small profiles with names, levels, tiers and dates, for testing the profile list.
        public static void WriteMany(int count)
        {
            int first = SaveFiles.NextNumber();
            for (int i = 0; i < count; i++)
            {
                var d = new SaveData
                {
                    slot = BulkMark,
                    name = "Test profile " + (i + 1),
                    savedAt = DateTime.UtcNow.AddHours(-7 * (i + 1)).ToString("o"),
                    playSeconds = UnityEngine.Random.Range(0, 200000),
                };
                d.player.level = UnityEngine.Random.Range(1, 60);
                d.runs.highestCleared = UnityEngine.Random.Range(0, 40);
                if (!SaveFiles.Write(first + i, d)) return;
            }
        }

        // Starter weapons and armor equipped at Common and the top level, with its ammo.
        private static void Starter(StartingLoadoutSO st, int level, SaveData d)
        {
            if (st == null) return;
            if (st.equipped != null)
                for (int i = 0; i < st.equipped.Length; i++)
                {
                    var def = st.equipped[i];
                    if (def == null || !LoadoutSlots.Allows(def.AllowedSlots, i)) continue;
                    d.loadout.weapons.Add(new WeaponSlotData { slot = i, weapon = ItemSaves.ToData(new WeaponInstance(def, st.rollMode, st.rarity, level)) });
                }
            foreach (var def in st.equippedArmor)
                if (def != null && def.slot != null)
                    d.loadout.armor.Add(new ArmorSlotData { slot = SaveRegistrySO.IdOf(def.slot), piece = ItemSaves.ToData(new ArmorInstance(def, st.rollMode, st.rarity, level)) });
            foreach (var p in st.ammoPools)
                if (p.pool != null) d.ammo.Add(new AmountData { id = SaveRegistrySO.IdOf(p.pool), amount = p.amount });
        }

        private static void Wallet(Settings s, SaveData d, List<string> notes)
        {
            var db = FirstAsset<CurrencyDatabaseSO>();
            if (db == null) { notes.Add("No currency database; wallet left empty."); return; }
            if (db.gold != null && s.gold > 0) d.currencies.Add(new AmountData { id = SaveRegistrySO.IdOf(db.gold), amount = s.gold });
            if (s.coins <= 0) return;
            foreach (Rarity r in Enum.GetValues(typeof(Rarity)))
            {
                var c = db.CoinFor(r);
                if (c != null) d.currencies.Add(new AmountData { id = SaveRegistrySO.IdOf(c), amount = s.coins });
            }
        }

        private static int Level(int top, int spread) => ItemScaling.Clamp(UnityEngine.Random.Range(Mathf.Max(1, top - Mathf.Max(0, spread)), top + 1));

        // The table's pool if it has one, else the registry's list.
        private static List<T> Pool<T>(List<T> table, List<T> registry) where T : UnityEngine.Object
        {
            var list = new List<T>();
            var from = table != null && table.Exists(x => x != null) ? table : registry;
            foreach (var x in from) if (x != null) list.Add(x);
            return list;
        }

        private static T FirstAsset<T>() where T : UnityEngine.Object
        {
            foreach (var guid in AssetDatabase.FindAssets("t:" + typeof(T).Name))
            {
                var a = AssetDatabase.LoadAssetAtPath<T>(AssetDatabase.GUIDToAssetPath(guid));
                if (a != null) return a;
            }
            return null;
        }
    }
}
