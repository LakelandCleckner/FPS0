using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace Combat.Economy
{
    // Currency amounts on the player. No cap; amounts stop at int.MaxValue instead of wrapping.
    public class PlayerWallet : MonoBehaviour
    {
        [SerializeField] private CurrencyDatabaseSO database;
        [Tooltip("Scrap values. Empty = scrapping is off.")]
        [SerializeField] private EconomySettingsSO economy;

        private readonly Dictionary<CurrencySO, int> amounts = new Dictionary<CurrencySO, int>();

        public event Action Changed;

        public CurrencyDatabaseSO Database => database;
        public EconomySettingsSO Economy => economy;
        public IReadOnlyDictionary<CurrencySO, int> Amounts => amounts;

        public int Amount(CurrencySO currency) => currency != null && amounts.TryGetValue(currency, out var v) ? v : 0;

        public bool CanAfford(CurrencySO currency, int amount) => amount <= 0 || Amount(currency) >= amount;

        public void Add(CurrencySO currency, int amount)
        {
            if (currency == null || amount <= 0) return;
            amounts[currency] = (int)Math.Min((long)Amount(currency) + amount, int.MaxValue);
            Changed?.Invoke();
        }

        // False and nothing taken when it can't be afforded.
        public bool Spend(CurrencySO currency, int amount)
        {
            if (amount <= 0) return true;
            if (currency == null || !CanAfford(currency, amount)) return false;
            Store(currency, Amount(currency) - amount);
            Changed?.Invoke();
            return true;
        }

        // Loading and tools.
        public void Set(CurrencySO currency, int amount)
        {
            if (currency == null || Amount(currency) == Mathf.Max(0, amount)) return;
            Store(currency, amount);
            Changed?.Invoke();
        }

        public void Clear()
        {
            if (amounts.Count == 0) return;
            amounts.Clear();
            Changed?.Invoke();
        }

        private void Store(CurrencySO currency, int amount)
        {
            if (amount > 0) amounts[currency] = amount;
            else amounts.Remove(currency);
        }

        // 9,999 and below in full, then 12.3K, 4.5M, 1.2B (rounded down).
        public static string Abbreviate(long value)
        {
            if (value < 0) return "-" + Abbreviate(-value);
            if (value < 10000) return value.ToString("N0", CultureInfo.InvariantCulture);
            if (value < 1000000) return Short(value, 1000.0, "K");
            if (value < 1000000000) return Short(value, 1000000.0, "M");
            return Short(value, 1000000000.0, "B");
        }

        private static string Short(long value, double unit, string suffix)
        {
            double v = Math.Floor(value / unit * 10.0) / 10.0;
            return v.ToString(v >= 100.0 ? "0" : "0.#", CultureInfo.InvariantCulture) + suffix;
        }
    }
}
