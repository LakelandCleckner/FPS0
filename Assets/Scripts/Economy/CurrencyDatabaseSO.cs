using System;
using System.Collections.Generic;
using UnityEngine;
using Combat.Perks;

namespace Combat.Economy
{
    // Every currency, Gold, and the coin for each rarity. Built by Setup Economy.
    [CreateAssetMenu(fileName = "CurrencyDatabase", menuName = "Combat/Economy/Currency Database")]
    public class CurrencyDatabaseSO : ScriptableObject
    {
        [Serializable]
        public class RarityCoin
        {
            public Rarity rarity;
            public CurrencySO coin;
        }

        public CurrencySO gold;
        [Tooltip("Uncommon and up; Common has no coin.")]
        public List<RarityCoin> rarityCoins = new List<RarityCoin>();
        [Tooltip("Every currency, Gold and the coins included.")]
        public List<CurrencySO> currencies = new List<CurrencySO>();

        // Null for Common or a rarity without a coin.
        public CurrencySO CoinFor(Rarity rarity)
        {
            if (rarity == Rarity.Common) return null;
            foreach (var r in rarityCoins)
                if (r != null && r.rarity == rarity) return r.coin;
            return null;
        }

        // Currencies by sort order, then name.
        public List<CurrencySO> Sorted()
        {
            var list = new List<CurrencySO>();
            foreach (var c in currencies) if (c != null && !list.Contains(c)) list.Add(c);
            list.Sort((a, b) => a.sortOrder != b.sortOrder ? a.sortOrder.CompareTo(b.sortOrder) : string.CompareOrdinal(a.name, b.name));
            return list;
        }
    }
}
