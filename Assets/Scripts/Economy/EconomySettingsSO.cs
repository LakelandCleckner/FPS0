using System.Collections.Generic;
using UnityEngine;
using Combat.Affixes;
using Combat.Armor;
using Combat.Enemies;
using Combat.Loot;
using Combat.Perks;
using Combat.Weapons;

namespace Combat.Economy
{
    // Economy numbers: gear chance and Gold from enemies, the run chest's currency and scrap. Built by Setup Economy.
    [CreateAssetMenu(fileName = "EconomySettings", menuName = "Combat/Economy/Economy Settings")]
    public class EconomySettingsSO : ScriptableObject
    {
        public CurrencyDatabaseSO currencies;

        [Header("Gear from enemies")]
        [Tooltip("Chance of a gear drop per kill by rank: Minor, Major, Elite, Miniboss. Bosses use their loot table and definition.")]
        public float[] gearChanceByRank = { 0.02f, 0.1f, 0.2f, 1f };

        [Header("Gold from enemies")]
        [Range(0f, 1f)] public float goldChance = 1f;
        [Tooltip("Gold per Minor kill at tier 1.")]
        [Min(0f)] public float goldBase = 5f;
        [Tooltip("Gold multiplier by rank: Minor, Major, Elite, Miniboss, Boss.")]
        public float[] goldByRank = { 1f, 3f, 5f, 15f, 15f };
        [Tooltip("Random spread on each drop (0.2 = +-20%).")]
        [Range(0f, 1f)] public float goldSpread = 0.2f;
        [Tooltip("Tier curve: rate^(tier - 1). Same rate as the upgrade cost.")]
        [Min(1f)] public float tierRate = 1.08f;

        [Header("Run chest")]
        [Tooltip("Chest Gold, as this many average Minor kills at the run tier.")]
        [Min(0f)] public float chestGoldKills = 30f;
        [Tooltip("Coins of the best rarity the chest can drop at the tier.")]
        [Min(0)] public int chestCoins = 1;
        [Tooltip("Extra coins for a run with no deaths.")]
        [Min(0)] public int deathlessExtraCoins = 1;

        [Header("Scrap")]
        [Tooltip("Gold for a Common item at level 1; x rate^(item level - 1) x the rarity multiplier.")]
        [Min(0f)] public float scrapGoldBase = 10f;
        [Tooltip("Scrap (and upgrade cost) multiplier by rarity: Common, Uncommon, Rare, Legendary, Mythic.")]
        public float[] rarityMultiplier = { 1f, 2f, 4f, 8f, 16f };
        [Tooltip("Coins of the item's rarity (Uncommon and up).")]
        [Min(0)] public int scrapCoins = 1;
        [Tooltip("Extra coins per greater affix.")]
        [Min(0)] public int scrapCoinsPerGreater = 1;

        [Header("Upgrade bench")]
        [Tooltip("Gold to raise a Common item from level 1; x rate^(item level - 1) x the rarity multiplier.")]
        [Min(0f)] public float upgradeGoldBase = 50f;
        [Tooltip("Coins of the item's rarity per level (Uncommon and up).")]
        [Min(0)] public int upgradeCoins = 1;

        [Header("Rarity upgrade")]
        [Tooltip("Gold to raise an item to Uncommon, Rare, Legendary at item level 1; x rate^(item level - 1).")]
        public float[] rarityGold = { 500f, 1500f, 4000f };
        [Tooltip("Coins of the target rarity.")]
        [Min(0)] public int rarityCoins = 5;
        [Tooltip("Price of the reroll option as a share of keep and raise, Gold and coins (rounded up).")]
        [Range(0f, 1f)] public float rarityRerollShare = 0.5f;

        [Header("Pickups")]
        public CoinDrop coinPrefab;
        [Tooltip("What coin pickups land on.")]
        public LayerMask groundMask = ~0;
        [Tooltip("A new drop within this distance of a pickup of the same currency adds to it instead (m). 0 = never merge.")]
        [Min(0f)] public float coinMergeRadius = 2f;

        public float TierCurve(int tier) => Mathf.Pow(tierRate, Mathf.Max(1, tier) - 1);

        // Null for Boss: its loot table and definition decide.
        public float? GearChance(EnemyRank rank)
        {
            int i = (int)rank;
            if (rank == EnemyRank.Boss || gearChanceByRank == null || i >= gearChanceByRank.Length) return null;
            return gearChanceByRank[i];
        }

        public float GoldMultiplier(EnemyRank rank)
        {
            if (goldByRank == null || goldByRank.Length == 0) return 1f;
            return goldByRank[Mathf.Clamp((int)rank, 0, goldByRank.Length - 1)];
        }

        // Average Gold for a kill, before the spread.
        public float GoldFor(EnemyRank rank, int tier) => goldBase * GoldMultiplier(rank) * TierCurve(tier);

        // One kill's Gold with the spread, at least 1; 0 when the chance roll fails.
        public int RollGold(EnemyRank rank, int tier)
        {
            if (Random.value >= goldChance) return 0;
            float v = GoldFor(rank, tier) * Random.Range(1f - goldSpread, 1f + goldSpread);
            return v <= 0f ? 0 : Mathf.Max(1, Mathf.RoundToInt(v));
        }

        public int ChestGold(int tier) => Mathf.RoundToInt(chestGoldKills * GoldFor(EnemyRank.Minor, tier));

        public int ChestCoins(int deaths) => chestCoins + (deaths == 0 ? deathlessExtraCoins : 0);

        // Coin of the best rarity the table can drop at the tier; null when that is Common.
        public CurrencySO ChestCoin(LootTableSO table, int tier)
        {
            if (table == null || currencies == null) return null;
            var odds = new float[5];
            table.Odds(tier, odds);
            int best = 0;
            for (int i = odds.Length - 1; i > 0; i--) if (odds[i] > 0f) { best = i; break; }
            var r = (Rarity)best;
            if (r == Rarity.Mythic && !table.HasMythicItems()) r = table.MythicFallback(tier);
            return currencies.CoinFor(r);
        }

        // What scrapping returns: Gold, plus coins of the item's rarity (none for Common).
        public struct ScrapReturn
        {
            public int gold;
            public CurrencySO coin;
            public int coins;
        }

        public float RarityMultiplier(Rarity r)
        {
            if (rarityMultiplier == null || rarityMultiplier.Length == 0) return 1f;
            return rarityMultiplier[Mathf.Clamp((int)r, 0, rarityMultiplier.Length - 1)];
        }

        // Weapons and armor; an empty return for anything else.
        public ScrapReturn ScrapValue(object item)
        {
            var ret = new ScrapReturn();
            Rarity rarity;
            int level;
            IReadOnlyList<AffixRoll> affixes;
            if (item is WeaponInstance w) { rarity = w.Rarity; level = w.ItemLevel; affixes = w.Affixes; }
            else if (item is ArmorInstance a) { rarity = a.Rarity; level = a.ItemLevel; affixes = a.Affixes; }
            else return ret;

            ret.gold = ScrapGold(rarity, level);
            ret.coin = currencies != null ? currencies.CoinFor(rarity) : null;
            if (ret.coin != null)
            {
                int greater = 0;
                if (affixes != null) foreach (var r in affixes) if (r != null && r.greater) greater++;
                ret.coins = scrapCoins + greater * scrapCoinsPerGreater;
            }
            return ret;
        }

        // Gold for scrapping an item of this rarity and level.
        public int ScrapGold(Rarity r, int level) => Mathf.Max(1, Mathf.RoundToInt(scrapGoldBase * TierCurve(level) * RarityMultiplier(r)));

        // Gold to raise an item of this rarity one level from the given level.
        public int UpgradeGold(Rarity r, int level) => Mathf.Max(1, Mathf.RoundToInt(upgradeGoldBase * TierCurve(level) * RarityMultiplier(r)));

        // Coins of the item's rarity per level; 0 for Common.
        public int UpgradeCoins(Rarity r) => currencies != null && currencies.CoinFor(r) != null ? upgradeCoins : 0;

        // Gold to raise an item at this level to the target rarity; 0 when the bench can't reach it.
        public int RarityGold(Rarity to, int level, bool reroll)
        {
            int i = (int)to - 1;
            if (rarityGold == null || i < 0 || i >= rarityGold.Length) return 0;
            return Mathf.Max(1, Mathf.CeilToInt(rarityGold[i] * TierCurve(level) * (reroll ? rarityRerollShare : 1f)));
        }

        public int RarityCoins(bool reroll) => rarityCoins <= 0 ? 0 : reroll ? Mathf.Max(1, Mathf.CeilToInt(rarityCoins * rarityRerollShare)) : rarityCoins;

        // "+42 Gold, +1 Rare Coin".
        public string Describe(ScrapReturn r)
        {
            string gold = currencies != null && currencies.gold != null ? currencies.gold.DisplayName : "Gold";
            string s = "+" + PlayerWallet.Abbreviate(r.gold) + " " + gold;
            if (r.coin != null && r.coins > 0) s += ", +" + r.coins + " " + r.coin.DisplayName;
            return s;
        }

        // Spawns a pickup carrying the amount, or adds it to a nearby one of the same currency; null when there is nothing to drop.
        public CoinDrop SpawnCoins(Vector3 position, CurrencySO currency, int amount)
        {
            if (currency == null || amount <= 0) return null;
            if (coinPrefab == null) { Debug.LogWarning($"[Economy] {name} has no coin prefab; run FPS0/Economy/Setup Economy."); return null; }
            var at = Physics.Raycast(position + Vector3.up, Vector3.down, out var hit, 6f, groundMask, QueryTriggerInteraction.Ignore) ? hit.point : position;

            var near = NearestCoin(at, currency);
            if (near != null) { near.Add(amount); return near; }

            var drop = PickupPool.Get(coinPrefab, at, Quaternion.Euler(0f, Random.Range(0f, 360f), 0f));
            drop.Init(currency, amount);
            return drop;
        }

        // Nearest pickup of this currency inside the merge radius that can still take more
        private CoinDrop NearestCoin(Vector3 at, CurrencySO currency)
        {
            if (coinMergeRadius <= 0f) return null;
            CoinDrop best = null;
            float bestSq = coinMergeRadius * coinMergeRadius;
            var live = CoinDrop.Live;
            for (int i = 0; i < live.Count; i++)
            {
                var c = live[i];
                if (c == null || c.Currency != currency || !c.CanMerge) continue;
                float sq = (c.transform.position - at).sqrMagnitude;
                if (sq <= bestSq) { bestSq = sq; best = c; }
            }
            return best;
        }
    }
}
