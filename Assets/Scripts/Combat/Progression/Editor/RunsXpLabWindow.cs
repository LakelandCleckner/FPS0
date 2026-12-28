using UnityEditor;
using UnityEngine;
using Combat.Economy;
using Combat.Enemies;
using Combat.Loot;
using Combat.Runs;
using static Combat.Progression.EditorTools.LabGui;

namespace Combat.Progression.EditorTools
{
    // Runs tab (run settings with a reward preview) and the XP tab. Play-mode controls are in Progression Live.
    public partial class RunsXpLabWindow : EditorWindow
    {
        private const string RunSettingsPath = "Assets/GameData/Runs/RunSettings.asset";
        private const string XpSettingsPath = "Assets/GameData/Progression/Xp/XpSettings.asset";
        private static readonly string[] Tabs = { "Runs", "XP" };

        private int tab;
        private Vector2 scroll;

        [MenuItem("FPS0/Progression/Runs & XP Lab", priority = 712)]
        private static void Open() => GetWindow<RunsXpLabWindow>("Runs & XP Lab");

        private void OnGUI()
        {
            tab = GUILayout.Toolbar(tab, Tabs);
            scroll = EditorGUILayout.BeginScrollView(scroll);
            switch (tab)
            {
                case 0: RunsTab(); break;
                case 1: XpTab(); break;
            }
            EditorGUILayout.EndScrollView();
        }

        // Chest coin for the preview, rebuilt only when the tier or an asset it reads changes; it can scan the project.
        private CurrencySO previewCoin;
        private long previewCoinStamp = long.MinValue;

        private CurrencySO PreviewCoin(EconomySettingsSO eco, LootTableSO chest, int tier)
        {
            long stamp = tier * 1000003L + EditorUtility.GetDirtyCount(eco) * 7919L;
            if (chest != null)
            {
                stamp += chest.GetInstanceID() * 31L + EditorUtility.GetDirtyCount(chest);
                if (chest.progression != null) stamp += EditorUtility.GetDirtyCount(chest.progression) * 131L;
            }
            if (stamp != previewCoinStamp)
            {
                previewCoinStamp = stamp;
                previewCoin = eco.ChestCoin(chest, tier);
            }
            return previewCoin;
        }

        private RunSettingsSO runSettings;
        private SerializedObject runSettingsSo;
        private bool runSettingsOpen = true;
        private int runPreviewTier = 1;

        private void RunsTab()
        {
            var run = Application.isPlaying ? (RunManager.Active != null ? RunManager.Active : Object.FindFirstObjectByType<RunManager>()) : null;
            var s = run != null && run.Settings != null ? run.Settings : AssetDatabase.LoadAssetAtPath<RunSettingsSO>(RunSettingsPath);
            // Rebuilt after a domain reload too, which keeps the asset field but drops the SerializedObject.
            if (s != runSettings || (s != null && (runSettingsSo == null || runSettingsSo.targetObject != s)))
            {
                runSettings = s;
                runSettingsSo = s != null ? new SerializedObject(s) : null;
            }
            if (runSettings == null) { EditorGUILayout.HelpBox("No run settings. Run FPS0/Runs/Setup Runs.", MessageType.Warning); return; }

            RunPreview();
            EditorGUILayout.Space();
            RunSettingsFields();
        }

        // ------------------------------------------------------------------ settings

        private void RunSettingsFields()
        {
            runSettingsOpen = EditorGUILayout.Foldout(runSettingsOpen, "Run settings", true, EditorStyles.foldoutHeader);
            if (!runSettingsOpen) return;
            runSettingsSo.Update();
            var p = runSettingsSo.GetIterator();
            bool enter = true;
            while (p.NextVisible(enter))
            {
                enter = false;
                if (p.name == "m_Script") continue;
                EditorGUILayout.PropertyField(p, true);
            }
            runSettingsSo.ApplyModifiedProperties();
        }

        private void RunPreview()
        {
            EditorGUILayout.LabelField("Rewards preview", EditorStyles.boldLabel);
            runPreviewTier = Mathf.Max(1, EditorGUILayout.IntField("Tier", runPreviewTier));

            if (xpSettings == null)
            {
                var live = Application.isPlaying ? Object.FindFirstObjectByType<PlayerXp>() : null;
                xpSettings = live != null && live.Settings != null ? live.Settings : AssetDatabase.LoadAssetAtPath<XpSettingsSO>(XpSettingsPath);
                xpSettingsSo = xpSettings != null ? new SerializedObject(xpSettings) : null;
            }

            var s = runSettings;
            float minor = s.ProgressFor(EnemyRank.Minor);
            EditorGUILayout.LabelField("Room budget", s.roomSettings != null ? s.RoomBudget(runPreviewTier).ToString() : "no room settings");
            EditorGUILayout.LabelField("Minor kills to fill", minor > 0f
                ? $"{Mathf.CeilToInt(s.progressTarget / minor)} in rooms, {Mathf.CeilToInt(s.mapProgressTarget / minor)} on a map" : "-");
            var clear = s.ClearXp(xpSettings, runPreviewTier, 0, true);
            EditorGUILayout.LabelField("Clear XP", xpSettings != null
                ? $"{Short(clear.Clear)}   deathless +{Short(clear.Deathless)}   new highest tier +{Short(clear.NewBest)}   all {Short(clear.Total)}"
                : "no XP settings");
            EditorGUILayout.LabelField("Chest drops", $"{s.ChestDrops(1)}   deathless {s.ChestDrops(0)}");
            var eco = s.economy;
            EditorGUILayout.LabelField("Chest Gold", eco != null ? eco.ChestGold(runPreviewTier).ToString("N0") : "no economy settings");
            if (eco != null)
            {
                var coin = PreviewCoin(eco, s.chestLoot, runPreviewTier);
                EditorGUILayout.LabelField("Chest coin", coin != null ? $"{coin.DisplayName} x{eco.ChestCoins(1)}   deathless x{eco.ChestCoins(0)}" : "none (best rarity is Common)");
            }

            using (new EditorGUI.DisabledScope(s.chestLoot == null))
                if (GUILayout.Button(s.chestLoot != null ? "Roll the chest table in the Loot & Economy Lab" : "No chest loot table"))
                    LootEconomyLabWindow.Open(s.chestLoot, runPreviewTier);
        }
    }
}
