using UnityEngine;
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
