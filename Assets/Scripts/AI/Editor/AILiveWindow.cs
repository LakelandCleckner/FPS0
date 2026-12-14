using System.Collections.Generic;
using Unity.AI.Navigation;
using Unity.AI.Navigation.Editor;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Combat.Encounters;
using Combat.Enemies;
using Combat.Loading;
using Combat.Testing;
using static Combat.Progression.EditorTools.LabGui;

namespace Combat.AI.EditorTools
{
    // Play-mode AI controls: the enemy stress test (spawn N around the player, top-up, frame and AI cost) and its scene setup.
    public class AILiveWindow : EditorWindow
    {
        private const float GroundSize = 500f;

        private const string SuitePrefKey = "FPS0.StressSuiteGuid";
        private const string SuiteFolder = "Assets/GameData/Testing";

        private Vector2 scroll;
        private bool sceneOpen = true, stressOpen = true, suiteOpen = true, readoutOpen = true, planningOpen = true, poolsOpen = true, stepsOpen;
        private StressSuiteSO suite;
        private bool suiteLookedUp;
        private double nextEnvCheck;
        private bool profilerOpen, sceneViewOpen;
        private string gameViewVSync = "unknown";
        private const string StressRiflePath = SuiteFolder + "/StressRifle.asset";
        private Combat.Weapons.WeaponSO rifle;
        private bool rifleLookedUp;
        private EnemyStressTest cached;
        private bool lookedUp;
        private GoapControllerMono planner;
        private bool plannerLookedUp;
        private NavMeshSurface baking;
        private string folderWarning = "";

        [MenuItem("FPS0/Enemies/AI Live", priority = 30)]
        private static void Open() => GetWindow<AILiveWindow>("AI Live");

        private void OnEnable() { EditorApplication.hierarchyChanged += Forget; EditorApplication.projectChanged += ForgetSuite; }
        private void OnDisable() { EditorApplication.hierarchyChanged -= Forget; EditorApplication.projectChanged -= ForgetSuite; }
        private void Forget() { lookedUp = false; cached = null; plannerLookedUp = false; planner = null; }
        private void ForgetSuite() { suiteLookedUp = false; rifleLookedUp = false; }

        private void OnInspectorUpdate() { if (Application.isPlaying || baking != null) Repaint(); }

        // Scene lookup cached until the hierarchy changes
        private EnemyStressTest Stress
        {
            get
            {
                if (Application.isPlaying && EnemyStressTest.Active != null) return EnemyStressTest.Active;
                if (!lookedUp || cached == null) { cached = FindFirstObjectByType<EnemyStressTest>(FindObjectsInactive.Include); lookedUp = true; }
                return cached;
            }
        }

        private void OnGUI()
        {
            RefreshEnvironment();
            scroll = EditorGUILayout.BeginScrollView(scroll);
            if (Section(ref sceneOpen, "Stress scene")) SceneSection();
            var stress = Stress;
            if (Section(ref stressOpen, "Stress test")) StressSection(stress);
            if (Section(ref suiteOpen, "Suite")) SuiteSection(stress);
            if (Section(ref readoutOpen, "Readout")) ReadoutSection(stress);
            if (Section(ref planningOpen, "Planning")) PlanningSection();
            if (Section(ref poolsOpen, "Pools")) PoolsSection();
            EditorGUILayout.EndScrollView();
        }

        private static bool Section(ref bool open, string title)
        {
            EditorGUILayout.Space();
            open = EditorGUILayout.Foldout(open, title, true, EditorStyles.foldoutHeader);
            return open;
        }

        // ------------------------------------------------------------------ scene

        private void SceneSection()
        {
            var scene = EditorSceneManager.GetActiveScene();
            EditorGUILayout.LabelField("Open scene", scene.name);
            if (baking != null)
            {
                EditorGUILayout.HelpBox("Baking the NavMesh...", MessageType.None);
                return;
            }
            using (new EditorGUI.DisabledScope(Application.isPlaying))
                if (GUILayout.Button($"Set up open scene for the stress test ({GroundSize:0} m ground)")) SetUpScene();
            EditorGUILayout.HelpBox("Removes encounter rooms, scales the NavMesh ground to " + $"{GroundSize:0} m, adds the stress test and bakes the NavMesh. Use it on a copy (StressTest), not a working scene.", MessageType.None);
        }

        private void SetUpScene()
        {
            var scene = EditorSceneManager.GetActiveScene();
            var rooms = new List<GameObject>();
            foreach (var root in scene.GetRootGameObjects())
                if (root.GetComponentInChildren<EncounterRoom>(true) != null || root.GetComponentInChildren<Encounter>(true) != null) rooms.Add(root);
            var surface = FindFirstObjectByType<NavMeshSurface>(FindObjectsInactive.Include);

            string names = rooms.Count > 0 ? string.Join(", ", rooms.ConvertAll(r => r.name)) : "none";
            string msg = $"Scene '{scene.name}':\n- delete encounter rooms: {names}\n- scale '{(surface != null ? surface.name : "no NavMeshSurface")}' to {GroundSize:0} m\n- add the stress test\n- bake the NavMesh and save the scene";
            if (!EditorUtility.DisplayDialog("Set up stress scene", msg, "Set up", "Cancel")) return;
            if (surface == null) { EditorUtility.DisplayDialog("Set up stress scene", "No NavMeshSurface in the scene to bake.", "OK"); return; }

            foreach (var r in rooms) Undo.DestroyObjectImmediate(r);
            ScaleGround(surface.gameObject);
            AddStressTest();

            // A copied scene still points at the original's NavMesh; the bake would delete that asset
            string own = System.IO.Path.ChangeExtension(scene.path, null) + "/";
            if (surface.navMeshData != null && !AssetDatabase.GetAssetPath(surface.navMeshData).StartsWith(own))
            {
                Undo.RecordObject(surface, "Drop borrowed NavMesh");
                surface.navMeshData = null;
            }

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            baking = surface;
            NavMeshAssetManager.instance.StartBakingSurfaces(new Object[] { surface });
            EditorApplication.update += WaitForBake;
        }

        // Saves the scene once the bake has written its NavMesh asset
        private void WaitForBake()
        {
            if (baking != null && NavMeshAssetManager.instance.IsSurfaceBaking(baking)) return;
            EditorApplication.update -= WaitForBake;
            if (baking != null)
            {
                EditorSceneManager.MarkSceneDirty(baking.gameObject.scene);
                EditorSceneManager.SaveScene(baking.gameObject.scene);
                Debug.Log($"[AI Live] Stress scene ready: {baking.gameObject.scene.name}.");
            }
            baking = null;
            Repaint();
        }

        // Footprint to GroundSize on x and z, from the renderer or collider bounds
        private static void ScaleGround(GameObject ground)
        {
            var r = ground.GetComponent<Renderer>();
            var c = ground.GetComponent<Collider>();
            Bounds b = r != null ? r.bounds : c != null ? c.bounds : new Bounds(ground.transform.position, Vector3.one);
            Undo.RecordObject(ground.transform, "Scale stress ground");
            var s = ground.transform.localScale;
            if (b.size.x > 0.01f) s.x *= GroundSize / b.size.x;
            if (b.size.z > 0.01f) s.z *= GroundSize / b.size.z;
            ground.transform.localScale = s;
        }

        private void AddStressTest()
        {
            var stress = Stress;
            if (stress == null)
            {
                var go = new GameObject("Enemy Stress Test");
                Undo.RegisterCreatedObjectUndo(go, "Add stress test");
                stress = go.AddComponent<EnemyStressTest>();
                Forget();
            }
            if (stress.archetype == null)
            {
                Undo.RecordObject(stress, "Stress archetype");
                stress.archetype = FindZombie();
            }
        }

        // Asset search runs on a button press only
        private static EnemyArchetypeSO FindZombie()
        {
            EnemyArchetypeSO first = null;
            foreach (var guid in AssetDatabase.FindAssets("t:EnemyArchetypeSO"))
            {
                var a = AssetDatabase.LoadAssetAtPath<EnemyArchetypeSO>(AssetDatabase.GUIDToAssetPath(guid));
                if (a == null) continue;
                if (a.name.Contains("Zombie")) return a;
                if (first == null) first = a;
            }
            return first;
        }

        // ------------------------------------------------------------------ stress test

        private void StressSection(EnemyStressTest stress)
        {
            if (stress == null)
            {
                EditorGUILayout.HelpBox("No Enemy Stress Test in the scene.", MessageType.None);
                if (GUILayout.Button(Application.isPlaying ? "Add for this session" : "Add to scene"))
                {
                    if (Application.isPlaying)
                    {
                        var s = new GameObject("Enemy Stress Test").AddComponent<EnemyStressTest>();
                        s.archetype = FindZombie();
                    }
                    else AddStressTest();
                    Forget();
                }
                return;
            }

            var so = new SerializedObject(stress);
            so.Update();
            EditorGUILayout.PropertyField(so.FindProperty("archetype"));
            EditorGUILayout.PropertyField(so.FindProperty("layer"));
            EditorGUILayout.PropertyField(so.FindProperty("topUp"));
            EditorGUILayout.PropertyField(so.FindProperty("alertOnSpawn"));
            EditorGUILayout.PropertyField(so.FindProperty("spawnsPerFrame"));
            EditorGUILayout.PropertyField(so.FindProperty("topUpPerFrame"), new GUIContent("Top-up per frame"));
            EditorGUILayout.PropertyField(so.FindProperty("prewarmHeadroom"), new GUIContent("Prewarm headroom", "A fill prewarms the pool to target + the body's Max Corpses + this."));
            EditorGUILayout.PropertyField(so.FindProperty("warmUpFor"), new GUIContent("Warm up for", "Enemies warmed behind the loading screen on entering the scene, with the archetype and layer above. Set it before play. 0 = none."));
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.PrefixLabel("Spawn ring (m)");
                var min = so.FindProperty("minRadius");
                var max = so.FindProperty("maxRadius");
                min.floatValue = Mathf.Max(0f, EditorGUILayout.FloatField(min.floatValue, GUILayout.Width(60)));
                GUILayout.Label("to", GUILayout.Width(18));
                max.floatValue = Mathf.Max(min.floatValue, EditorGUILayout.FloatField(max.floatValue, GUILayout.Width(60)));
            }
            EditorGUILayout.PropertyField(so.FindProperty("window"), new GUIContent("Readout window (s)"));
            EditorGUILayout.PropertyField(so.FindProperty("showOverlay"), new GUIContent("Game view overlay"));
            EditorGUILayout.PropertyField(so.FindProperty("runNumber"), new GUIContent("Run", "Saved with the report and prefixed to its file name; goes up by one after each save."));
            EditorGUILayout.PropertyField(so.FindProperty("invulnerablePlayer"), new GUIContent("Invulnerable player"));
            EditorGUILayout.PropertyField(so.FindProperty("immortalEnemies"), new GUIContent("Immortal enemies", "Enemies stop at 1 health and can't die; shields still break and chain. No ragdolls, loot or respawns."));
            EditorGUILayout.PropertyField(so.FindProperty("shieldRefill"), new GUIContent("Shield refill (s)", "A broken shield comes back this many seconds after its last hit. 0 = the shield's own recharge."));
            so.ApplyModifiedProperties();

            if (!Application.isPlaying)
            {
                EditorGUILayout.HelpBox("Enter play mode to spawn. Keys: Alt+Shift+Z / X / C fill to 50 / 100 / 200, Alt+Shift+M clears, Alt+Shift+U toggles top-up.", MessageType.None);
                return;
            }

            EditorGUILayout.Space();
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.PrefixLabel("Fill to");
                if (GUILayout.Button("50")) stress.SetTarget(50);
                if (GUILayout.Button("100")) stress.SetTarget(100);
                if (GUILayout.Button("200")) stress.SetTarget(200);
                int t = EditorGUILayout.DelayedIntField(stress.target, GUILayout.Width(60));
                if (t != stress.target) stress.SetTarget(t);
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Clear")) stress.Clear();
                if (GUILayout.Button("Reset readout")) stress.ResetStats();
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button(new GUIContent("Save baseline", "Clears every enemy and saves once the readout window has run."))) stress.SaveBaseline();
                if (GUILayout.Button("Save report")) Notify(stress.SaveReport(), "Saved");
                if (GUILayout.Button("Copy report"))
                {
                    EditorGUIUtility.systemCopyBuffer = stress.BuildReport();
                    Notify(stress.SaveReport(), "Copied and saved");
                }
            }
            using (new EditorGUI.DisabledScope(StressSuiteRunner.Current != null))
            {
                if (!StressWeapon.Equipped)
                {
                    var def = StressRifle;
                    using (new EditorGUI.DisabledScope(def == null))
                        if (GUILayout.Button(def != null ? $"Equip {def.name} (one-shot test gun)" : "No stress weapon asset"))
                        {
                            if (StressWeapon.TryEquip(def, out var reason)) ShowNotification(new GUIContent("Equipped " + def.name));
                            else ShowNotification(new GUIContent(reason));
                        }
                }
                else if (GUILayout.Button($"Restore own gun (holding {StressWeapon.EquippedName})")) StressWeapon.Restore();
            }
            if (stress.LastMessage.Length > 0) EditorGUILayout.LabelField(stress.LastMessage, EditorStyles.miniLabel);
        }

        // ------------------------------------------------------------------ suite

        private void SuiteSection(EnemyStressTest stress)
        {
            var current = Suite;
            var picked = (StressSuiteSO)EditorGUILayout.ObjectField("Suite", current, typeof(StressSuiteSO), false);
            if (picked != current) SetSuite(picked);
            if (current == null)
            {
                if (GUILayout.Button("Create suite asset (runs 0-7)")) SetSuite(CreateSuite());
                return;
            }
            RunPicker(current);

            if (profilerOpen) EditorGUILayout.HelpBox("The Profiler window is open; close it for the suite (it costs frame time).", MessageType.Warning);
            if (sceneViewOpen) EditorGUILayout.HelpBox("A Scene view is open; close it for the suite (it renders every frame).", MessageType.Warning);
            if (gameViewVSync == "on") EditorGUILayout.HelpBox("Game view VSync is on; turn it off in the Game view toolbar.", MessageType.Warning);

            if (!Application.isPlaying || stress == null)
            {
                EditorGUILayout.HelpBox("Enter play mode in the StressTest scene to run the suite.", MessageType.None);
                return;
            }

            var run = StressSuiteRunner.Current;
            if (run == null)
            {
                int ticked = PickedCount(current);
                using (new EditorGUI.DisabledScope(ticked == 0))
                    if (GUILayout.Button(ticked == current.steps.Count ? "Run suite" : $"Run selected ({ticked} of {current.steps.Count})", GUILayout.Height(24)))
                        StressSuiteRunner.Run(stress, current, Picks(current));
                if (StressSuiteRunner.LastStatus.Length > 0)
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        EditorGUILayout.LabelField(StressSuiteRunner.LastStatus, EditorStyles.miniLabel);
                        if (StressSuiteRunner.LastFolder.Length > 0 && GUILayout.Button("Open suite folder", GUILayout.Width(120)))
                            EditorUtility.OpenWithDefaultApp(StressSuiteRunner.LastFolder);
                    }
            }
            else
            {
                EditorGUILayout.LabelField(run.Status, EditorStyles.boldLabel);
                if (GUILayout.Button("Stop suite")) run.Stop();
            }
            EditorGUILayout.HelpBox("Hands off the mouse, keyboard and gamepad while it runs. A virtual gamepad moves, fires and reloads; aim goes through the mouse look. The player is invulnerable, vSyncCount 0 and targetFrameRate -1 for the suite; all restored after. Each run saves a report and the suite writes summary.txt, all in a suite_ folder in the reports folder.", MessageType.None);
        }

        // One checkbox per run; the picks live in EditorPrefs so ticking doesn't touch the asset
        private void RunPicker(StressSuiteSO s)
        {
            var picks = Picks(s);
            float seconds = 0f;
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.PrefixLabel("Runs");
                if (GUILayout.Button("All", EditorStyles.miniButtonLeft, GUILayout.Width(40))) { for (int i = 0; i < picks.Length; i++) picks[i] = true; SavePicks(); }
                if (GUILayout.Button("None", EditorStyles.miniButtonRight, GUILayout.Width(40))) { for (int i = 0; i < picks.Length; i++) picks[i] = false; SavePicks(); }
                GUILayout.FlexibleSpace();
            }
            for (int i = 0; i < s.steps.Count; i++)
            {
                var st = s.steps[i];
                string label = $"Run {st.run}: {st.enemies} enemies"
                    + (st.LayerLabel != "-" ? " + " + st.LayerLabel : "")
                    + (st.StatusLabel != "-" ? ", status " + st.StatusLabel : "")
                    + (st.weapon != null ? ", " + st.weapon.name : "")
                    + $", top-up {(st.topUp ? "on" : "off")}, {st.player.ToString().ToLowerInvariant()}, {st.Measure(s):0} s";
                bool on = EditorGUILayout.ToggleLeft(label, picks[i]);
                if (on != picks[i]) { picks[i] = on; SavePicks(); }
                if (on) seconds += 2f + s.settleSeconds + st.Measure(s) * (s.profile ? 2f : 1f);
            }
            EditorGUILayout.LabelField(" ", $"Settle {s.settleSeconds:0} s per run, about {seconds / 60f:0.0} min for the picked runs", EditorStyles.miniLabel);
        }

        private const string PicksPrefKey = "FPS0.StressSuitePicks";
        private bool[] picks;

        // Missing entries (new runs) default to picked
        private bool[] Picks(StressSuiteSO s)
        {
            if (picks != null && picks.Length == s.steps.Count) return picks;
            string saved = EditorPrefs.GetString(PicksPrefKey, "");
            picks = new bool[s.steps.Count];
            for (int i = 0; i < picks.Length; i++) picks[i] = i >= saved.Length || saved[i] != '0';
            return picks;
        }

        private void SavePicks()
        {
            var sb = new System.Text.StringBuilder(picks.Length);
            foreach (var p in picks) sb.Append(p ? '1' : '0');
            EditorPrefs.SetString(PicksPrefKey, sb.ToString());
        }

        private int PickedCount(StressSuiteSO s)
        {
            int n = 0;
            foreach (var p in Picks(s)) if (p) n++;
            return n;
        }

        // Suite asset kept by GUID in EditorPrefs; else the first one in the project (searched once)
        private StressSuiteSO Suite
        {
            get
            {
                if (suiteLookedUp) return suite;
                suiteLookedUp = true;
                suite = null;
                string guid = EditorPrefs.GetString(SuitePrefKey, "");
                if (guid.Length > 0) suite = AssetDatabase.LoadAssetAtPath<StressSuiteSO>(AssetDatabase.GUIDToAssetPath(guid));
                if (suite == null)
                {
                    var found = AssetDatabase.FindAssets("t:StressSuiteSO");
                    if (found.Length > 0) suite = AssetDatabase.LoadAssetAtPath<StressSuiteSO>(AssetDatabase.GUIDToAssetPath(found[0]));
                }
                return suite;
            }
        }

        // The suite's weapon, else the default asset (loaded once)
        private Combat.Weapons.WeaponSO StressRifle
        {
            get
            {
                if (Suite != null && Suite.weapon != null) return Suite.weapon;
                if (rifle == null && !rifleLookedUp) { rifle = AssetDatabase.LoadAssetAtPath<Combat.Weapons.WeaponSO>(StressRiflePath); rifleLookedUp = true; }
                return rifle;
            }
        }

        private void SetSuite(StressSuiteSO s)
        {
            suite = s;
            suiteLookedUp = true;
            if (s == null) EditorPrefs.DeleteKey(SuitePrefKey);
            else EditorPrefs.SetString(SuitePrefKey, AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(s)));
        }

        // The default runs 0-7, with the Fire element layer on run 7
        private static StressSuiteSO CreateSuite()
        {
            if (!AssetDatabase.IsValidFolder(SuiteFolder)) AssetDatabase.CreateFolder("Assets/GameData", "Testing");
            EnemyModifierSO fire = null;
            foreach (var guid in AssetDatabase.FindAssets("Element_Fire t:EnemyModifierSO"))
            {
                fire = AssetDatabase.LoadAssetAtPath<EnemyModifierSO>(AssetDatabase.GUIDToAssetPath(guid));
                if (fire != null) break;
            }
            var s = CreateInstance<StressSuiteSO>();
            s.FillDefault(fire);
            s.weapon = AssetDatabase.LoadAssetAtPath<Combat.Weapons.WeaponSO>(StressRiflePath);
            AddEffectRuns(s);
            string path = AssetDatabase.GenerateUniqueAssetPath(SuiteFolder + "/StressSuite.asset");
            AssetDatabase.CreateAsset(s, path);
            AssetDatabase.SaveAssets();
            if (fire == null) Debug.LogWarning("[AI Live] Element_Fire not found; set run 7's layer on the suite asset.");
            return s;
        }

        // Runs 8-14 hold each status (and a mix) on every enemy; 15-20 shoot each shield (and a mix) with the matching rifle
        private static void AddEffectRuns(StressSuiteSO s)
        {
            var burn = Find<Combat.Status.StatusSO>("FireBurnStatus");
            var chill = Find<Combat.Status.StatusSO>("ChillStatus");
            var conductive = Find<Combat.Status.StatusSO>("ConductiveStatus");
            var poison = Find<Combat.Status.StatusSO>("PoisonBurnStatus");
            var fracture = Find<Combat.Status.StatusSO>("FractureStatus");
            var freeze = Find<Combat.Status.StatusSO>("FreezeStatus");
            s.AddStatusRun(8, 100, burn);
            s.AddStatusRun(9, 100, chill);
            s.AddStatusRun(10, 100, conductive);
            s.AddStatusRun(11, 100, poison);
            s.AddStatusRun(12, 100, fracture);
            s.AddStatusRun(13, 100, freeze);
            s.AddStatusRun(14, 200, burn, chill, conductive, poison, fracture);

            var shields = new[] { "Ballistic", "Fire", "Frost", "Shock", "Toxic" };
            var rifles = new[] { "StressRifle", "StressRifleFire", "StressRifleFrost", "StressRifleShock", "StressRifleToxic" };
            var all = new EnemyModifierSO[shields.Length];
            for (int i = 0; i < shields.Length; i++)
            {
                all[i] = Find<EnemyModifierSO>("Shield_" + shields[i]);
                s.AddShieldRun(15 + i, 100, Find<Combat.Weapons.WeaponSO>(rifles[i]), all[i]);
            }
            s.AddShieldRun(20, 200, Find<Combat.Weapons.WeaponSO>("StressRifle"), all);
        }

        // Exact asset name match (asset search runs on a button press only)
        private static T Find<T>(string assetName) where T : Object
        {
            foreach (var guid in AssetDatabase.FindAssets($"{assetName} t:{typeof(T).Name}"))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (System.IO.Path.GetFileNameWithoutExtension(path) != assetName) continue;
                var a = AssetDatabase.LoadAssetAtPath<T>(path);
                if (a != null) return a;
            }
            Debug.LogWarning($"[AI Live] {typeof(T).Name} '{assetName}' not found; set it on the suite asset.");
            return null;
        }

        // Profiler, Scene view and Game view VSync, checked every two seconds instead of every repaint
        private void RefreshEnvironment()
        {
            if (EditorApplication.timeSinceStartup < nextEnvCheck) return;
            nextEnvCheck = EditorApplication.timeSinceStartup + 2.0;
            profilerOpen = HasOpenInstances<ProfilerWindow>();
            sceneViewOpen = HasOpenInstances<SceneView>();
            gameViewVSync = GameViewVSync();
            StressReports.EditorNote = "Game view VSync: " + gameViewVSync + (profilerOpen ? ", Profiler window open" : "") + (sceneViewOpen ? ", Scene view open" : "");
        }

        private static string GameViewVSync()
        {
            var type = typeof(EditorWindow).Assembly.GetType("UnityEditor.GameView");
            var prop = type != null ? type.GetProperty("vSyncEnabled", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic) : null;
            if (prop == null) return "unknown";
            var views = Resources.FindObjectsOfTypeAll(type);
            if (views.Length == 0) return "unknown";
            try { return (bool)prop.GetValue(views[0]) ? "on" : "off"; }
            catch (System.Exception) { return "unknown"; }
        }

        private void Notify(string path, string verb)
        {
            ShowNotification(new GUIContent(path != null ? $"{verb}: {System.IO.Path.GetFileName(path)}" : "Save failed; see the console"));
        }

        // ------------------------------------------------------------------ readout

        private void ReadoutSection(EnemyStressTest stress)
        {
            ReportsFolderRows();
            if (!Application.isPlaying || stress == null) { EditorGUILayout.HelpBox("Shows while the stress test runs in play mode.", MessageType.None); return; }

            var s = stress.Stats;
            EditorGUILayout.LabelField("Alive", stress.Filling ? $"{stress.Alive} / {stress.target} (filling)" : $"{stress.Alive} / {stress.target}");
            EditorGUILayout.LabelField("Spawned / killed", $"{stress.Spawned} / {stress.Killed}");
            EditorGUILayout.LabelField("Corpses / brains", $"{EnemyRagdoll.CorpseCount} / {EnemyBrain.Active.Count}");
            if (stress.PoolCounts(out int poolFree, out int poolTotal)) EditorGUILayout.LabelField(new GUIContent("Pool free / total", "Total going up mid-run means the pool ran dry and made new enemies."), new GUIContent($"{poolFree} / {poolTotal}"));
            EditorGUILayout.LabelField(new GUIContent("Pickups on floor / free", "Gear and coin pickups lying in the world, and pooled ones waiting."), new GUIContent($"{Combat.Loot.ItemDrop.LiveCount} gear, {Combat.Economy.CoinDrop.Live.Count} coins / {Combat.Loot.PickupPool.FreeCount}"));
            EditorGUILayout.LabelField("Window", $"{s.Seconds:0.0} s, {s.Frames} frames");

            var old = GUI.contentColor;
            GUI.contentColor = s.AvgMs <= 0f ? Color.gray : s.P95Ms <= 16.7f ? Good : s.P95Ms <= 33.4f ? Warn : Bad;
            EditorGUILayout.LabelField("Frame ms", $"avg {s.AvgMs:0.00}   p95 {s.P95Ms:0.00}   max {s.MaxMs:0.00}   ({(s.AvgMs > 0f ? 1000f / s.AvgMs : 0f):0} fps)", EditorStyles.boldLabel);
            GUI.contentColor = old;
            EditorGUILayout.LabelField("AI total ms", $"{s.AiMs:0.00}");

            EditorGUILayout.Space();
            for (int i = 0; i < stress.RowCount; i++)
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    GUILayout.Label((stress.RowIsAi(i) ? "  " : "") + stress.RowLabel(i), GUILayout.Width(EditorGUIUtility.labelWidth));
                    var r = EditorGUILayout.GetControlRect();
                    float frac = s.AvgMs > 0f ? Mathf.Clamp01(stress.RowMs(i) / s.AvgMs) : 0f;
                    EditorGUI.ProgressBar(r, frac, $"{stress.RowMs(i):0.00} ms");
                }
            }
            EditorGUILayout.HelpBox("Bars are each row's share of the average frame. Indented rows are the AI markers. Built-in rows read 0 when their marker name isn't found.", MessageType.None);
        }

        // ------------------------------------------------------------------ planning

        // Scene lookup cached until the hierarchy changes
        private GoapControllerMono Planner
        {
            get
            {
                if (Application.isPlaying && GoapControllerMono.Active != null) return GoapControllerMono.Active;
                if (!plannerLookedUp) { planner = FindFirstObjectByType<GoapControllerMono>(FindObjectsInactive.Include); plannerLookedUp = true; }
                return planner;
            }
        }

        // How often enemies re-plan by distance, and how many plans that comes to
        private void PlanningSection()
        {
            var p = Planner;
            if (p == null) { EditorGUILayout.HelpBox("No GOAP controller in the scene.", MessageType.None); return; }

            var so = new SerializedObject(p);
            so.Update();
            EditorGUILayout.PropertyField(so.FindProperty("nearRate"), new GUIContent("Near plans per second"));
            EditorGUILayout.PropertyField(so.FindProperty("nearDistance"), new GUIContent("Near up to (m)"));
            EditorGUILayout.PropertyField(so.FindProperty("midRate"), new GUIContent("Middle plans per second"));
            EditorGUILayout.PropertyField(so.FindProperty("farDistance"), new GUIContent("Middle up to (m)"));
            EditorGUILayout.PropertyField(so.FindProperty("farRate"), new GUIContent("Far plans per second"));
            EditorGUILayout.PropertyField(so.FindProperty("planEveryFrame"));
            so.ApplyModifiedProperties();

            if (Application.isPlaying)
            {
                EditorGUILayout.LabelField("Enemies near / middle / far", $"{p.NearCount} / {p.MidCount} / {p.FarCount}");
                EditorGUILayout.LabelField("Plans", $"{p.PlansPerSecond:0} per second, {p.PlansPerFrame:0.0} per frame", EditorStyles.boldLabel);
            }
            EditorGUILayout.HelpBox("Spotting the player, being hit while unaware, a broken shield or a new cover spot plans on the next frame at any distance. Values are saved per scene; changes made in play mode are lost.", MessageType.None);
        }

        // ------------------------------------------------------------------ pools

        private const float CountWidth = 56f;

        // Every pool in the open scenes: red ran out mid-run, grey used under a quarter of what was made ahead
        private void PoolsSection()
        {
            bool compile = CodeWarmup.Enabled;
            bool picked = EditorGUILayout.ToggleLeft(new GUIContent("Compile code during the warm-up", "Editor only. Compiles the game's methods on the first warm-up of a play session, so the first fight doesn't stall on it. Set it before play."), compile);
            if (picked != compile) CodeWarmup.Enabled = picked;
            bool rehearse = WarmupRehearsal.Enabled;
            picked = EditorGUILayout.ToggleLeft(new GUIContent("Rehearse effects during the warm-up", "Plays each effect once and drops a few ragdolls behind the loading screen. Nothing is killed. Builds always do it. Set it before play."), rehearse);
            if (picked != rehearse) WarmupRehearsal.Enabled = picked;

            if (!Application.isPlaying) { EditorGUILayout.HelpBox("Shows in play mode, in any scene. Dungeon runs also save a pool report to the reports folder when they end.", MessageType.None); return; }
            if (SceneWarmup.Pending) { EditorGUILayout.HelpBox("Warming up...", MessageType.None); return; }

            int max = SceneWarmup.MaxEnemies;
            var old = GUI.contentColor;
            GUI.contentColor = PoolStats.PeakEnemies > max ? Bad : old;
            EditorGUILayout.LabelField(new GUIContent("Most enemies alive", "Highest count since the last reset. Over the number warmed for means Max Enemies is too low."),
                new GUIContent($"{PoolStats.PeakEnemies} (warmed for {max}, {PoolStats.EnemiesAlive} now)"), EditorStyles.boldLabel);
            GUI.contentColor = old;

            PoolRow("Pool", "Ready", "In use", "Peak", "Created", EditorStyles.miniBoldLabel);
            string group = null;
            foreach (var s in PoolStats.Rows())
            {
                if (s.Total == 0 && s.Peak == 0) continue;
                if (s.Group != group) { group = s.Group; EditorGUILayout.LabelField(group, EditorStyles.boldLabel); }
                GUI.contentColor = s.RanOut ? Bad : s.Oversized ? Color.gray : old;
                PoolRow("  " + s.Name, s.Ready.ToString(), s.InUse.ToString(), s.Peak.ToString(), s.Created.ToString(), EditorStyles.label);
                GUI.contentColor = old;
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button(new GUIContent("Reset pool counts", "Peaks and mid-run creates start again from now."))) PoolStats.ResetCounts();
                if (GUILayout.Button("Copy pool report")) { EditorGUIUtility.systemCopyBuffer = PoolStats.Report(); ShowNotification(new GUIContent("Copied")); }
            }

            var steps = SceneWarmup.LastSteps;
            if (steps.Count > 0)
            {
                stepsOpen = EditorGUILayout.Foldout(stepsOpen, $"Last warm-up: {SceneWarmup.LastSeconds:0.00} s", true);
                if (stepsOpen)
                    foreach (var t in steps) EditorGUILayout.LabelField("  " + t.Label, $"{t.Made} in {t.Ms:0.0} ms");
            }
            EditorGUILayout.HelpBox("Ready = made ahead. Created = made mid-run because the pool was empty (red). Grey = peak under a quarter of ready. Enemy bodies in use include corpses. Counts reset after each warm-up, at each run start and on Clear.", MessageType.None);
        }

        private static void PoolRow(string name, string ready, string inUse, string peak, string created, GUIStyle style)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label(new GUIContent(name, name.Trim()), style, GUILayout.MinWidth(80), GUILayout.ExpandWidth(true));
                GUILayout.Label(ready, style, GUILayout.Width(CountWidth));
                GUILayout.Label(inUse, style, GUILayout.Width(CountWidth));
                GUILayout.Label(peak, style, GUILayout.Width(CountWidth));
                GUILayout.Label(created, style, GUILayout.Width(CountWidth));
            }
        }

        // Reports folder: editable, kept in EditorPrefs, never inside the project
        private void ReportsFolderRows()
        {
            string current = StressReports.Folder;
            using (new EditorGUILayout.HorizontalScope())
            {
                string typed = EditorGUILayout.DelayedTextField(new GUIContent("Reports folder", "Empty = the default beside the project folder."), current);
                if (typed != current) ApplyFolder(typed);
                if (GUILayout.Button("Browse", GUILayout.Width(60)))
                {
                    string picked = EditorUtility.OpenFolderPanel("Stress reports folder", current, "");
                    if (!string.IsNullOrEmpty(picked)) ApplyFolder(picked);
                }
                if (GUILayout.Button("Open folder", GUILayout.Width(84)))
                {
                    System.IO.Directory.CreateDirectory(current);
                    EditorUtility.OpenWithDefaultApp(current);
                }
            }
            if (folderWarning.Length > 0) EditorGUILayout.HelpBox(folderWarning, MessageType.Warning);
            if (StressReports.LastSaved.Length > 0) EditorGUILayout.LabelField("Last saved", System.IO.Path.GetFileName(StressReports.LastSaved), EditorStyles.miniLabel);
            using (new EditorGUILayout.HorizontalScope())
            {
                int slow = EditorGUILayout.IntSlider(new GUIContent("Slow frames per dump", "How many of the slowest frames each spike dump saves in full."), ProfilerFrameDump.SlowFrames, 1, 20);
                if (slow != ProfilerFrameDump.SlowFrames) ProfilerFrameDump.SlowFrames = slow;
                if (GUILayout.Button(new GUIContent("Dump spikes", "Saves the slowest frames the Profiler recorded since the last dump. F8 in the Game view does the same."), GUILayout.Width(90))) ProfilerFrameDump.DumpSpikes();
            }
            EditorGUILayout.HelpBox("A report saves on its own once the readout window has run after each fill. Save report and Copy report also write one.", MessageType.None);
            EditorGUILayout.Space();
        }

        private void ApplyFolder(string path)
        {
            folderWarning = StressReports.SetFolder(path) ? "" : "That folder is inside the project (the repo); reports stay in " + StressReports.Folder + ".";
        }
    }
}
