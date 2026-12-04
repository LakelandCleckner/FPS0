using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;
using Combat.Perks;
using Combat.Progression;
using Combat.Runs;

namespace Combat.Economy
{
    // Wallet debug commands. Public so tools can call them; keys come from the Debug input map.
    [RequireComponent(typeof(PlayerWallet))]
    public class WalletDebugKeys : MonoBehaviour
    {
        [Tooltip("Gold at tier 1; scaled by the tier curve.")]
        [Min(0)] [SerializeField] private int grantGold = 1000;
        [Tooltip("Of each rarity coin.")]
        [Min(0)] [SerializeField] private int grantCoins = 5;
        [Tooltip("Tier curve: Gold x rate^(tier - 1).")]
        [Min(1f)] [SerializeField] private float tierRate = 1.08f;

        private PlayerWallet wallet;
        private PlayerInputRouter input;
        private InputAction grant;

        private void Awake()
        {
            wallet = GetComponent<PlayerWallet>();
            input = PlayerInputRouter.For(this);
        }

        private void Update()
        {
            if (input == null) input = PlayerInputRouter.For(this);
            if (input == null) return;
            if (grant == null && !FindActions()) return;
            if (grant.WasPressedThisFrame()) Grant();
        }

        // Looked up by name so this compiles before the input wrapper regenerates.
        private bool FindActions()
        {
            grant = input.Inputs.asset.FindAction("Debug/GrantCurrency");
            if (grant != null) return true;
            Debug.LogWarning("[WalletDebug] GrantCurrency missing from the Debug input map.");
            enabled = false;
            return false;
        }

        // The run's tier during a run, else the next tier up; the scene tier without a RunManager.
        public static int GrantTier()
        {
            var run = RunManager.Active;
            if (run == null) return Mathf.Max(1, Tier.Current);
            return run.InRun || run.AwaitingExit ? Mathf.Max(1, run.RunTier) : run.HighestCleared + 1;
        }

        public void Grant()
        {
            var db = wallet.Database;
            if (db == null) { Debug.LogWarning("[WalletDebug] No currency database on the wallet; run FPS0/Economy/Setup Economy."); return; }

            int tier = GrantTier();
            int gold = (int)Mathf.Min(grantGold * Mathf.Pow(tierRate, tier - 1), int.MaxValue);
            wallet.Add(db.gold, gold);
            foreach (Rarity r in System.Enum.GetValues(typeof(Rarity)))
                wallet.Add(db.CoinFor(r), grantCoins);
            Debug.Log($"[WalletDebug] Granted tier {tier}: {Describe(wallet)}");
        }

        public void ClearWallet()
        {
            wallet.Clear();
            Debug.Log("[WalletDebug] Wallet cleared.");
        }

        public static string Describe(PlayerWallet w)
        {
            var sb = new StringBuilder();
            if (w.Database != null)
                foreach (var c in w.Database.Sorted())
                    sb.Append(sb.Length == 0 ? "" : ", ").Append(c.DisplayName).Append(' ').Append(w.Amount(c).ToString("N0", System.Globalization.CultureInfo.InvariantCulture));
            return sb.Length == 0 ? "empty" : sb.ToString();
        }
    }
}
