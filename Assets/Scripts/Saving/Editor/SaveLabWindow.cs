using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Combat.Saving.EditorTools
{
    // Save slots on disk (summary, orphans, raw JSON), the live SaveManager, and registry and round-trip checks.
    public class SaveLabWindow : EditorWindow
    {
        private static readonly Color Good = new Color(0.35f, 0.75f, 0.4f, 1f);
        private static readonly Color Warn = new Color(0.9f, 0.75f, 0.3f, 1f);
        private static readonly Color Bad = new Color(0.9f, 0.35f, 0.3f, 1f);

        private sealed class SlotInfo
        {
            public DateTime stamp;
            public SaveFiles.ReadResult result;
            public SaveData data;
            public string problem;
            public string json;
        }

        private readonly Dictionary<int, SlotInfo> cache = new Dictionary<int, SlotInfo>();
        private Vector2 scroll;
        private Vector2 jsonScroll;
        private int selected = -1;
        private int copyTarget = 2;
        private bool showCarried, showVault, showJson;
        private List<string> registryIssues;
        private string roundTrip;
        private bool roundTripOk;

        [MenuItem("FPS0/Save/Save Lab", priority = 765)]
        private static void Open() => GetWindow<SaveLabWindow>("Save Lab");

        private void OnFocus() => cache.Clear();
        private void OnInspectorUpdate() { if (Application.isPlaying) Repaint(); }

        private void OnGUI()
        {
            scroll = EditorGUILayout.BeginScrollView(scroll);
            Live();
            EditorGUILayout.Space();
            Slots();
            EditorGUILayout.Space();
            Selected();
            EditorGUILayout.Space();
            Checks();
            EditorGUILayout.Space();
            TestProfileSection();
            EditorGUILayout.EndScrollView();
        }

        // ------------------------------------------------------------------ live

        private void Live()
        {
            EditorGUILayout.LabelField("Live", EditorStyles.boldLabel);
            if (!Application.isPlaying) { EditorGUILayout.HelpBox("Enter play mode in Dungeon to save now or load a slot.", MessageType.None); return; }
            var m = SaveManager.Active;
            if (m == null) { EditorGUILayout.HelpBox("No SaveManager in this scene. Saving runs in Dungeon (FPS0/Save/Setup Save).", MessageType.Warning); return; }

            if (m.Blocked)
                EditorGUILayout.HelpBox($"Slot {m.Slot} couldn't be read when it loaded, so autosave is off to keep the file safe. Delete the slot or play another one, then reload.", MessageType.Error);

            var old = GUI.contentColor;
            GUI.contentColor = m.Blocked ? Bad : m.Dirty ? Warn : Good;
            EditorGUILayout.LabelField("Slot " + m.Slot, m.Blocked ? "autosave off" : m.Dirty ? "changes waiting to save" : "saved", EditorStyles.boldLabel);
            GUI.contentColor = old;
            EditorGUILayout.LabelField("Last saved", Local(m.Current.savedAt));

            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(m.Blocked))
                    if (GUILayout.Button("Save now")) { m.SaveNow(); cache.Clear(); }
                if (GUILayout.Button($"Load slot {SaveFiles.ActiveSlot}"))
                {
                    // Reloading runs the normal startup load; unsaved changes are dropped.
                    var scene = SceneManager.GetActiveScene();
                    SceneManager.LoadScene(scene.path);
                }
            }
            EditorGUILayout.HelpBox("Load reloads the scene from the active slot; changes not yet saved are dropped. Set a slot active below to load a different one.", MessageType.None);
        }

        // ------------------------------------------------------------------ slots

        private void Slots()
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.LabelField("Slots", EditorStyles.boldLabel);
                GUILayout.FlexibleSpace();
                if (GUILayout.Button("Refresh", GUILayout.Width(70))) cache.Clear();
                using (new EditorGUI.DisabledScope(!Directory.Exists(SaveFiles.OldSavesFolder)))
                    if (GUILayout.Button(new GUIContent("Open old saves", "The saves as they were before profiles had names."), GUILayout.Width(110)))
                        EditorUtility.RevealInFinder(SaveFiles.OldSavesFolder);
                if (GUILayout.Button("Open folder", GUILayout.Width(90)))
                {
                    Directory.CreateDirectory(SaveFiles.Folder);
                    string file = SaveFiles.PathOf(SaveFiles.ActiveSlot);
                    EditorUtility.RevealInFinder(File.Exists(file) ? file : SaveFiles.Folder);
                }
            }

            int active = SaveFiles.ActiveSlot;
            var slots = SaveFiles.Slots();
            if (!slots.Contains(active)) { slots.Add(active); slots.Sort(); }
            if (selected < 0 || !slots.Contains(selected)) selected = active;

            foreach (int n in slots)
            {
                var info = Info(n);
                string label = (n == active ? "> " : "   ") + "Slot " + n + (n == active ? " (active)" : "");
                string line = info.result == SaveFiles.ReadResult.Missing ? "empty (written on the next save)"
                            : info.result == SaveFiles.ReadResult.Loaded ? Summary(info.data)
                            : info.problem;
                var style = n == selected ? EditorStyles.boldLabel : EditorStyles.label;
                using (new EditorGUILayout.HorizontalScope())
                {
                    var old = GUI.contentColor;
                    if (info.result == SaveFiles.ReadResult.Failed || info.result == SaveFiles.ReadResult.Newer) GUI.contentColor = Bad;
                    if (GUILayout.Button(label, style, GUILayout.Width(130))) selected = n;
                    if (GUILayout.Button(line, EditorStyles.miniLabel)) selected = n;
                    GUI.contentColor = old;
                }
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("New slot"))
                {
                    selected = SaveFiles.NextNumber();
                    SaveFiles.ActiveSlot = selected;
                }
                using (new EditorGUI.DisabledScope(selected == active))
                    if (GUILayout.Button($"Set slot {selected} active")) SaveFiles.ActiveSlot = selected;
            }
            // Moves the selected slot to the Deleted folder so playing it next starts from the starter kit.
            using (new EditorGUI.DisabledScope(Application.isPlaying || !SaveFiles.Exists(selected)))
                if (GUILayout.Button($"Reset profile (delete slot {selected})")
                    && EditorUtility.DisplayDialog("Reset profile", $"Move slot {selected} to the Deleted folder? Playing it next starts from the starter kit.", "Reset", "Cancel"))
                {
                    if (SaveFiles.Delete(selected)) Debug.Log($"[SaveLab] Profile reset: slot {selected} is in the Deleted folder.");
                    cache.Clear();
                }
            if (Application.isPlaying) EditorGUILayout.HelpBox("Stop play mode to reset the profile.", MessageType.None);
            if (Application.isPlaying && SaveManager.Active != null && SaveFiles.ActiveSlot != SaveManager.Active.Slot)
                EditorGUILayout.HelpBox($"This session is playing slot {SaveManager.Active.Slot}. Load (above) to switch to slot {SaveFiles.ActiveSlot}.", MessageType.Info);
        }

        // ------------------------------------------------------------------ selected slot

        private void Selected()
        {
            if (selected < 1) return;
            var info = Info(selected);
            EditorGUILayout.LabelField("Slot " + selected, EditorStyles.boldLabel);

            bool playingThis = Application.isPlaying && SaveManager.Active != null && SaveManager.Active.Slot == selected;
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(!SaveFiles.Exists(selected)))
                {
                    if (GUILayout.Button(new GUIContent("Damage", "Cuts the save and its backup in half, to test a save that can't be read."), GUILayout.Width(70))) Damage(selected, playingThis);
                    GUILayout.Label("Copy to slot", GUILayout.Width(80));
                    copyTarget = Mathf.Max(1, EditorGUILayout.IntField(copyTarget, GUILayout.Width(40)));
                    if (GUILayout.Button("Copy", GUILayout.Width(60)) && copyTarget != selected)
                    {
                        bool exists = SaveFiles.Exists(copyTarget);
                        if (!exists || EditorUtility.DisplayDialog("Copy save", $"Slot {copyTarget} has a save. Replace it with slot {selected}?", "Replace", "Cancel"))
                        {
                            if (SaveFiles.Copy(selected, copyTarget, info.data != null ? info.data.name : "")) Debug.Log($"[SaveLab] Slot {selected} copied to slot {copyTarget}.");
                            cache.Clear();
                        }
                    }
                    GUILayout.FlexibleSpace();
                    using (new EditorGUI.DisabledScope(playingThis))
                        if (GUILayout.Button("Delete", GUILayout.Width(70))
                            && EditorUtility.DisplayDialog("Delete save", $"Move slot {selected} to the Deleted folder?", "Delete", "Cancel"))
                        {
                            if (SaveFiles.Delete(selected)) Debug.Log($"[SaveLab] Slot {selected} is in the Deleted folder.");
                            cache.Clear();
                            return;
                        }
                }
            }
            if (playingThis) EditorGUILayout.HelpBox("This slot is in play; stop play mode to delete it.", MessageType.None);

            if (info.result == SaveFiles.ReadResult.Missing) { EditorGUILayout.HelpBox("No save yet.", MessageType.None); return; }
            if (info.result != SaveFiles.ReadResult.Loaded) { EditorGUILayout.HelpBox(info.problem, MessageType.Error); return; }

            var d = info.data;
            var reg = SaveRegistry.Active;
            EditorGUILayout.LabelField("Name", d.name.Length > 0 ? d.name : ProfileFacts.NameOf(selected) + " (no name saved)");
            EditorGUILayout.LabelField("Play time", TimeSpan.FromSeconds(d.playSeconds).TotalHours.ToString("0.0", CultureInfo.InvariantCulture) + " hours");
            EditorGUILayout.LabelField("Saved", Local(d.savedAt) + "   (version " + d.version + ")");
            EditorGUILayout.LabelField("Player", $"Level {d.player.level}   {d.player.xp:0} XP   attribute {d.player.attributePoints}, talent {d.player.talentPoints}, non-combat {d.player.nonCombatPoints} unspent");
            EditorGUILayout.LabelField("Highest cleared", "Tier " + d.runs.highestCleared);

            var coins = new List<string>();
            foreach (var c in d.currencies)
            {
                var cur = reg != null ? reg.Currency(c.id) : null;
                coins.Add((cur != null ? cur.DisplayName : c.id + " (missing)") + " " + c.amount.ToString("N0", CultureInfo.InvariantCulture));
            }
            EditorGUILayout.LabelField("Currencies", coins.Count > 0 ? string.Join(", ", coins) : "none");

            var attrs = new List<string>();
            foreach (var a in d.attributes) if (a.points > 0) attrs.Add(a.id + " " + a.points);
            EditorGUILayout.LabelField("Attributes", attrs.Count > 0 ? string.Join(", ", attrs) : "none spent");

            var mastery = new List<string>();
            foreach (var m in d.mastery) mastery.Add($"{m.id} Lv {m.level}");
            EditorGUILayout.LabelField("Mastery", mastery.Count > 0 ? string.Join(", ", mastery) : "none");

            EditorGUILayout.LabelField("Equipped", EditorStyles.miniBoldLabel);
            foreach (var s in d.loadout.weapons) EditorGUILayout.LabelField("  Slot " + (s.slot + 1), Label(s.weapon, reg));
            foreach (var s in d.loadout.armor) EditorGUILayout.LabelField("  " + s.slot, Label(s.piece, reg));

            showCarried = EditorGUILayout.Foldout(showCarried, $"Carried ({d.carriedWeapons.Count} weapons, {d.carriedArmor.Count} armor)", true);
            if (showCarried) Items(d.carriedWeapons, d.carriedArmor, reg);
            if (d.ammo.Count > 0)
            {
                var ammo = new List<string>();
                foreach (var a in d.ammo) ammo.Add(a.id + " " + a.amount);
                EditorGUILayout.LabelField("Ammo", string.Join(", ", ammo));
            }

            showVault = EditorGUILayout.Foldout(showVault, $"Vault ({d.vaultWeapons.Count} weapons, {d.vaultArmor.Count} armor)", true);
            if (showVault) Items(d.vaultWeapons, d.vaultArmor, reg);

            int orphans = d.orphanWeapons.Count + d.orphanArmor.Count;
            if (orphans > 0)
            {
                EditorGUILayout.HelpBox($"{orphans} items are kept aside because their assets are missing. They return to the vault once the assets exist again.", MessageType.Warning);
                foreach (var w in d.orphanWeapons) EditorGUILayout.LabelField("  " + w.location, Label(w, reg));
                foreach (var a in d.orphanArmor) EditorGUILayout.LabelField("  " + a.location, Label(a, reg));
            }

            showJson = EditorGUILayout.Foldout(showJson, "Raw JSON", true);
            if (showJson && info.json != null)
            {
                jsonScroll = EditorGUILayout.BeginScrollView(jsonScroll, GUILayout.Height(240));
                EditorGUILayout.SelectableLabel(info.json, EditorStyles.textArea, GUILayout.ExpandHeight(true),
                                                GUILayout.MinHeight(EditorStyles.textArea.CalcHeight(new GUIContent(info.json), position.width - 40)));
                EditorGUILayout.EndScrollView();
            }
        }

        private static void Items(List<WeaponData> weapons, List<ArmorData> armor, SaveRegistrySO reg)
        {
            foreach (var w in weapons) EditorGUILayout.LabelField("   ", Label(w, reg));
            foreach (var a in armor) EditorGUILayout.LabelField("   ", Label(a, reg));
        }

        // ------------------------------------------------------------------ checks

        private void Checks()
        {
            EditorGUILayout.LabelField("Checks", EditorStyles.boldLabel);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Rebuild & check registry")) registryIssues = SaveSetup.Rebuild();
                using (new EditorGUI.DisabledScope(!Application.isPlaying))
                    if (GUILayout.Button("Round-trip test")) roundTripOk = SaveRoundTrip.Run(out roundTrip);
            }
            if (registryIssues != null)
            {
                if (registryIssues.Count == 0) EditorGUILayout.HelpBox("Registry rebuilt. All ids are set and unique.", MessageType.Info);
                else EditorGUILayout.HelpBox("Registry problems (affected items won't load):\n" + string.Join("\n", registryIssues), MessageType.Error);
            }
            if (roundTrip != null) EditorGUILayout.HelpBox("Round-trip: " + roundTrip, roundTripOk ? MessageType.Info : MessageType.Error);
            if (!Application.isPlaying) EditorGUILayout.HelpBox("The round-trip test checks the items the player owns, so it runs in play mode.", MessageType.None);
        }

        // ------------------------------------------------------------------ test profile

        private static readonly string[] RarityNames = Enum.GetNames(typeof(Combat.Perks.Rarity));
        [SerializeField] private TestProfile.Settings profile = new TestProfile.Settings();
        private bool showProfile;
        private int profileSlot;
        private string profileResult;

        // Writes a levelled, geared save to a slot for testing.
        private void TestProfileSection()
        {
            showProfile = EditorGUILayout.Foldout(showProfile, "Test profile", true, EditorStyles.foldoutHeader);
            if (!showProfile) return;
            TestProfile.Defaults(profile);
            var p = profile;

            p.level = Mathf.Max(1, EditorGUILayout.IntField("Player level", p.level));
            p.highestCleared = Mathf.Max(0, EditorGUILayout.IntField("Highest cleared tier", p.highestCleared));
            p.attributePoints = Mathf.Max(0, EditorGUILayout.IntField("Unspent attribute points", p.attributePoints));
            p.talentPoints = Mathf.Max(0, EditorGUILayout.IntField("Unspent talent points", p.talentPoints));
            p.levelSpread = Mathf.Max(0, EditorGUILayout.IntField(new GUIContent("Item level spread", "Gear rolls item levels from highest cleared minus this, up to highest cleared."), p.levelSpread));
            p.gold = Mathf.Max(0, EditorGUILayout.IntField("Gold", p.gold));
            p.coins = Mathf.Max(0, EditorGUILayout.IntField("Each rarity coin", p.coins));

            EditorGUILayout.LabelField("Gear per rarity", EditorStyles.miniBoldLabel);
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Space(EditorGUIUtility.labelWidth - 60f);
                foreach (var n in RarityNames) GUILayout.Label(n, EditorStyles.miniLabel, GUILayout.Width(62));
            }
            CountRow("Weapons", p.weapons);
            CountRow("Armor", p.armor);

            p.starter = (Combat.Loadout.StartingLoadoutSO)EditorGUILayout.ObjectField(new GUIContent("Equipped kit", "Equipped at Common and the highest cleared level, with its ammo."), p.starter, typeof(Combat.Loadout.StartingLoadoutSO), false);
            p.pools = (Combat.Loot.LootTableSO)EditorGUILayout.ObjectField(new GUIContent("Gear pools", "Empty = every weapon and armor in the save registry."), p.pools, typeof(Combat.Loot.LootTableSO), false);

            if (profileSlot < 1) profileSlot = SaveFiles.NextNumber();
            using (new EditorGUILayout.HorizontalScope())
            {
                profileSlot = Mathf.Max(1, EditorGUILayout.IntField("Slot", profileSlot));
                if (GUILayout.Button("Next free", GUILayout.Width(80))) profileSlot = SaveFiles.NextNumber();
            }
            using (new EditorGUI.DisabledScope(Application.isPlaying))
                if (GUILayout.Button($"Write test profile to slot {profileSlot}")) WriteProfile();
            if (Application.isPlaying) EditorGUILayout.HelpBox("Stop play mode to write a test profile.", MessageType.None);
            if (profileResult != null) EditorGUILayout.HelpBox(profileResult, MessageType.Info);
            ManyProfilesRow();
        }

        private const int ManyProfiles = 200;

        // For testing the profile list with a lot in it.
        private void ManyProfilesRow()
        {
            EditorGUILayout.LabelField("Many profiles", EditorStyles.miniBoldLabel);
            using (new EditorGUI.DisabledScope(Application.isPlaying))
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button($"Make {ManyProfiles} test profiles")) { TestProfile.WriteMany(ManyProfiles); cache.Clear(); }
                if (GUILayout.Button("Remove them")) RemoveMany();
            }
            EditorGUILayout.HelpBox("Remove erases every test profile that was not played, damaged, renamed or copied since. Delete those one by one.", MessageType.None);
        }

        private void RemoveMany()
        {
            int removed = 0;
            foreach (int slot in SaveFiles.Slots())
            {
                if (SaveFiles.Read(slot, out var data, out _) != SaveFiles.ReadResult.Loaded || !TestProfile.IsBulk(data)) continue;
                SaveFiles.Erase(slot);
                removed++;
            }
            cache.Clear();
            Debug.Log($"[SaveLab] {removed} test profiles removed.");
        }

        private void Damage(int slot, bool playing)
        {
            if (playing) { Debug.LogWarning("[SaveLab] That slot is in play; stop play mode first."); return; }
            if (!EditorUtility.DisplayDialog("Damage save", $"Slot {slot} can't be read or repaired after this. Only do it to a save made for testing.", "Damage it", "Cancel")) return;
            foreach (string file in new[] { SaveFiles.PathOf(slot), SaveFiles.BackupOf(slot) })
            {
                if (!File.Exists(file)) continue;
                string text = File.ReadAllText(file);
                File.WriteAllText(file, text.Substring(0, text.Length / 2));
            }
            cache.Clear();
        }

        private static void CountRow(string label, int[] counts)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label(label, GUILayout.Width(EditorGUIUtility.labelWidth - 64f));
                for (int i = 0; i < counts.Length; i++) counts[i] = Mathf.Max(0, EditorGUILayout.IntField(counts[i], GUILayout.Width(58)));
            }
        }

        private void WriteProfile()
        {
            var reg = SaveRegistry.Active != null ? SaveRegistry.Active : AssetDatabase.LoadAssetAtPath<SaveRegistrySO>(SaveRegistry.AssetPath);
            if (reg == null) { profileResult = "No save registry; run FPS0/Save/Setup Save."; return; }
            if (SaveFiles.Exists(profileSlot) && !EditorUtility.DisplayDialog("Test profile", $"Slot {profileSlot} has a save. Replace it?", "Replace", "Cancel")) return;

            var notes = new List<string>();
            var data = TestProfile.Build(profile, reg, notes);
            data.slot = profileSlot.ToString();
            data.savedAt = DateTime.UtcNow.ToString("o");
            if (!SaveFiles.Write(profileSlot, data)) { profileResult = "Couldn't write the slot; see the console."; return; }
            cache.Clear();
            selected = profileSlot;
            profileResult = $"Slot {profileSlot} written. Set it active above, then play.\n" + string.Join("\n", notes);
            Debug.Log("[SaveLab] Test profile: " + profileResult);
        }

        // ------------------------------------------------------------------ helpers

        // Cached per slot; re-read when the file changes on disk.
        private SlotInfo Info(int slot)
        {
            string path = SaveFiles.PathOf(slot);
            DateTime stamp = File.Exists(path) ? File.GetLastWriteTimeUtc(path) : File.Exists(SaveFiles.BackupOf(slot)) ? File.GetLastWriteTimeUtc(SaveFiles.BackupOf(slot)) : DateTime.MinValue;
            if (cache.TryGetValue(slot, out var info) && info.stamp == stamp) return info;

            info = new SlotInfo { stamp = stamp };
            info.result = SaveFiles.Read(slot, out info.data, out info.problem);
            if (info.result == SaveFiles.ReadResult.Loaded) info.json = JsonUtility.ToJson(info.data, true);
            cache[slot] = info;
            return info;
        }

        private static string Summary(SaveData d)
        {
            int items = d.loadout.weapons.Count + d.loadout.armor.Count + d.carriedWeapons.Count + d.carriedArmor.Count + d.vaultWeapons.Count + d.vaultArmor.Count;
            int orphans = d.orphanWeapons.Count + d.orphanArmor.Count;
            return (d.name.Length > 0 ? d.name + "   " : "") + $"Level {d.player.level}   tier {d.runs.highestCleared} cleared   {items} items" + (orphans > 0 ? $" (+{orphans} kept aside)" : "") + "   " + Local(d.savedAt);
        }

        private static string Label(WeaponData d, SaveRegistrySO reg)
        {
            var def = reg != null ? reg.Weapon(d.definition) : null;
            return $"{(def != null ? def.name : d.definition + " (missing)")}   {d.rarity}   Lv {d.itemLevel}";
        }

        private static string Label(ArmorData d, SaveRegistrySO reg)
        {
            var def = reg != null ? reg.Armor(d.definition) : null;
            return $"{(def != null ? def.name : d.definition + " (missing)")}   {d.rarity}   Lv {d.itemLevel}";
        }

        private static string Local(string utc)
            => DateTime.TryParse(utc, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var t)
                ? t.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss") : "never";
    }
}
