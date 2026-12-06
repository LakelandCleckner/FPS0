using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using Combat.Loot;
using Combat.Perks;
using Combat.Runs;
using static Combat.Progression.EditorTools.LabGui;

namespace Combat.Progression.EditorTools
{
    // Loot tables (rarity bands, odds by tier, simulated drops) and the economy (values and a per-tier run table).
    public partial class LootEconomyLabWindow : EditorWindow
    {
        private const string RunSettingsPath = "Assets/GameData/Runs/RunSettings.asset";
        private const int OddsTiers = 50;
        private static readonly string[] Tabs = { "Loot", "Economy" };

        private int tab;
        private Vector2 scroll;

        private LootTableSO table;
        private int simTier = 10;
        private int simRolls = 1000;
        private readonly SortedDictionary<int, int> simLevels = new SortedDictionary<int, int>();
        private readonly Dictionary<Rarity, int> simRarity = new Dictionary<Rarity, int>();
        private readonly float[] lootOdds = new float[LootProgressionSO.RarityCount];
        private Vector2 oddsScroll;
        private bool gatesOpen = true;
        private SerializedObject gatesSo, tableSo;
        private LootTableSO mythicTable;
        private bool mythicItems;

        [MenuItem("FPS0/Progression/Loot & Economy Lab", priority = 711)]
        private static void Open() => GetWindow<LootEconomyLabWindow>("Loot & Economy Lab");

        // Opens the Loot tab on a table and simulates its drops at the tier.
        public static void Open(LootTableSO lootTable, int tier)
        {
            var w = GetWindow<LootEconomyLabWindow>("Loot & Economy Lab");
            w.tab = 0;
            w.table = lootTable;
            w.simTier = Mathf.Max(1, tier);
            if (lootTable != null) w.Simulate();
            w.Repaint();
        }

        private void OnFocus() => ecoDirty = true;

        private void OnGUI()
        {
            tab = GUILayout.Toolbar(tab, Tabs);
            scroll = EditorGUILayout.BeginScrollView(scroll);
            switch (tab)
            {
                case 0: LootTab(); break;
                case 1: EconomyTab(); break;
            }
            EditorGUILayout.EndScrollView();
        }

        // Whether the table can drop a hand-made Mythic; cached, since empty pools scan the project.
        private bool MythicItems()
        {
            if (mythicTable != table) { mythicTable = table; mythicItems = table != null && table.HasMythicItems(); }
            return mythicItems;
        }

        private void LootTab()
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                table = (LootTableSO)EditorGUILayout.ObjectField("Loot table", table, typeof(LootTableSO), false);
                var rs = AssetDatabase.LoadAssetAtPath<RunSettingsSO>(RunSettingsPath);
                using (new EditorGUI.DisabledScope(rs == null || rs.enemyLoot == null))
                    if (GUILayout.Button("Enemy", GUILayout.Width(60))) { table = rs.enemyLoot; ClearSim(); }
                using (new EditorGUI.DisabledScope(rs == null || rs.chestLoot == null))
                    if (GUILayout.Button("Chest", GUILayout.Width(60))) { table = rs.chestLoot; ClearSim(); }
            }
            if (table == null) { EditorGUILayout.HelpBox("Pick a loot table, or Enemy or Chest from the run settings.", MessageType.None); return; }
            EditorGUILayout.LabelField(Describe(table), EditorStyles.wordWrappedMiniLabel);

            EditorGUILayout.Space();
            Gates(table.progression);
            EditorGUILayout.Space();
            OddsByTier();
            EditorGUILayout.Space();
            SimulateSection();
        }

        private string Describe(LootTableSO t)
        {
            string tier = t.tier > 0 ? $"Always rolls at tier {t.tier}." : "Rolls at the current tier.";
            if (t.progression == null) return tier + " No rarity bands: the same rarity odds at every tier.";
            string bonus = t.gateTierBonus > 0 ? $", read {t.gateTierBonus} tiers higher" : "";
            if (t.topRarityBoost != 1f) bonus += $", best rarity x{t.topRarityBoost:0.##}";
            string mythic = MythicItems() ? "" : " No Mythic items, so Mythic rolls drop the best rarity below it.";
            return $"{tier} Rarity from the bands in {t.progression.name}{bonus}; item level stays at the tier.{mythic}";
        }

        // ------------------------------------------------------------------ bands

        private void Gates(LootProgressionSO gates)
        {
            if (gates == null) return;
            if (gatesSo == null || gatesSo.targetObject != gates) gatesSo = new SerializedObject(gates);
            if (tableSo == null || tableSo.targetObject != table) tableSo = new SerializedObject(table);
            gatesOpen = EditorGUILayout.Foldout(gatesOpen, "Rarity bands (" + gates.name + ", shared)", true);
            if (!gatesOpen) return;

            const float w = 62f;
            gatesSo.Update();
            tableSo.Update();
            var list = gatesSo.FindProperty("bands");
            var scale = tableSo.FindProperty("bandScale");
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label("", GUILayout.Width(80));
                foreach (var h in new[] { "Unlocks", "Peak from", "Peak to", "Gone by", "Peak weight", "x " + table.name })
                    GUILayout.Label(h, EditorStyles.miniBoldLabel, GUILayout.Width(h.StartsWith("x ") ? 120f : w));
            }
            string[] scaleNames = { "common", "uncommon", "rare", "legendary", "mythic" };
            for (int i = 0; i < list.arraySize && i < LootProgressionSO.RarityCount; i++)
            {
                var b = list.GetArrayElementAtIndex(i);
                using (new EditorGUILayout.HorizontalScope())
                {
                    ColoredLabel(((Rarity)i).ToString(), RarityColors[i], EditorStyles.boldLabel, 80f);
                    var unlock = b.FindPropertyRelative("unlock");
                    var from = b.FindPropertyRelative("peakFrom");
                    var to = b.FindPropertyRelative("peakTo");
                    var gone = b.FindPropertyRelative("goneBy");
                    var weight = b.FindPropertyRelative("peakWeight");
                    var band = new LootProgressionSO.Band
                    {
                        unlock = EditorGUILayout.IntField(unlock.intValue, GUILayout.Width(w)),
                        peakFrom = EditorGUILayout.IntField(from.intValue, GUILayout.Width(w)),
                        peakTo = EditorGUILayout.IntField(to.intValue, GUILayout.Width(w)),
                        goneBy = Mathf.Max(0, EditorGUILayout.IntField(gone.intValue, GUILayout.Width(w))),
                        peakWeight = EditorGUILayout.FloatField(weight.floatValue, GUILayout.Width(w))
                    };
                    band = LootProgressionSO.Clean(band);
                    unlock.intValue = band.unlock;
                    from.intValue = band.peakFrom;
                    to.intValue = band.peakTo;
                    gone.intValue = band.goneBy;
                    weight.floatValue = band.peakWeight;
                    var m = scale.FindPropertyRelative(scaleNames[i]);
                    m.floatValue = Mathf.Max(0f, EditorGUILayout.FloatField(m.floatValue, GUILayout.Width(120f)));
                }
            }
            var boost = tableSo.FindProperty("topRarityBoost");
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label("Best rarity boost", GUILayout.Width(80f + w * 5f + 16f));
                boost.floatValue = Mathf.Max(0f, EditorGUILayout.FloatField(boost.floatValue, GUILayout.Width(120f)));
            }
            EditorGUILayout.LabelField("Gone by 0 = stays at its peak. The bands are shared by every table that uses them; the last column is this table's multiplier (0 = never drops here).", EditorStyles.wordWrappedMiniLabel);
            gatesSo.ApplyModifiedProperties();
            tableSo.ApplyModifiedProperties();
        }

        // ------------------------------------------------------------------ odds by tier

        private void OddsByTier()
        {
            EditorGUILayout.LabelField("Odds by tier", EditorStyles.boldLabel);
            const float tierW = 50f, colW = 54f, topW = 80f;
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label("Tier", EditorStyles.miniBoldLabel, GUILayout.Width(tierW));
                for (int i = 0; i < LootProgressionSO.RarityCount; i++) ColoredLabel(((Rarity)i).ToString(), RarityColors[i], EditorStyles.miniBoldLabel, colW);
                GUILayout.Label("Most common", EditorStyles.miniBoldLabel, GUILayout.Width(topW));
            }

            var gates = table.progression;
            oddsScroll = EditorGUILayout.BeginScrollView(oddsScroll, GUILayout.Height(260));
            for (int t = 1; t <= OddsTiers; t++)
            {
                Odds(t, lootOdds);
                int top = 0;
                for (int i = 1; i < lootOdds.Length; i++) if (lootOdds[i] > lootOdds[top]) top = i;
                var rect = EditorGUILayout.BeginHorizontal();
                // Tinted where a rarity unlocks (stronger) or starts or ends its peak.
                var step = Step(gates, table.GateTier(t));
                if (step.color.a > 0f) EditorGUI.DrawRect(rect, step.color);
                GUILayout.Label("T" + t, GUILayout.Width(tierW));
                for (int i = 0; i < lootOdds.Length; i++)
                {
                    string text = lootOdds[i] <= 0f ? "-" : lootOdds[i] < 0.01f ? "<1%" : Mathf.RoundToInt(lootOdds[i] * 100f) + "%";
                    ColoredLabel(text, lootOdds[i] > 0f ? RarityColors[i] : Color.gray, i == top ? EditorStyles.boldLabel : EditorStyles.label, colW);
                }
                ColoredLabel(((Rarity)top).ToString(), RarityColors[top], EditorStyles.boldLabel, topW);
                GUILayout.Label(step.note, EditorStyles.miniLabel);
                EditorGUILayout.EndHorizontal();
            }
            EditorGUILayout.EndScrollView();
        }

        private static (Color color, string note) Step(LootProgressionSO gates, int gateTier)
        {
            if (gates == null || gates.bands == null) return (Color.clear, "");
            var notes = new List<string>();
            bool unlock = false;
            for (int i = 0; i < gates.bands.Length && i < LootProgressionSO.RarityCount; i++)
            {
                var b = gates.bands[i];
                if (i > 0 && b.unlock == gateTier) { notes.Add((Rarity)i + " unlocks"); unlock = true; }
                if (b.peakFrom == gateTier && b.peakFrom != b.unlock) notes.Add((Rarity)i + " peaks");
                if (b.goneBy > 0 && b.peakTo + 1 == gateTier) notes.Add((Rarity)i + " fades");
                if (b.goneBy > 0 && b.goneBy == gateTier) notes.Add("no " + (Rarity)i);
            }
            if (notes.Count == 0) return (Color.clear, "");
            return (new Color(1f, 1f, 1f, unlock ? 0.12f : 0.05f), string.Join(", ", notes));
        }

        // The table's odds at a tier, with Mythic moved to its fallback when there are no Mythic items.
        private void Odds(int tier, float[] into)
        {
            table.Odds(tier, into);
            if (into[4] > 0f && !MythicItems())
            {
                into[(int)table.MythicFallback(tier)] += into[4];
                into[4] = 0f;
            }
        }

        // ------------------------------------------------------------------ simulate

        private void SimulateSection()
        {
            EditorGUILayout.LabelField("Simulate", EditorStyles.boldLabel);
            using (new EditorGUI.DisabledScope(table.tier > 0))
                simTier = Mathf.Max(1, EditorGUILayout.IntField(table.tier > 0 ? "Tier (table's own)" : "Tier", table.tier > 0 ? table.tier : simTier));
            simRolls = Mathf.Clamp(EditorGUILayout.IntField("Drops", simRolls), 1, 100000);
            int atTier = table.tier > 0 ? table.tier : simTier;
            if (GUILayout.Button($"Simulate {simRolls} drops at tier {atTier}")) Simulate();

            if (simLevels.Count == 0) return;
            int total = 0;
            foreach (var kv in simRarity) total += kv.Value;
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Item level", EditorStyles.boldLabel);
            int most = 1;
            foreach (var kv in simLevels) most = Mathf.Max(most, kv.Value);
            foreach (var kv in simLevels) Bar("Lv " + kv.Key, kv.Value, most, total, -1f);

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Rarity (simulated, expected)", EditorStyles.boldLabel);
            Odds(atTier, lootOdds);
            most = 1;
            foreach (var kv in simRarity) most = Mathf.Max(most, kv.Value);
            foreach (Rarity r in System.Enum.GetValues(typeof(Rarity)))
            {
                simRarity.TryGetValue(r, out int n);
                if (n > 0 || lootOdds[(int)r] > 0f) Bar(r.ToString(), n, most, total, lootOdds[(int)r]);
            }
        }

        private void ClearSim()
        {
            simLevels.Clear();
            simRarity.Clear();
        }

        // Rolls like a drop does: the gated rarity, Mythic falling back without Mythic items, then the item level.
        private void Simulate()
        {
            ClearSim();
            int atTier = table.tier > 0 ? table.tier : simTier;
            mythicTable = null;
            bool hasMythic = MythicItems();
            for (int i = 0; i < simRolls; i++)
            {
                var r = table.RollRarity(atTier);
                if (r == Rarity.Mythic && !hasMythic) r = table.MythicFallback(atTier);
                int lv = table.RollLevel(r, atTier);
                simLevels[lv] = simLevels.TryGetValue(lv, out int a) ? a + 1 : 1;
                simRarity[r] = simRarity.TryGetValue(r, out int b) ? b + 1 : 1;
            }
        }
    }
}
