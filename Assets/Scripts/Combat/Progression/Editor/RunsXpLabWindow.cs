using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using Combat.Economy;
using Combat.Enemies;
using Combat.Loot;
using Combat.Runs;
using static Combat.Progression.EditorTools.LabGui;

namespace Combat.Progression.EditorTools
{
    // Runs tab (hub travel, target dummy, run settings with a reward preview, live run controls) and the XP tab.
    public partial class RunsXpLabWindow : EditorWindow
    {
        private const string RunSettingsPath = "Assets/GameData/Runs/RunSettings.asset";
        private const string XpSettingsPath = "Assets/GameData/Progression/Xp/XpSettings.asset";
        private static readonly string[] Tabs = { "Runs", "XP" };

        private int tab;
        private Vector2 scroll;

        [MenuItem("FPS0/Progression/Runs & XP Lab", priority = 712)]
        private static void Open() => GetWindow<RunsXpLabWindow>("Runs & XP Lab");

        private void OnInspectorUpdate() { if (Application.isPlaying) Repaint(); }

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
        private int runStartTier = 1;
        private int runHighestField;
        private int hubLaunchTier = 1;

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

            RunHub(run);
            EditorGUILayout.Space();
            RunLive(run);
            EditorGUILayout.Space();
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
            EditorGUILayout.LabelField("Minor kills to fill", minor > 0f ? Mathf.CeilToInt(s.progressTarget / minor).ToString() : "-");
            EditorGUILayout.LabelField("Clear XP", xpSettings != null
                ? $"{Short(s.ClearXp(xpSettings, runPreviewTier, 1))}   deathless {Short(s.ClearXp(xpSettings, runPreviewTier, 0))}"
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

        // ------------------------------------------------------------------ hub

        private void RunHub(RunManager run)
        {
            EditorGUILayout.LabelField("Hub", EditorStyles.boldLabel);
            if (!Application.isPlaying) { EditorGUILayout.HelpBox("Enter play mode to move between the Hub and the Dungeon and launch tiers.", MessageType.None); return; }

            string scene = SceneManager.GetActiveScene().name;
            bool busy = SceneLoader.Busy;
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(busy || scene == RunLaunch.HubScene))
                    if (GUILayout.Button("Go to Hub")) { RunLaunch.Clear(); SceneLoader.Travel(RunLaunch.HubScene); }
                using (new EditorGUI.DisabledScope(busy || scene == RunLaunch.DungeonScene))
                    if (GUILayout.Button("Go to Dungeon")) { RunLaunch.Clear(); SceneLoader.Travel(RunLaunch.DungeonScene); }
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                int top = run != null ? run.HighestCleared + 1 : 1;
                EditorGUILayout.PrefixLabel("Launch tier");
                hubLaunchTier = Mathf.Clamp(EditorGUILayout.IntField(hubLaunchTier, GUILayout.Width(60)), 1, top);
                using (new EditorGUI.DisabledScope(busy))
                    if (GUILayout.Button("Launch", GUILayout.Width(60))) RunStone.Launch(hubLaunchTier);
                GUILayout.Label($"Up to tier {top}. Loads the Dungeon and starts the run.", EditorStyles.miniLabel);
            }

            var dummy = TargetDummy.Active.Count > 0 ? TargetDummy.Active[0] : null;
            if (dummy == null || dummy.Health == null) return;
            EditorGUILayout.Space();
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Target dummy", EditorStyles.boldLabel, GUILayout.Width(EditorGUIUtility.labelWidth))) EditorGUIUtility.PingObject(dummy.gameObject);
                GUILayout.Label($"{Short(dummy.Health.CurrentHealth)} / {Short(dummy.Health.MaxHealth)}");
                if (GUILayout.Button("Reset", GUILayout.Width(60))) dummy.ResetDummy();
            }
            var presets = new string[dummy.PresetCount];
            for (int i = 0; i < presets.Length; i++) presets[i] = dummy.PresetName(i);
            int preset = EditorGUILayout.Popup("Resists", dummy.ResistPreset, presets);
            if (preset != dummy.ResistPreset) dummy.ResistPreset = preset;
            EditorGUILayout.LabelField("Last hit", dummy.LastHit > 0f ? Short(dummy.LastHit) : "-");
            EditorGUILayout.LabelField($"Damage, last {dummy.Window:0.#} s", Short(dummy.RecentDamage));
            EditorGUILayout.LabelField("DPS", Short(dummy.Dps));
        }

        // ------------------------------------------------------------------ live

        private void RunLive(RunManager run)
        {
            EditorGUILayout.LabelField("Live", EditorStyles.boldLabel);
            if (!Application.isPlaying) { EditorGUILayout.HelpBox("Enter play mode in the Dungeon scene to start and drive runs. Alt+P starts the next tier, or takes the exit of a cleared run.", MessageType.None); return; }
            if (SceneManager.GetActiveScene().name == RunLaunch.HubScene)
            {
                EditorGUILayout.HelpBox($"In the Hub; the RunManager here is idle. Highest cleared {(run != null ? run.HighestCleared : 0)}. Launch a tier above, or go to the Dungeon.", MessageType.None);
                return;
            }
            if (run == null) { EditorGUILayout.HelpBox("No RunManager in the scene. Open Dungeon (FPS0/Runs/Setup Runs).", MessageType.Warning); return; }

            var rooms = run.GetComponent<RunRooms>();
            var rewards = run.GetComponent<RunRewards>();
            var keys = run.GetComponent<RunDebugKeys>();
            bool running = run.Current == RunManager.State.Running;

            // Start
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.PrefixLabel("Start tier");
                runStartTier = Mathf.Clamp(EditorGUILayout.IntField(runStartTier, GUILayout.Width(60)), 1, run.HighestCleared + 1);
                using (new EditorGUI.DisabledScope(!run.CanStart(runStartTier)))
                    if (GUILayout.Button("Start", GUILayout.Width(60))) { run.ReturnToIdle(); run.StartRun(runStartTier); }
                using (new EditorGUI.DisabledScope(keys == null || run.InRun))
                    if (GUILayout.Button(run.AwaitingExit ? "Take exit" : "Next tier", GUILayout.Width(70))) keys.StartOrExit();
                string why = run.InRun ? "A run is going." : run.AwaitingExit ? "Cleared; take the exit first." : $"Up to tier {run.HighestCleared + 1}.";
                GUILayout.Label(why, EditorStyles.miniLabel);
            }

            // Readout
            EditorGUILayout.Space();
            var old = GUI.contentColor;
            GUI.contentColor = StateColor(run.Current);
            EditorGUILayout.LabelField("State", run.Current + (run.AwaitingExit ? " (waiting for the exit)" : ""), EditorStyles.boldLabel);
            GUI.contentColor = old;
            EditorGUILayout.LabelField("Tier", run.RunTier > 0 ? run.RunTier.ToString() : "-");
            EditorGUILayout.LabelField("Time left", $"{Mathf.FloorToInt(run.TimeLeft / 60f):00}:{Mathf.FloorToInt(run.TimeLeft % 60f):00}");
            var r = EditorGUILayout.GetControlRect();
            r = EditorGUI.PrefixLabel(r, new GUIContent("Progress"));
            EditorGUI.ProgressBar(r, run.ProgressFraction, $"{Mathf.FloorToInt(run.Progress)} / {Mathf.CeilToInt(runSettings.progressTarget)}");
            EditorGUILayout.LabelField("Deaths", run.Deaths.ToString());
            if (rooms != null) EditorGUILayout.LabelField("Rooms entered", rooms.RoomsEntered.ToString());

            var boss = rooms != null ? rooms.Boss : null;
            if (boss != null)
            {
                var applier = boss.GetComponent<EnemyDefinitionApplier>();
                var h = boss.GetComponent<CombatantHealth>();
                string name = applier != null ? applier.DisplayName : boss.name;
                if (GUILayout.Button($"Boss: {name}   {(h != null ? $"{Short(h.CurrentHealth)} / {Short(h.MaxHealth)}" : "-")}", EditorStyles.label))
                    EditorGUIUtility.PingObject(boss.gameObject);
            }
            if (rewards != null && rewards.Chest != null)
                EditorGUILayout.LabelField("Chest", rewards.Chest.Opened ? $"opened, {rewards.DropsLeft} drops on the floor" : "closed");
            EditorGUILayout.LabelField("Highest cleared", run.HighestCleared.ToString());

            // Controls
            EditorGUILayout.Space();
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(!running || run.ProgressFull))
                {
                    if (GUILayout.Button("+10 progress")) run.AddProgress(10f);
                    if (GUILayout.Button("Fill")) run.AddProgress(runSettings.progressTarget);
                }
                using (new EditorGUI.DisabledScope(!running || rooms == null))
                    if (GUILayout.Button("Skip to boss")) rooms.SkipToBoss();
                using (new EditorGUI.DisabledScope(boss == null))
                    if (GUILayout.Button("Kill boss"))
                    {
                        var h = boss.GetComponent<CombatantHealth>();
                        if (h != null) h.Kill();
                    }
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(!run.InRun))
                {
                    if (GUILayout.Button("Clear run")) run.ClearRun();
                    if (GUILayout.Button("Fail run")) run.FailRun();
                    if (GUILayout.Button("-60 s")) run.AddTime(-60f);
                    if (GUILayout.Button("+60 s")) run.AddTime(60f);
                }
                using (new EditorGUI.DisabledScope(!run.AwaitingExit))
                    if (GUILayout.Button("Take exit")) run.ExitRun();
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.PrefixLabel("Set highest cleared");
                runHighestField = Mathf.Max(0, EditorGUILayout.IntField(runHighestField, GUILayout.Width(60)));
                if (GUILayout.Button("Set", GUILayout.Width(60))) run.SetHighestCleared(runHighestField);
            }
            if (keys == null) EditorGUILayout.HelpBox("No RunDebugKeys on the RunManager; run Setup Runs for the Alt+P key.", MessageType.None);
        }

        private static Color StateColor(RunManager.State s)
        {
            switch (s)
            {
                case RunManager.State.Running: return new Color(0.5f, 0.75f, 1f, 1f);
                case RunManager.State.Boss: return Warn;
                case RunManager.State.Cleared: return Good;
                case RunManager.State.Failed: return Bad;
                default: return Color.gray;
            }
        }
    }
}
