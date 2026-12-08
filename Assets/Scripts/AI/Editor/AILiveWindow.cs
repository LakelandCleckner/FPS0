using System.Collections.Generic;
using Unity.AI.Navigation;
using Unity.AI.Navigation.Editor;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Combat.Encounters;
using Combat.Enemies;
using Combat.Testing;
using static Combat.Progression.EditorTools.LabGui;

namespace Combat.AI.EditorTools
{
    // Play-mode AI controls: the enemy stress test (spawn N around the player, top-up, frame and AI cost) and its scene setup.
    public class AILiveWindow : EditorWindow
    {
        private const float GroundSize = 500f;

        private Vector2 scroll;
        private bool sceneOpen = true, stressOpen = true, readoutOpen = true;
        private EnemyStressTest cached;
        private bool lookedUp;
        private NavMeshSurface baking;
        private string folderWarning = "";

        [MenuItem("FPS0/Enemies/AI Live", priority = 30)]
        private static void Open() => GetWindow<AILiveWindow>("AI Live");

        private void OnEnable() => EditorApplication.hierarchyChanged += Forget;
        private void OnDisable() => EditorApplication.hierarchyChanged -= Forget;
        private void Forget() { lookedUp = false; cached = null; }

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
            scroll = EditorGUILayout.BeginScrollView(scroll);
            if (Section(ref sceneOpen, "Stress scene")) SceneSection();
            var stress = Stress;
            if (Section(ref stressOpen, "Stress test")) StressSection(stress);
            if (Section(ref readoutOpen, "Readout")) ReadoutSection(stress);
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
                if (GUILayout.Button("Save report")) Notify(stress.SaveReport(), "Saved");
                if (GUILayout.Button("Copy report"))
                {
                    EditorGUIUtility.systemCopyBuffer = stress.BuildReport();
                    Notify(stress.SaveReport(), "Copied and saved");
                }
            }
            if (stress.LastMessage.Length > 0) EditorGUILayout.LabelField(stress.LastMessage, EditorStyles.miniLabel);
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
            EditorGUILayout.HelpBox("A report saves on its own once the readout window has run after each fill. Save report and Copy report also write one.", MessageType.None);
            EditorGUILayout.Space();
        }

        private void ApplyFolder(string path)
        {
            folderWarning = StressReports.SetFolder(path) ? "" : "That folder is inside the project (the repo); reports stay in " + StressReports.Folder + ".";
        }
    }
}
