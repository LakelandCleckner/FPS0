using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using Combat.Loot;
using Combat.Perks;
using Combat.Runs;

namespace Combat.Progression.EditorTools
{
    // Loot tab: a table's rarity odds by tier, its rarity gates, and simulated drops.
    public partial class ProgressionLabWindow
    {
        private const int OddsTiers = 50;
        private static readonly string[] RarityLetters = { "C", "U", "R", "L", "M" };
        private static readonly Color[] RarityColors =
        {
            new Color(0.72f, 0.76f, 0.8f), new Color(0.42f, 0.82f, 0.45f), new Color(0.38f, 0.62f, 1f),
            new Color(0.72f, 0.45f, 1f), new Color(1f, 0.85f, 0.35f)
        };

        private LootTableSO table;
        private int simTier = 10;
        private int simRolls = 1000;
        private readonly SortedDictionary<int, int> simLevels = new SortedDictionary<int, int>();
        private readonly Dictionary<Rarity, int> simRarity = new Dictionary<Rarity, int>();
        private readonly float[] lootOdds = new float[LootProgressionSO.RarityCount];
        private Vector2 oddsScroll;
        private bool gatesOpen = true;
        private SerializedObject gatesSo;
        private LootTableSO mythicTable;
        private bool mythicItems;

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
            if (t.progression == null) return tier + " Not gated: the same rarity odds at every tier.";
            string bonus = t.gateTierBonus > 0 ? $", read {t.gateTierBonus} tiers higher (chest)" : "";
            string mythic = MythicItems() ? "" : " No Mythic items, so Mythic rolls drop the best rarity below it.";
            return $"{tier} Gated by {t.progression.name}{bonus}; item level stays at the tier.{mythic}";
        }

        // ------------------------------------------------------------------ gates

        private void Gates(LootProgressionSO gates)
        {
            if (gates == null) return;
            if (gatesSo == null || gatesSo.targetObject != gates) gatesSo = new SerializedObject(gates);
            gatesOpen = EditorGUILayout.Foldout(gatesOpen, "Rarity gates (" + gates.name + ")", true);
            if (!gatesOpen) return;

            gatesSo.Update();
            var list = gatesSo.FindProperty("gates");
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label("", GUILayout.Width(80));
                GUILayout.Label("Unlocks", EditorStyles.miniBoldLabel, GUILayout.Width(70));
                GUILayout.Label("Full weight", EditorStyles.miniBoldLabel, GUILayout.Width(70));
            }
            for (int i = 0; i < list.arraySize && i < LootProgressionSO.RarityCount; i++)
            {
                var g = list.GetArrayElementAtIndex(i);
                using (new EditorGUILayout.HorizontalScope())
                {
                    var old = GUI.contentColor;
                    GUI.contentColor = RarityColors[i];
                    GUILayout.Label(((Rarity)i).ToString(), EditorStyles.boldLabel, GUILayout.Width(80));
                    GUI.contentColor = old;
                    var unlock = g.FindPropertyRelative("unlock");
                    var full = g.FindPropertyRelative("full");
                    unlock.intValue = Mathf.Max(1, EditorGUILayout.IntField(unlock.intValue, GUILayout.Width(70)));
                    full.intValue = Mathf.Max(unlock.intValue, EditorGUILayout.IntField(full.intValue, GUILayout.Width(70)));
                }
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label("Common fade", GUILayout.Width(80));
                var start = gatesSo.FindProperty("commonFadeStart");
                var end = gatesSo.FindProperty("commonFadeEnd");
                start.intValue = Mathf.Max(1, EditorGUILayout.IntField(start.intValue, GUILayout.Width(70)));
                end.intValue = Mathf.Max(start.intValue, EditorGUILayout.IntField(end.intValue, GUILayout.Width(70)));
                GUILayout.Label("full weight up to, none from", EditorStyles.miniLabel);
            }
            gatesSo.ApplyModifiedProperties();
        }

        // ------------------------------------------------------------------ odds by tier

        private void OddsByTier()
        {
            EditorGUILayout.LabelField("Odds by tier", EditorStyles.boldLabel);
            const float tierW = 50f, colW = 54f;
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label("Tier", EditorStyles.miniBoldLabel, GUILayout.Width(tierW));
                for (int i = 0; i < RarityLetters.Length; i++) ColoredLabel(((Rarity)i).ToString(), RarityColors[i], EditorStyles.miniBoldLabel, colW);
            }

            var gates = table.progression;
            oddsScroll = EditorGUILayout.BeginScrollView(oddsScroll, GUILayout.Height(260));
            for (int t = 1; t <= OddsTiers; t++)
            {
                Odds(t, lootOdds);
                int best = 0;
                for (int i = lootOdds.Length - 1; i > 0; i--) if (lootOdds[i] > 0f) { best = i; break; }
                var rect = EditorGUILayout.BeginHorizontal();
                // Tinted where a rarity unlocks (stronger) or reaches full weight.
                var step = Step(gates, table.GateTier(t));
                if (step.color.a > 0f) EditorGUI.DrawRect(rect, step.color);
                GUILayout.Label("T" + t, GUILayout.Width(tierW));
                for (int i = 0; i < lootOdds.Length; i++)
                {
                    string text = lootOdds[i] <= 0f ? "-" : lootOdds[i] < 0.01f ? "<1%" : Mathf.RoundToInt(lootOdds[i] * 100f) + "%";
                    ColoredLabel(text, lootOdds[i] > 0f ? RarityColors[i] : Color.gray, i == best ? EditorStyles.boldLabel : EditorStyles.label, colW);
                }
                GUILayout.Label(step.note, EditorStyles.miniLabel);
                EditorGUILayout.EndHorizontal();
            }
            EditorGUILayout.EndScrollView();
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

        private static (Color color, string note) Step(LootProgressionSO gates, int gateTier)
        {
            if (gates == null || gates.gates == null) return (Color.clear, "");
            var notes = new List<string>();
            bool unlock = false;
            for (int i = 0; i < gates.gates.Length && i < LootProgressionSO.RarityCount; i++)
            {
                var g = gates.gates[i];
                if (i > 0 && g.unlock == gateTier) { notes.Add((Rarity)i + " unlocks"); unlock = true; }
                if (i > 0 && g.full == gateTier && g.full != g.unlock) notes.Add((Rarity)i + " full");
            }
            if (gateTier == gates.commonFadeStart + 1) notes.Add("Commons fade");
            if (gateTier == gates.commonFadeEnd) notes.Add("no Commons");
            if (notes.Count == 0) return (Color.clear, "");
            return (new Color(1f, 1f, 1f, unlock ? 0.12f : 0.05f), string.Join(", ", notes));
        }

        private static void ColoredLabel(string text, Color color, GUIStyle style, float width)
        {
            var old = GUI.contentColor;
            GUI.contentColor = color;
            GUILayout.Label(text, style, GUILayout.Width(width));
            GUI.contentColor = old;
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
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Item level", EditorStyles.boldLabel);
            int most = 1;
            foreach (var kv in simLevels) most = Mathf.Max(most, kv.Value);
            foreach (var kv in simLevels) Bar("Lv " + kv.Key, kv.Value, most, -1f);

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Rarity (simulated, expected)", EditorStyles.boldLabel);
            Odds(atTier, lootOdds);
            most = 1;
            foreach (var kv in simRarity) most = Mathf.Max(most, kv.Value);
            foreach (Rarity r in System.Enum.GetValues(typeof(Rarity)))
            {
                simRarity.TryGetValue(r, out int n);
                if (n > 0 || lootOdds[(int)r] > 0f) Bar(r.ToString(), n, most, lootOdds[(int)r]);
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

        // expected < 0 = no expected column.
        private void Bar(string label, int count, int most, float expected)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label(label, GUILayout.Width(80));
                var r = GUILayoutUtility.GetRect(100, 16, GUILayout.ExpandWidth(true));
                EditorGUI.DrawRect(new Rect(r.x, r.y + 2, r.width * count / most, r.height - 4), new Color(0.4f, 0.6f, 0.9f, 0.6f));
                GUILayout.Label($"{count} ({100f * count / simRolls:0.#}%)", GUILayout.Width(90));
                if (expected >= 0f) GUILayout.Label($"{expected * 100f:0.#}%", EditorStyles.miniLabel, GUILayout.Width(50));
            }
        }
    }
}
