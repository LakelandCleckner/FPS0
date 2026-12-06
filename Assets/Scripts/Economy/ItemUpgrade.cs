using System.Collections.Generic;
using UnityEngine;
using Combat.Affixes;
using Combat.Armor;
using Combat.Loadout;
using Combat.Perks;
using Combat.Progression;
using Combat.Runs;
using Combat.Weapons;

namespace Combat.Economy
{
    // Upgrade bench rules: the level cap, what a run of levels costs, and paying for it.
    public static class ItemUpgrade
    {
        // Levels from one item level to another and their total cost.
        public struct Plan
        {
            public int from, to;
            public int gold;
            public CurrencySO coin;
            public int coins;
            public int Levels => to - from;
        }

        // Highest cleared tier (at least 1), within the item level cap.
        public static int Cap()
        {
            var run = RunManager.Active;
            return ItemScaling.Clamp(run != null ? run.HighestCleared : 1);
        }

        // ------------------------------------------------------------------ rarity

        // One rarity step and its cost; keep raises the rolls, otherwise they reroll.
        public struct RarityPlan
        {
            public Rarity from, to;
            public bool keep;
            public int gold;
            public CurrencySO coin;
            public int coins;
            public bool Valid => to > from;
        }

        // Highest rarity the bench can give: the best that can drop at the highest cleared tier, at most Legendary.
        public static Rarity RarityCap()
        {
            var run = RunManager.Active;
            var table = run != null && run.Settings != null ? run.Settings.enemyLoot : null;
            if (table == null) return Rarity.Legendary;
            var odds = new float[5];
            table.Odds(Mathf.Max(1, run.HighestCleared), odds);
            int best = 0;
            for (int i = odds.Length - 1; i > 0; i--) if (odds[i] > 0f) { best = i; break; }
            return (Rarity)Mathf.Min(best, (int)Rarity.Legendary);
        }

        // False for Mythic definitions and anything that isn't gear.
        public static bool CanRaise(object item)
        {
            if (item is WeaponInstance w) return w.Definition != null && !w.Definition.mythic;
            if (item is ArmorInstance a) return a.Definition != null && !a.Definition.mythic;
            return false;
        }

        // The next rarity up, if the cap allows it; an invalid plan otherwise.
        public static RarityPlan ForRarity(EconomySettingsSO eco, object item, bool keep)
        {
            var p = new RarityPlan { keep = keep };
            if (eco == null || !CanRaise(item) || !Read(item, out var rarity, out int level)) return p;
            p.from = p.to = rarity;
            if (rarity >= RarityCap()) return p;
            p.to = rarity + 1;
            p.gold = eco.RarityGold(p.to, level, !keep);
            p.coin = eco.currencies != null ? eco.currencies.CoinFor(p.to) : null;
            p.coins = p.coin != null ? eco.RarityCoins(!keep) : 0;
            return p;
        }

        public static bool CanAfford(EconomySettingsSO eco, RarityPlan p, PlayerWallet wallet)
            => eco != null && eco.currencies != null && wallet != null && wallet.CanAfford(eco.currencies.gold, p.gold) && wallet.CanAfford(p.coin, p.coins);

        // Pays and raises the item; false and nothing changed when the wallet can't cover it.
        public static bool ApplyRarity(EconomySettingsSO eco, RarityPlan p, object item, PlayerWallet wallet)
        {
            if (!p.Valid || !CanAfford(eco, p, wallet)) return false;
            if (!Read(item, out var rarity, out _) || rarity != p.from) return false;
            wallet.Spend(eco.currencies.gold, p.gold);
            wallet.Spend(p.coin, p.coins);
            if (item is WeaponInstance w) w.RaiseRarity(p.to, p.keep);
            else if (item is ArmorInstance a) a.RaiseRarity(p.to, p.keep);
            return true;
        }

        // Perks that step up a tier and columns that roll a new perk when keep and raise takes the item to this rarity.
        public static void PerkSteps(object item, Rarity to, List<PerkRoll.Step> into)
        {
            into.Clear();
            if (!CanRaise(item)) return;
            if (item is WeaponInstance w)
                PerkRoll.PreviewRaise(w.Definition.ResolvedPerkColumns, w.Perks, w.Definition.ResolvedIntrinsics, to, w.Definition.baseDamageType, into);
            else if (item is ArmorInstance a)
                PerkRoll.PreviewRaise(a.Definition.ResolvedPerkColumns, a.Perks, a.Definition.intrinsicPerks, to, null, into);
        }

        // New affixes per group at this rarity, in roll order: on top of the item's own (keep) or from nothing (reroll).
        public static void AffixSlots(object item, Rarity to, bool keep, List<KeyValuePair<AffixGroup, int>> into)
        {
            into.Clear();
            if (!CanRaise(item)) return;
            foreach (var g in AffixLibrarySO.RollOrder)
            {
                int n = 0;
                if (item is WeaponInstance w) n = AffixLibrary.OpenSlotsFor(w.Definition, to, keep ? w.Affixes : None, g);
                else if (item is ArmorInstance a) n = AffixLibrary.OpenSlotsFor(a.Definition, to, keep ? a.Affixes : None, g);
                if (n > 0) into.Add(new KeyValuePair<AffixGroup, int>(g, n));
            }
        }

        // Perk columns the item has at this rarity.
        public static int OpenColumns(object item, Rarity to)
        {
            if (item is WeaponInstance w && w.Definition != null) return PerkRoll.OpenColumns(w.Definition.ResolvedPerkColumns, to);
            if (item is ArmorInstance a && a.Definition != null) return PerkRoll.OpenColumns(a.Definition.ResolvedPerkColumns, to);
            return 0;
        }

        private static readonly AffixRoll[] None = new AffixRoll[0];

        // "4,000 Gold, 5 Legendary Coin".
        public static string Describe(RarityPlan p, CurrencyDatabaseSO db)
            => Describe(new Plan { gold = p.gold, coin = p.coin, coins = p.coins }, db);

        // Weapons and armor; false for anything else.
        public static bool Read(object item, out Rarity rarity, out int level)
        {
            if (item is WeaponInstance w) { rarity = w.Rarity; level = w.ItemLevel; return true; }
            if (item is ArmorInstance a) { rarity = a.Rarity; level = a.ItemLevel; return true; }
            rarity = Rarity.Common;
            level = 1;
            return false;
        }

        // Up to maxLevels levels below the cap; with a wallet, only as many as it can pay for.
        public static Plan For(EconomySettingsSO eco, object item, int cap, int maxLevels, PlayerWallet wallet = null)
        {
            var p = new Plan();
            if (eco == null || !Read(item, out var rarity, out int level)) return p;
            p.from = p.to = level;
            p.coin = eco.currencies != null ? eco.currencies.CoinFor(rarity) : null;
            var gold = eco.currencies != null ? eco.currencies.gold : null;
            int perLevel = eco.UpgradeCoins(rarity);
            long g = 0;
            int c = 0;
            while (p.to < cap && p.Levels < maxLevels)
            {
                long ng = g + eco.UpgradeGold(rarity, p.to);
                int nc = c + perLevel;
                if (ng > int.MaxValue) break;
                if (wallet != null && (ng > wallet.Amount(gold) || nc > wallet.Amount(p.coin))) break;
                g = ng;
                c = nc;
                p.to++;
            }
            p.gold = (int)g;
            p.coins = c;
            return p;
        }

        // Pays for the plan and raises the item; false and nothing changed when the wallet can't cover it.
        public static bool Apply(EconomySettingsSO eco, Plan p, object item, PlayerWallet wallet, XpTypeSO xpType)
        {
            if (eco == null || eco.currencies == null || wallet == null || p.Levels <= 0) return false;
            if (!Read(item, out _, out int level) || level != p.from) return false;
            var gold = eco.currencies.gold;
            if (!wallet.CanAfford(gold, p.gold) || !wallet.CanAfford(p.coin, p.coins)) return false;

            wallet.Spend(gold, p.gold);
            wallet.Spend(p.coin, p.coins);
            if (item is WeaponInstance w) w.SetItemLevel(p.to, xpType);
            else if (item is ArmorInstance a) a.SetItemLevel(p.to, xpType);
            return true;
        }

        // Rebuilds an equipped item's stats and perks at its new level; carried and vault items need nothing.
        public static void Refresh(PlayerLoadout loadout, object item)
        {
            if (loadout == null) return;
            if (item is WeaponInstance w)
            {
                var weapons = loadout.GetComponentInChildren<WeaponLoadout>(true);
                if (weapons == null)
                {
                    weapons = Object.FindFirstObjectByType<WeaponLoadout>();
                    if (weapons != null && weapons.Model != loadout) weapons = null;
                }
                if (weapons == null) return;
                for (int i = 0; i < LoadoutSlots.Count; i++)
                {
                    if (loadout.GetWeapon(i) != w) continue;
                    var c = weapons.ControllerIn(i);
                    if (c != null) GearXp.RefreshWeapon(c.DamageSource);
                }
            }
            else if (item is ArmorInstance a)
            {
                var perks = loadout.GetComponent<ArmorPerks>();
                if (perks != null) perks.Reattach(a);
            }
        }

        // "650 Gold, 1 Rare Coin".
        public static string Describe(Plan p, CurrencyDatabaseSO db)
        {
            string s = PlayerWallet.Abbreviate(p.gold) + " " + (db != null && db.gold != null ? db.gold.DisplayName : "Gold");
            if (p.coin != null && p.coins > 0) s += ", " + p.coins + " " + p.coin.DisplayName;
            return s;
        }
    }
}
