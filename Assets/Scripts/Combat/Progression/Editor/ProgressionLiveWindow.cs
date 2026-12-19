using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using Combat.Economy;
using Combat.Enemies;
using Combat.Loadout;
using Combat.Perks;
using Combat.Runs;
using Combat.Weapons;
using static Combat.Progression.EditorTools.LabGui;

namespace Combat.Progression.EditorTools
{
    // Play-mode controls in one place: tier and held item level, the run, hub travel, player XP, the wallet, the target dummy and live enemies.
    public class ProgressionLiveWindow : EditorWindow
    {
        private const string TierPath = "Assets/GameData/Progression/TierScaling.asset";

        private Vector2 scroll;
        private bool tierOpen = true, runOpen = true, hubOpen = true, xpOpen = true, walletOpen = true, dummyOpen = true, enemiesOpen = true;
        private Rarity upgradeRarity = Rarity.Rare;
        private int upgradeLevel = 1;
        private int runStartTier = 1;
        private int runHighestField;
        private int hubLaunchTier = 1;
        private EnemyRank killRank = EnemyRank.Minor;
        private float grantXp = 1000f;

        [MenuItem("FPS0/Progression/Progression Live", priority = 713)]
        private static void Open() => GetWindow<ProgressionLiveWindow>("Progression Live");

        private void OnInspectorUpdate() { if (Application.isPlaying) Repaint(); }

        private void OnGUI()
        {
            if (!Application.isPlaying) { EditorGUILayout.HelpBox("Enter play mode to drive the tier, runs, XP, the target dummy and enemies.", MessageType.None); return; }
            var tierCurve = Tier.Scaling != null ? Tier.Scaling : AssetDatabase.LoadAssetAtPath<TierScalingSO>(TierPath);
            var run = RunManager.Active != null ? RunManager.Active : Object.FindFirstObjectByType<RunManager>();

            scroll = EditorGUILayout.BeginScrollView(scroll);
            if (Section(ref tierOpen, "Tier & item level")) TierSection(tierCurve);
            if (Section(ref runOpen, "Run")) RunSection(run);
            if (Section(ref hubOpen, "Hub")) HubSection(run);
            if (Section(ref xpOpen, "Player XP")) XpSection();
            if (Section(ref walletOpen, "Wallet")) WalletSection();
            if (Section(ref dummyOpen, "Target dummy")) DummySection();
            if (Section(ref enemiesOpen, $"Live enemies ({EnemyDefinitionApplier.Active.Count})")) EnemiesSection(tierCurve);
            EditorGUILayout.EndScrollView();
        }

        private static bool Section(ref bool open, string title)
        {
            EditorGUILayout.Space();
            open = EditorGUILayout.Foldout(open, title, true, EditorStyles.foldoutHeader);
            return open;
        }

        // ------------------------------------------------------------------ tier and item level

        private static void TierSection(TierScalingSO tierCurve)
        {
            int step = Event.current.shift ? 10 : 1;
            var keys = Object.FindFirstObjectByType<LoadoutDebugKeys>();

            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.PrefixLabel("Tier");
                if (GUILayout.Button("-", GUILayout.Width(24))) SetTier(Tier.Current - step, keys);
                int t = EditorGUILayout.DelayedIntField(Tier.Current, GUILayout.Width(60));
                if (t != Tier.Current) SetTier(t, keys);
                if (GUILayout.Button("+", GUILayout.Width(24))) SetTier(Tier.Current + step, keys);
                if (tierCurve != null) GUILayout.Label($"health x{Short(tierCurve.HealthFactor(Tier.Current))}, damage x{Short(tierCurve.DamageFactor(Tier.Current))}");
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.PrefixLabel("Held item level");
                using (new EditorGUI.DisabledScope(keys == null))
                {
                    if (GUILayout.Button("-", GUILayout.Width(24))) keys.ChangeHeldLevel(-step);
                    if (GUILayout.Button("+", GUILayout.Width(24))) keys.ChangeHeldLevel(step);
                }
                if (keys == null) GUILayout.Label("No LoadoutDebugKeys in the scene.");
            }
            EditorGUILayout.HelpBox("Shift-click for steps of 10.", MessageType.None);
        }

        private static void SetTier(int tier, LoadoutDebugKeys keys)
        {
            if (keys != null) keys.ChangeTier(Mathf.Max(1, tier) - Tier.Current);
            else Tier.Set(tier);
        }

        // ------------------------------------------------------------------ run

        private void RunSection(RunManager run)
        {
            if (SceneManager.GetActiveScene().name == RunLaunch.HubScene)
            {
                EditorGUILayout.HelpBox($"In the Hub; the RunManager here is idle. Highest cleared {(run != null ? run.HighestCleared : 0)}. Launch a tier below, or go to the Dungeon.", MessageType.None);
                return;
            }
            if (run == null) { EditorGUILayout.HelpBox("No RunManager in the scene. Open Dungeon (FPS0/Runs/Setup Runs).", MessageType.Warning); return; }

            var rooms = run.GetComponent<RunRooms>();
            var space = run.Space;
            var rewards = run.GetComponent<RunRewards>();
            var keys = run.GetComponent<RunDebugKeys>();
            bool running = run.Current == RunManager.State.Running;
            float target = run.Settings != null ? run.Settings.progressTarget : 0f;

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
            EditorGUI.ProgressBar(r, run.ProgressFraction, $"{Mathf.FloorToInt(run.Progress)} / {Mathf.CeilToInt(target)}");
            EditorGUILayout.LabelField("Deaths", run.Deaths.ToString());
            if (rooms != null) EditorGUILayout.LabelField("Rooms entered", rooms.RoomsEntered.ToString());

            var boss = space != null ? space.Boss : null;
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
                    if (GUILayout.Button("Fill")) run.AddProgress(target);
                }
                using (new EditorGUI.DisabledScope(!running || space == null))
                    if (GUILayout.Button("Skip to boss")) space.SkipToBoss();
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
            else EditorGUILayout.HelpBox("Alt+P starts the next tier, or takes the exit of a cleared run.", MessageType.None);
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

        // ------------------------------------------------------------------ hub

        private void HubSection(RunManager run)
        {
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
        }

        // ------------------------------------------------------------------ player xp

        private void XpSection()
        {
            var px = Object.FindFirstObjectByType<PlayerXp>();
            if (px == null || px.Player == null) { EditorGUILayout.HelpBox("No PlayerXp in the scene.", MessageType.Warning); return; }
            var xpSettings = px.Settings;

            var t = px.Player;
            EditorGUILayout.LabelField("Player", $"Level {t.Level}   {Short(t.Xp)} / {Short(t.Needed)} XP   unspent attribute {px.AttributePoints}, talent {px.TalentPoints}, non-combat {px.NonCombatPoints}");
            killRank = (EnemyRank)EditorGUILayout.EnumPopup("Kill rank", killRank);
            float kill = xpSettings != null ? xpSettings.KillXp(killRank, Tier.Current) * (xpSettings.player != null ? xpSettings.player.killShare : 1f) : 0f;
            if (kill > 0f) EditorGUILayout.LabelField("", $"~{Mathf.CeilToInt((t.Needed - t.Xp) / kill)} {killRank} kills to next level at tier {Tier.Current}");

            var held = Object.FindFirstObjectByType<WeaponLoadout>();
            var source = held != null && held.Active != null ? held.Active.DamageSource : null;
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button($"Kill ({killRank}, tier {Tier.Current})")) px.GrantKill(killRank, Tier.Current, source);
                if (GUILayout.Button("+1 level")) px.GrantLevels(1);
                if (GUILayout.Button("+10 levels")) px.GrantLevels(10);
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                grantXp = EditorGUILayout.FloatField("Add XP", grantXp);
                if (GUILayout.Button("Add", GUILayout.Width(60))) px.AddXp(grantXp);
            }

            var gun = source != null ? source.Instance : null;
            if (gun != null && xpSettings != null && xpSettings.item != null)
                EditorGUILayout.LabelField("Held gun", $"{gun.Definition.name}  Lv {gun.ItemLevel}   {Short(gun.ItemXp)} / {Short(xpSettings.item.Needed(gun.ItemLevel))} XP");

            var gear = px.GetComponent<GearXp>();
            if (gear == null) return;
            foreach (var m in gear.MasteryTracks)
                if (m != null && m.archetype != null && m.track != null)
                    EditorGUILayout.LabelField(m.archetype.name + " mastery", $"Level {m.track.Level}   {Short(m.track.Xp)} / {Short(m.track.Needed)} XP");
        }

        // ------------------------------------------------------------------ wallet

        private void WalletSection()
        {
            var wallet = Object.FindFirstObjectByType<PlayerWallet>();
            if (wallet == null) { EditorGUILayout.HelpBox("No PlayerWallet in the scene.", MessageType.Warning); return; }
            var db = wallet.Database;
            if (db == null) { EditorGUILayout.HelpBox("The wallet has no currency database. Run FPS0/Economy/Setup Economy.", MessageType.Warning); return; }

            foreach (var c in db.Sorted())
            {
                int have = wallet.Amount(c);
                int set = Mathf.Max(0, EditorGUILayout.DelayedIntField(c.DisplayName, have));
                if (set != have) wallet.Set(c, set);
            }

            var keys = wallet.GetComponent<WalletDebugKeys>();
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(keys == null))
                    if (GUILayout.Button($"Grant (tier {WalletDebugKeys.GrantTier()})")) keys.Grant();
                if (GUILayout.Button("Clear wallet"))
                {
                    if (keys != null) keys.ClearWallet();
                    else wallet.Clear();
                }
            }
            if (keys == null) EditorGUILayout.HelpBox("No WalletDebugKeys on the wallet; Grant and Alt+G need it.", MessageType.None);

            // Gold and coins for one bench level of an item of this rarity and level.
            var eco = wallet.Economy;
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.PrefixLabel("One upgrade");
                upgradeRarity = (Rarity)EditorGUILayout.EnumPopup(upgradeRarity, GUILayout.Width(90));
                GUILayout.Label("item level", GUILayout.Width(60));
                upgradeLevel = Mathf.Max(1, EditorGUILayout.IntField(upgradeLevel, GUILayout.Width(50)));
                using (new EditorGUI.DisabledScope(eco == null))
                    if (GUILayout.Button("Grant", GUILayout.Width(60)))
                    {
                        wallet.Add(db.gold, eco.UpgradeGold(upgradeRarity, upgradeLevel));
                        wallet.Add(db.CoinFor(upgradeRarity), eco.UpgradeCoins(upgradeRarity));
                    }
            }
            if (eco != null)
            {
                int coins = eco.UpgradeCoins(upgradeRarity);
                var coin = db.CoinFor(upgradeRarity);
                string gold = db.gold != null ? db.gold.DisplayName : "Gold";
                EditorGUILayout.LabelField(" ", $"{PlayerWallet.Abbreviate(eco.UpgradeGold(upgradeRarity, upgradeLevel))} {gold}" +
                                                (coins > 0 && coin != null ? $" + {coins} {coin.DisplayName}" : "") + $", Lv {upgradeLevel} to {upgradeLevel + 1}");
            }
            else EditorGUILayout.HelpBox("The wallet has no economy settings, so upgrade costs are unknown.", MessageType.None);
        }

        // ------------------------------------------------------------------ target dummy

        private static void DummySection()
        {
            var dummy = TargetDummy.Active.Count > 0 ? TargetDummy.Active[0] : null;
            if (dummy == null || dummy.Health == null) { EditorGUILayout.HelpBox("No target dummy in the scene (the Hub has one).", MessageType.None); return; }
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button(dummy.name, EditorStyles.label, GUILayout.Width(EditorGUIUtility.labelWidth))) EditorGUIUtility.PingObject(dummy.gameObject);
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

        // ------------------------------------------------------------------ live enemies

        private static void EnemiesSection(TierScalingSO tierCurve)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label("Enemy", EditorStyles.miniBoldLabel, GUILayout.Width(200));
                GUILayout.Label("Health", EditorStyles.miniBoldLabel, GUILayout.Width(120));
                GUILayout.Label("Tier damage", EditorStyles.miniBoldLabel, GUILayout.Width(90));
            }
            foreach (var e in EnemyDefinitionApplier.Active)
            {
                if (e == null || e.Stats == null) continue;
                var c = e.Stats.Container;
                string hp = e.Health != null ? $"{Short(e.Health.CurrentHealth)} / {Short(e.Health.MaxHealth)}" : "-";
                string dmg = c != null && tierCurve != null && tierCurve.damageStat != null ? "x" + Short(c.Resolve(tierCurve.damageStat)) : "-";
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button(e.DisplayName, EditorStyles.label, GUILayout.Width(200))) EditorGUIUtility.PingObject(e.gameObject);
                    GUILayout.Label(hp, GUILayout.Width(120));
                    GUILayout.Label(dmg, GUILayout.Width(90));
                }
            }
        }
    }
}
