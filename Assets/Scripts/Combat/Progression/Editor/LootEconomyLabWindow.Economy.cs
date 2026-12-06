using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using Combat.Economy;
using Combat.Enemies;
using Combat.Loot;
using Combat.Perks;
using Combat.Runs;
using static Combat.Progression.EditorTools.LabGui;

namespace Combat.Progression.EditorTools
{
    // Economy tab: economy values, and per tier what a run earns against what upgrades cost.
    public partial class LootEconomyLabWindow
    {
        private const string EconomyPath = "Assets/GameData/Economy/EconomySettings.asset";
        private static readonly string[] MixRanks = { "Minor", "Major", "Elite", "Miniboss" };

        private struct EcoRow
        {
            public int tier, upGold, upCoins, best;
            public float gold, gear, scrap, coins, runs;
            public bool coinBound;
        }

        private EconomySettingsSO economy;
        private SerializedObject economySo;
        private bool economyValuesOpen = true;
        private readonly float[] rankMix = { 80f, 15f, 5f, 0f };
        private bool ecoDeathless;
        private Rarity ecoRarity = Rarity.Rare;
        private int ecoFrom = 1, ecoTo = 50, ecoStep = 1;
        private readonly float[] ecoEnemyOdds = new float[LootProgressionSO.RarityCount];
        private readonly float[] ecoChestOdds = new float[LootProgressionSO.RarityCount];
        private readonly float[] ecoDrops = new float[LootProgressionSO.RarityCount];
        private LootTableSO ecoEnemyTable, ecoChestTable;
        private bool ecoEnemyMythic, ecoChestMythic;

        // The table is built only when an input or one of the assets it reads changes.
        private readonly List<EcoRow> ecoRows = new List<EcoRow>();
        private bool ecoDirty = true;
        private long ecoStamp = -1;
        private string ecoProblem, ecoSummary, ecoCoinName;

        private void EconomyTab()
        {
            var rs = AssetDatabase.LoadAssetAtPath<RunSettingsSO>(RunSettingsPath);
            var e = rs != null && rs.economy != null ? rs.economy : AssetDatabase.LoadAssetAtPath<EconomySettingsSO>(EconomyPath);
            // Rebuilt after a domain reload too, which keeps the asset field but drops the SerializedObject.
            if (e != economy || (e != null && (economySo == null || economySo.targetObject != e)))
            {
                economy = e;
                economySo = e != null ? new SerializedObject(e) : null;
                ecoDirty = true;
            }
            if (economy == null) { EditorGUILayout.HelpBox("No economy settings. Run FPS0/Economy/Setup Economy.", MessageType.Warning); return; }
            if (rs == null) { EditorGUILayout.HelpBox("No run settings. Run FPS0/Runs/Setup Runs.", MessageType.Warning); return; }

            EditorGUI.BeginChangeCheck();
            EconomyValues();
            EditorGUILayout.Space();
            EconomyInputs();
            if (EditorGUI.EndChangeCheck()) ecoDirty = true;

            long stamp = EconomyStamp(rs);
            if (ecoDirty || stamp != ecoStamp)
            {
                ecoDirty = false;
                ecoStamp = stamp;
                BuildEconomyRows(rs);
            }
            EconomyTable();
        }

        // Changes when any asset the table reads is edited or undone.
        private long EconomyStamp(RunSettingsSO rs)
        {
            long s = EditorUtility.GetDirtyCount(economy) + EditorUtility.GetDirtyCount(rs);
            if (rs.bossTier != null) s += EditorUtility.GetDirtyCount(rs.bossTier);
            foreach (var t in new[] { rs.enemyLoot, rs.chestLoot })
            {
                if (t == null) continue;
                s += EditorUtility.GetDirtyCount(t);
                if (t.progression != null) s += EditorUtility.GetDirtyCount(t.progression);
            }
            return s;
        }

        // ------------------------------------------------------------------ values

        private void EconomyValues()
        {
            economyValuesOpen = EditorGUILayout.Foldout(economyValuesOpen, "Economy values (" + economy.name + ")", true, EditorStyles.foldoutHeader);
            if (!economyValuesOpen) return;
            economySo.Update();
            var p = economySo.GetIterator();
            bool enter = true;
            while (p.NextVisible(enter))
            {
                enter = false;
                if (p.name == "m_Script" || p.name == "currencies" || p.name == "coinPrefab" || p.name == "groundMask") continue;
                EditorGUILayout.PropertyField(p, true);
            }
            economySo.ApplyModifiedProperties();
        }

        // ------------------------------------------------------------------ table

        private void EconomyInputs()
        {
            EditorGUILayout.LabelField("Per run by tier", EditorStyles.boldLabel);
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.PrefixLabel("Enemy mix (%)");
                for (int i = 0; i < rankMix.Length; i++)
                {
                    GUILayout.Label(MixRanks[i], GUILayout.Width(58));
                    rankMix[i] = Mathf.Max(0f, EditorGUILayout.FloatField(rankMix[i], GUILayout.Width(40)));
                }
                GUILayout.FlexibleSpace();
            }
            ecoDeathless = EditorGUILayout.Toggle("Deathless", ecoDeathless);
            ecoRarity = (Rarity)EditorGUILayout.EnumPopup("Upgrade rarity", ecoRarity);
            Range("Tiers", ref ecoFrom, ref ecoTo, ref ecoStep);
        }

        private void BuildEconomyRows(RunSettingsSO rs)
        {
            ecoRows.Clear();
            ecoProblem = null;

            // Per kill averages over the mix; Gold is at tier 1 and scaled per row.
            float mix = 0f, progress = 0f, gold = 0f, gear = 0f;
            float tableChance = rs.enemyLoot != null ? rs.enemyLoot.dropChance : 0f;
            for (int i = 0; i < rankMix.Length; i++)
            {
                var rank = (EnemyRank)i;
                mix += rankMix[i];
                progress += rankMix[i] * rs.ProgressFor(rank);
                gold += rankMix[i] * economy.GoldFor(rank, 1);
                gear += rankMix[i] * (economy.GearChance(rank) ?? tableChance);
            }
            if (mix <= 0f || progress <= 0f) { ecoProblem = "Set an enemy mix that fills the progress bar."; return; }
            progress /= mix;
            gold = gold / mix * economy.goldChance;
            gear /= mix;
            float kills = rs.progressTarget / progress;
            float bossGear = BossGear(rs);
            int deaths = ecoDeathless ? 0 : 1;
            int chestGear = rs.chestLoot != null ? rs.ChestDrops(deaths) : 0;
            ecoSummary = $"{kills:0.#} to fill the bar, then one boss ({bossGear:0.#} gear) and the chest ({chestGear} gear)";

            var db = economy.currencies;
            var coin = db != null ? db.CoinFor(ecoRarity) : null;
            ecoCoinName = coin != null ? coin.DisplayName : "no coin";
            bool enemyMythic = EcoMythic(rs.enemyLoot, ref ecoEnemyTable, ref ecoEnemyMythic);
            bool chestMythic = EcoMythic(rs.chestLoot, ref ecoChestTable, ref ecoChestMythic);
            float bossGold = economy.goldChance * economy.GoldFor(EnemyRank.Boss, 1);

            for (int t = ecoFrom; t <= ecoTo; t += ecoStep)
            {
                TableOdds(rs.enemyLoot, t, enemyMythic, ecoEnemyOdds);
                TableOdds(rs.chestLoot, t, chestMythic, ecoChestOdds);
                var row = new EcoRow { tier = t };
                float enemyGear = kills * gear + bossGear;
                int chestBest = 0;
                for (int i = 0; i < ecoDrops.Length; i++)
                {
                    ecoDrops[i] = enemyGear * ecoEnemyOdds[i] + chestGear * ecoChestOdds[i];
                    row.scrap += ecoDrops[i] * ExpectedScrapGold(economy, (Rarity)i, t);
                    if (ecoDrops[i] > 0f) row.best = i;
                    if (ecoChestOdds[i] > 0f) chestBest = i;
                }
                row.gold = (kills * gold + bossGold) * economy.TierCurve(t) + economy.ChestGold(t);
                row.gear = enemyGear + chestGear;

                // Chest coin: the best rarity the chest can drop, read from the odds with Mythic already moved.
                if (coin != null)
                {
                    row.coins = ecoDrops[(int)ecoRarity] * economy.scrapCoins;
                    if (rs.chestLoot != null && db.CoinFor((Rarity)chestBest) == coin) row.coins += economy.ChestCoins(deaths);
                }

                row.upGold = economy.UpgradeGold(ecoRarity, t);
                row.upCoins = economy.UpgradeCoins(ecoRarity);
                float runsGold = row.upGold / Mathf.Max(1f, row.gold + row.scrap);
                float runsCoins = row.upCoins <= 0 ? 0f : row.coins > 0f ? row.upCoins / row.coins : float.PositiveInfinity;
                row.coinBound = runsCoins > runsGold;
                row.runs = row.coinBound ? runsCoins : runsGold;
                ecoRows.Add(row);
            }
        }

        private void EconomyTable()
        {
            if (ecoProblem != null) { EditorGUILayout.HelpBox(ecoProblem, MessageType.Warning); return; }
            EditorGUILayout.LabelField("Kills per run", ecoSummary);

            const float tierW = 40f, numW = 62f, wideW = 96f;
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label("Tier", EditorStyles.miniBoldLabel, GUILayout.Width(tierW));
                GUILayout.Label("Gold", EditorStyles.miniBoldLabel, GUILayout.Width(numW));
                GUILayout.Label("Gear", EditorStyles.miniBoldLabel, GUILayout.Width(numW));
                GUILayout.Label("Scrap Gold", EditorStyles.miniBoldLabel, GUILayout.Width(numW));
                GUILayout.Label(ecoCoinName, EditorStyles.miniBoldLabel, GUILayout.Width(wideW));
                GUILayout.Label("Upgrade", EditorStyles.miniBoldLabel, GUILayout.Width(wideW));
                GUILayout.Label("Runs", EditorStyles.miniBoldLabel, GUILayout.Width(wideW));
                for (int r = 1; r <= 3; r++) ColoredLabel("To " + (Rarity)r, RarityColors[r], EditorStyles.miniBoldLabel, numW + 8f);
            }

            foreach (var row in ecoRows)
                using (new EditorGUILayout.HorizontalScope())
                {
                    GUILayout.Label("T" + row.tier, GUILayout.Width(tierW));
                    GUILayout.Label(PlayerWallet.Abbreviate((long)row.gold), GUILayout.Width(numW));
                    GUILayout.Label(row.gear.ToString("0.#"), GUILayout.Width(numW));
                    GUILayout.Label(PlayerWallet.Abbreviate((long)row.scrap), GUILayout.Width(numW));
                    GUILayout.Label(ecoRarity != Rarity.Common ? row.coins.ToString("0.##") : "-", GUILayout.Width(wideW));
                    GUILayout.Label(PlayerWallet.Abbreviate(row.upGold) + (row.upCoins > 0 ? " + " + row.upCoins : ""), GUILayout.Width(wideW));
                    string runs = float.IsInfinity(row.runs) ? "never" : row.runs.ToString("0.##");
                    ColoredLabel(runs + (row.coinBound ? " (coins)" : ""), row.coinBound ? Warn : Good, EditorStyles.label, wideW);
                    for (int r = 1; r <= 3; r++)
                        GUILayout.Label(r <= row.best ? PlayerWallet.Abbreviate(economy.RarityGold((Rarity)r, row.tier, false)) : "-", GUILayout.Width(numW + 8f));
                }

            EditorGUILayout.LabelField(
                "Gold counts the kills, the boss and the chest. Scrap assumes every drop is scrapped, without the coins for greater affixes. " +
                $"The coin column is {ecoCoinName} per run from the chest and from scrapping. Upgrade is one level of a {ecoRarity} item at item level = tier; " +
                "Runs counts run Gold plus scrap Gold, or coins when they run out first. Rarity raises are keep and raise prices at item level = tier, " +
                $"plus {economy.RarityCoins(false)} coins of the target rarity; - = that rarity doesn't drop at the tier yet. Boss drops use the enemy table's odds.",
                EditorStyles.wordWrappedMiniLabel);
        }

        // Expected gear from the run boss: its first drop (always, or at the table's chance) and extra rolls.
        private static float BossGear(RunSettingsSO rs)
        {
            var layer = rs.bossTier;
            var table = layer != null && layer.lootTable != null ? layer.lootTable : rs.enemyLoot;
            if (table == null) return 0f;
            float chance = table.dropChance;
            bool guaranteed = layer != null && layer.guaranteedDrop;
            int extra = layer != null ? layer.extraDrops : 0;
            return (guaranteed ? 1f : chance) + extra * chance;
        }

        // Whether a table can drop a hand-made Mythic; cached, since empty pools scan the project.
        private static bool EcoMythic(LootTableSO t, ref LootTableSO cached, ref bool has)
        {
            if (cached != t) { cached = t; has = t != null && t.HasMythicItems(); }
            return has;
        }

        // A table's odds at a tier, Mythic moved to its fallback without Mythic items; all 0 without a table.
        private static void TableOdds(LootTableSO t, int tier, bool hasMythic, float[] into)
        {
            for (int i = 0; i < into.Length; i++) into[i] = 0f;
            if (t == null) return;
            t.Odds(tier, into);
            if (into[4] > 0f && !hasMythic)
            {
                into[(int)t.MythicFallback(tier)] += into[4];
                into[4] = 0f;
            }
        }

        // Average scrap Gold of a drop of this rarity at the tier, over the item levels it can roll.
        private static float ExpectedScrapGold(EconomySettingsSO e, Rarity r, int tier)
        {
            int n = LootTableSO.LevelBand + 1;
            float sum = 0f;
            for (int a = 0; a < n; a++)
                for (int b = 0; b < n; b++)
                {
                    int below = r == Rarity.Rare ? Mathf.Min(a, b) : r > Rarity.Rare ? 0 : a;
                    sum += e.ScrapGold(r, ItemScaling.Clamp(tier - below));
                }
            return sum / (n * n);
        }
    }
}
