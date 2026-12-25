using System.Collections.Generic;
using Unity.AI.Navigation;
using Unity.AI.Navigation.Editor;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using Combat.AI;
using Combat.Encounters;
using Combat.Stats.EditorTools;

namespace Combat.Runs.EditorTools
{
    // Run maps in one place: the map list, the selected map's markers, marker placing, validation, starting a run on a map, its waves, boss and test enemies.
    public class MapLabWindow : EditorWindow
    {
        private const string SettingsPath = "Assets/GameData/Runs/RunSettings.asset";
        private const string DungeonPath = "Assets/Scenes/Dungeon.unity";
        private const string MapAssetFolder = "Assets/GameData/Runs/Maps";
        private const string MapSceneFolder = "Assets/Scenes/Maps";
        private const string MarkersRoot = "Markers";
        private const float NavMeshReach = 1.5f;

        private struct Issue
        {
            public MessageType Type;
            public string Text;
            public Object Target;
        }

        private readonly List<MapSO> maps = new List<MapSO>();
        private readonly List<Issue> issues = new List<Issue>();
        private MapSO selected;
        private Editor mapEditor;
        private Vector2 listScroll, scroll;
        private string newName = "";
        private int runTier = 1;
        private bool detailsOpen = true, markersOpen = true, placeOpen = true, validateOpen = true, runOpen = true, wavesOpen = true, bossOpen = true, enemiesOpen = true;
        private bool validated;
        private bool entriesOpen = true;
        private readonly List<SpawnWay> entryWays = new List<SpawnWay>();
        [SerializeField] private WaveMixPreview mix = new WaveMixPreview();
        [SerializeField] private WaveSpotView spots = new WaveSpotView();
        [SerializeField] private BossPointView bossPoints = new BossPointView();
        // Empty = the next squad in line
        private EnemySquadSO squadToSend;

        [MenuItem("FPS0/Runs/Map Lab", priority = 752)]
        private static void Open() => GetWindow<MapLabWindow>("Map Lab");

        private void OnEnable()
        {
            Refresh();
            EditorSceneManager.sceneOpened += HandleSceneChange;
            EditorSceneManager.sceneClosed += HandleSceneClosed;
            SceneView.duringSceneGui += HandleSceneGUI;
        }

        private void OnDisable()
        {
            EditorSceneManager.sceneOpened -= HandleSceneChange;
            EditorSceneManager.sceneClosed -= HandleSceneClosed;
            SceneView.duringSceneGui -= HandleSceneGUI;
            if (mapEditor != null) DestroyImmediate(mapEditor);
        }

        private void HandleSceneChange(Scene s, OpenSceneMode m) { validated = false; bossPoints.Forget(); Repaint(); }
        private void HandleSceneClosed(Scene s) { validated = false; bossPoints.Forget(); Repaint(); }
        private void OnFocus()
        {
            Refresh();
            // Points may have been added or moved
            bossPoints.Reread();
        }
        private void OnInspectorUpdate()
        {
            if (!Application.isPlaying) return;
            if (selected != null) bossPoints.Apply(selected);
            Repaint();
            if (spots.Show && RunningDirector() != null) SceneView.RepaintAll();
        }

        private void HandleSceneGUI(SceneView view)
        {
            var director = spots.Show ? RunningDirector() : null;
            if (director != null) spots.DrawScene(director);
            if (bossPoints.ShowWalls) bossPoints.DrawScene();
        }

        // The wave director while a map run is going, else null.
        private static WaveDirector RunningDirector()
        {
            var run = Application.isPlaying ? RunManager.Active : null;
            var director = run != null ? run.GetComponent<WaveDirector>() : null;
            return director != null && director.Active && run.Settings.waves != null ? director : null;
        }

        private void Refresh()
        {
            maps.Clear();
            foreach (var guid in AssetDatabase.FindAssets("t:MapSO"))
            {
                var m = AssetDatabase.LoadAssetAtPath<MapSO>(AssetDatabase.GUIDToAssetPath(guid));
                if (m != null) maps.Add(m);
            }
            maps.Sort((a, b) => a.theme != b.theme ? a.theme.CompareTo(b.theme) : string.CompareOrdinal(a.Label, b.Label));
            if (selected != null && !maps.Contains(selected)) Select(null);
        }

        private void Select(MapSO map)
        {
            if (selected == map) return;
            selected = map;
            bossPoints.Forget();
            validated = false;
            issues.Clear();
            if (mapEditor != null) DestroyImmediate(mapEditor);
            mapEditor = map != null ? Editor.CreateEditor(map) : null;
        }

        private void OnGUI()
        {
            var settings = AssetDatabase.LoadAssetAtPath<RunSettingsSO>(SettingsPath);
            ListSection(settings);
            if (selected == null) { EditorGUILayout.HelpBox("Pick a map above, or make a new one.", MessageType.None); return; }

            var scene = MapScene(selected);
            scroll = EditorGUILayout.BeginScrollView(scroll);
            if (Section(ref detailsOpen, "Map: " + selected.Label)) DetailsSection(settings, scene);
            if (Section(ref markersOpen, "Markers")) MarkersSection(scene);
            if (Section(ref placeOpen, "Place markers")) PlaceSection(scene);
            if (Section(ref validateOpen, "Validate")) ValidateSection(settings, scene);
            if (Section(ref runOpen, "Start a run")) RunSection();
            if (Section(ref wavesOpen, "Waves")) WavesSection(settings);
            if (Section(ref bossOpen, "Boss")) bossPoints.Draw(selected, scene);
            if (Section(ref enemiesOpen, "Test enemies")) EnemiesSection();
            EditorGUILayout.EndScrollView();
        }

        // Scene opens, saves and dialogs run after this GUI pass, so the layout isn't broken.
        private void Later(System.Action action)
        {
            EditorApplication.delayCall += () => { action(); Repaint(); };
            GUIUtility.ExitGUI();
        }

        private static bool Section(ref bool open, string title)
        {
            EditorGUILayout.Space();
            open = EditorGUILayout.Foldout(open, title, true, EditorStyles.foldoutHeader);
            return open;
        }

        // ------------------------------------------------------------------ list

        private void ListSection(RunSettingsSO settings)
        {
            EditorGUILayout.LabelField("Maps", EditorStyles.boldLabel);
            listScroll = EditorGUILayout.BeginScrollView(listScroll, GUILayout.Height(Mathf.Clamp(maps.Count * 20f + 6f, 40f, 160f)));
            foreach (var m in maps)
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    bool inPool = settings != null && settings.maps.Contains(m);
                    string label = $"{m.Label}   ({m.theme}{(inPool ? ", in pool" : "")})";
                    var style = m == selected ? EditorStyles.boldLabel : EditorStyles.label;
                    if (GUILayout.Button(label, style)) Select(m);
                    bool loaded = MapScene(m).IsValid();
                    GUILayout.Label(loaded ? "scene open" : "", EditorStyles.miniLabel, GUILayout.Width(70));
                }
            }
            if (maps.Count == 0) GUILayout.Label("No maps yet.", EditorStyles.miniLabel);
            EditorGUILayout.EndScrollView();

            using (new EditorGUILayout.HorizontalScope())
            {
                newName = EditorGUILayout.TextField("New map name", newName);
                using (new EditorGUI.DisabledScope(string.IsNullOrWhiteSpace(newName) || Application.isPlaying))
                    if (GUILayout.Button("Make map", GUILayout.Width(90))) Later(() => MakeMap(newName.Trim()));
            }
        }

        // A map asset and its scene: ground, an empty markers object and a NavMesh surface, added to Build Settings.
        private void MakeMap(string mapName)
        {
            string file = mapName.Replace(" ", "");
            string assetPath = MapAssetFolder + "/" + file + ".asset";
            string scenePath = MapSceneFolder + "/" + file + ".unity";
            if (AssetDatabase.LoadAssetAtPath<MapSO>(assetPath) != null || AssetDatabase.LoadAssetAtPath<SceneAsset>(scenePath) != null)
            {
                EditorUtility.DisplayDialog("Make map", $"A map or scene named {file} already exists.", "OK");
                return;
            }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            BootstrapScenes.EnsureFolder(MapAssetFolder);
            BootstrapScenes.EnsureFolder(MapSceneFolder);

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var map = ScriptableObject.CreateInstance<MapSO>();
            map.id = file.ToLowerInvariant();
            map.displayName = mapName;
            map.scenePath = scenePath;

            var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.name = "Ground";
            ground.layer = LayerMask.NameToLayer("Ground");
            ground.transform.localScale = new Vector3(map.size / 10f, 1f, map.size / 10f);
            new GameObject(MarkersRoot);
            var nav = new GameObject("NavMesh");
            var surface = nav.AddComponent<NavMeshSurface>();
            surface.collectObjects = CollectObjects.All;

            EditorSceneManager.SaveScene(scene, scenePath);
            AssetDatabase.CreateAsset(map, assetPath);
            AssetDatabase.SaveAssets();
            MapSOEditor.AddToBuild(scenePath);
            Refresh();
            Select(map);
            newName = "";
            Debug.Log($"[Map Lab] Made {assetPath} and {scenePath}. Bake the NavMesh before validating.");
        }

        // ------------------------------------------------------------------ details

        private void DetailsSection(RunSettingsSO settings, Scene scene)
        {
            if (mapEditor != null) mapEditor.OnInspectorGUI();

            if (settings == null) EditorGUILayout.HelpBox("No run settings at " + SettingsPath + ". Run FPS0/Runs/Setup Runs.", MessageType.Warning);
            else
            {
                bool inPool = settings.maps.Contains(selected);
                bool want = EditorGUILayout.Toggle("In the run settings pool", inPool);
                if (want != inPool)
                {
                    Undo.RecordObject(settings, "Map pool");
                    if (want) settings.maps.Add(selected);
                    else settings.maps.Remove(selected);
                    EditorUtility.SetDirty(settings);
                }
                var mode = (RunSpaceMode)EditorGUILayout.EnumPopup("Run space", settings.mode);
                if (mode != settings.mode)
                {
                    Undo.RecordObject(settings, "Run space");
                    settings.mode = mode;
                    EditorUtility.SetDirty(settings);
                }
            }

            using (new EditorGUILayout.HorizontalScope())
            using (new EditorGUI.DisabledScope(!selected.HasScene || Application.isPlaying))
            {
                string path = selected.scenePath;
                if (GUILayout.Button(scene.IsValid() ? "Scene is open" : "Open scene") && !scene.IsValid())
                    Later(() => { if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) EditorSceneManager.OpenScene(path, OpenSceneMode.Single); });
                if (GUILayout.Button("Open next to the current scenes") && !scene.IsValid())
                    Later(() => EditorSceneManager.OpenScene(path, OpenSceneMode.Additive));
                using (new EditorGUI.DisabledScope(!scene.IsValid()))
                    if (GUILayout.Button("Bake NavMesh")) Bake(scene);
            }
        }

        private static void Bake(Scene scene)
        {
            var surfaces = new List<Object>();
            foreach (var root in scene.GetRootGameObjects())
                surfaces.AddRange(root.GetComponentsInChildren<NavMeshSurface>(true));
            if (surfaces.Count == 0) { Debug.LogWarning("[Map Lab] No NavMeshSurface in the map scene."); return; }
            NavMeshAssetManager.instance.StartBakingSurfaces(surfaces.ToArray());
            EditorSceneManager.MarkSceneDirty(scene);
            Debug.Log($"[Map Lab] Baking {surfaces.Count} NavMesh surface(s); save the scene when done.");
        }

        // ------------------------------------------------------------------ markers

        private void MarkersSection(Scene scene)
        {
            if (!scene.IsValid()) { EditorGUILayout.HelpBox("Open the map's scene to see its markers.", MessageType.None); return; }
            var m = RunMap.Read(selected, scene, includeInactive: true);
            MarkerList("Player starts", m.Starts);
            MarkerList("Spawn points", m.SpawnPoints);
            MarkerList("Entries", m.Entries);
            MarkerList("Spawn doors", m.Doors);
            MarkerList("Boss points", m.BossPoints);
            MarkerList("Respawn points", m.Respawns);
        }

        private static void MarkerList<T>(string title, List<T> list) where T : Component
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.PrefixLabel($"{title} ({list.Count})");
                using (new EditorGUILayout.VerticalScope())
                {
                    if (list.Count == 0) GUILayout.Label("none", EditorStyles.miniLabel);
                    foreach (var c in list)
                    {
                        string extra = c is EntryMarker e ? $" ({(e.Kind == EntryKind.DropIn ? "drop-in" : "climb")})" : "";
                        if (GUILayout.Button(c.name + extra, EditorStyles.miniButtonLeft)) Focus(c.gameObject);
                    }
                }
            }
        }

        private static void Focus(GameObject go)
        {
            Selection.activeGameObject = go;
            EditorGUIUtility.PingObject(go);
            if (SceneView.lastActiveSceneView != null) SceneView.lastActiveSceneView.FrameSelected();
        }

        // ------------------------------------------------------------------ place

        private void PlaceSection(Scene scene)
        {
            if (!scene.IsValid()) { EditorGUILayout.HelpBox("Open the map's scene to place markers.", MessageType.None); return; }
            if (Application.isPlaying) { EditorGUILayout.HelpBox("Leave play mode to place markers.", MessageType.None); return; }
            EditorGUILayout.HelpBox("Markers go on the ground at the centre of the Scene view.", MessageType.None);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Player start")) Place<PlayerStartMarker>(scene, "Player Start");
                if (GUILayout.Button("Spawn point")) Place<SpawnPointMarker>(scene, "Spawn Point");
                if (GUILayout.Button("Respawn point")) Place<RespawnPointMarker>(scene, "Respawn Point");
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Climb entry")) SetKind(Place<EntryMarker>(scene, "Climb Entry"), EntryKind.Climb);
                if (GUILayout.Button("Drop-in entry")) SetKind(Place<EntryMarker>(scene, "Drop-in Entry"), EntryKind.DropIn);
                if (GUILayout.Button("Boss point")) Place<BossPointMarker>(scene, "Boss Point");
                if (GUILayout.Button("Spawn door")) PlaceDoor(scene);
            }
        }

        private static T Place<T>(Scene scene, string name) where T : Component
        {
            var go = new GameObject(name);
            SceneManager.MoveGameObjectToScene(go, scene);
            go.transform.SetParent(Root(scene), true);
            go.transform.SetPositionAndRotation(Ground(), ViewFacing());
            var c = go.AddComponent<T>();
            Undo.RegisterCreatedObjectUndo(go, "Place " + name);
            EditorSceneManager.MarkSceneDirty(scene);
            Selection.activeGameObject = go;
            return c;
        }

        private static void SetKind(EntryMarker entry, EntryKind kind)
        {
            // Start point: a climb's lip just behind the marker, a drop-in's ledge spot up and behind it
            var start = new GameObject("Start").transform;
            start.SetParent(entry.transform, false);
            start.localPosition = kind == EntryKind.Climb ? new Vector3(0f, 0f, -0.8f) : new Vector3(0f, 4f, -2f);
            var so = new SerializedObject(entry);
            so.FindProperty("kind").enumValueIndex = (int)kind;
            so.FindProperty("start").objectReferenceValue = start;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        // A door with its spawn point 3 m behind and its entry point 3 m in front; the door leaf is optional.
        private static void PlaceDoor(Scene scene)
        {
            var door = Place<SpawnDoor>(scene, "Spawn Door");
            var spawn = new GameObject("Spawn Point").transform;
            spawn.SetParent(door.transform, false);
            spawn.localPosition = new Vector3(0f, 0f, -3f);
            var entry = new GameObject("Entry Point").transform;
            entry.SetParent(door.transform, false);
            entry.localPosition = new Vector3(0f, 0f, 3f);
            var so = new SerializedObject(door);
            so.FindProperty("spawnPoint").objectReferenceValue = spawn;
            so.FindProperty("entryPoint").objectReferenceValue = entry;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static Transform Root(Scene scene)
        {
            foreach (var root in scene.GetRootGameObjects())
                if (root.name == MarkersRoot) return root.transform;
            var go = new GameObject(MarkersRoot);
            SceneManager.MoveGameObjectToScene(go, scene);
            Undo.RegisterCreatedObjectUndo(go, "Markers");
            return go.transform;
        }

        // Scene view centre dropped onto the ground below it.
        private static Vector3 Ground()
        {
            var view = SceneView.lastActiveSceneView;
            Vector3 p = view != null ? view.pivot : Vector3.zero;
            if (Physics.Raycast(p + Vector3.up * 100f, Vector3.down, out var hit, 400f, ~0, QueryTriggerInteraction.Ignore)) return hit.point;
            return p;
        }

        private static Quaternion ViewFacing()
        {
            var view = SceneView.lastActiveSceneView;
            if (view == null) return Quaternion.identity;
            Vector3 f = view.rotation * Vector3.forward;
            f.y = 0f;
            return f.sqrMagnitude > 0.0001f ? Quaternion.LookRotation(f) : Quaternion.identity;
        }

        // ------------------------------------------------------------------ validate

        private void ValidateSection(RunSettingsSO settings, Scene scene)
        {
            if (GUILayout.Button("Validate")) Validate(settings, scene);
            if (!validated) return;
            if (issues.Count == 0) { EditorGUILayout.HelpBox("No problems found.", MessageType.Info); return; }
            foreach (var i in issues)
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUILayout.HelpBox(i.Text, i.Type);
                    if (i.Target != null && GUILayout.Button("Show", GUILayout.Width(50), GUILayout.Height(38)))
                    {
                        if (i.Target is GameObject go) Focus(go);
                        else { Selection.activeObject = i.Target; EditorGUIUtility.PingObject(i.Target); }
                    }
                }
            }
        }

        private void Validate(RunSettingsSO settings, Scene scene)
        {
            issues.Clear();
            validated = true;
            if (string.IsNullOrEmpty(selected.id)) Add(MessageType.Error, "The map has no id.", selected);
            foreach (var other in maps)
                if (other != selected && other.id == selected.id && !string.IsNullOrEmpty(other.id))
                    Add(MessageType.Error, $"Id '{selected.id}' is also used by {other.name}.", other);
            if (!selected.HasScene || AssetDatabase.LoadAssetAtPath<SceneAsset>(selected.scenePath) == null)
                Add(MessageType.Error, "The map has no scene.", selected);
            else if (!MapSOEditor.InBuild(selected.scenePath)) Add(MessageType.Error, "The scene is not in Build Settings.", selected);
            if (settings != null && !settings.maps.Contains(selected)) Add(MessageType.Warning, "Not in the run settings pool; only the Map Lab can start runs on it.", settings);
            if (settings != null && !settings.UsesMaps) Add(MessageType.Warning, "Run settings are on Rooms; pool runs use generated rooms.", settings);

            if (!scene.IsValid()) { Add(MessageType.Warning, "Open the map's scene to check its markers and NavMesh.", null); return; }
            var m = RunMap.Read(selected, scene, includeInactive: true);
            if (m.Starts.Count == 0) Add(MessageType.Error, "No player start.", null);
            if (m.Respawns.Count == 0) Add(MessageType.Error, "No respawn point; deaths go back to the run's player start.", null);
            if (m.BossPoints.Count == 0) Add(MessageType.Error, "No boss point.", null);
            if (m.SpawnSpotCount + m.Doors.Count == 0) Add(MessageType.Warning, "No spawn points, entries or spawn doors.", null);

            if (NavMesh.CalculateTriangulation().vertices.Length == 0) { Add(MessageType.Error, "No NavMesh. Bake it first.", null); return; }
            foreach (var c in m.Starts) OnNavMesh(c.transform.position, c.gameObject, "Player start");
            foreach (var c in m.SpawnPoints) OnNavMesh(c.transform.position, c.gameObject, "Spawn point");
            foreach (var c in m.Entries)
            {
                OnNavMesh(c.transform.position, c.gameObject, "Entry");
                if (c.Start == null) Add(MessageType.Warning, $"Entry {c.name} has no start point; it acts as a plain spawn point.", c.gameObject);
            }
            foreach (var c in m.BossPoints)
                foreach (var text in BossPointView.Check(c, scene)) Add(MessageType.Warning, $"{c.name}: {text}", c.gameObject);
            foreach (var c in m.Respawns) OnNavMesh(c.transform.position, c.gameObject, "Respawn point");
            foreach (var d in m.Doors)
            {
                if (d.SpawnPoint == null || d.EntryPoint == null) { Add(MessageType.Error, $"Spawn door {d.name} needs a spawn point and an entry point.", d.gameObject); continue; }
                OnNavMesh(d.SpawnPoint.position, d.gameObject, "Spawn door's spawn point");
                OnNavMesh(d.EntryPoint.position, d.gameObject, "Spawn door's entry point");
            }
        }

        private void OnNavMesh(Vector3 p, GameObject go, string what)
        {
            if (!NavMesh.SamplePosition(p, out _, NavMeshReach, NavMesh.AllAreas))
                Add(MessageType.Error, $"{what} {go.name} is not on the NavMesh (nothing within {NavMeshReach} m).", go);
        }

        private void Add(MessageType type, string text, Object target) => issues.Add(new Issue { Type = type, Text = text, Target = target });

        // ------------------------------------------------------------------ run

        private void RunSection()
        {
            runTier = Mathf.Max(1, EditorGUILayout.IntField("Tier", runTier));
            if (!Application.isPlaying)
            {
                EditorGUILayout.HelpBox("Opens the Dungeon, plays, and starts a run on this map. You stay in the Dungeon when it ends.", MessageType.None);
                using (new EditorGUI.DisabledScope(!selected.HasScene))
                    if (GUILayout.Button("Play a run on this map")) Later(PlayRun);
                return;
            }
            var run = RunManager.Active;
            if (run == null) { EditorGUILayout.HelpBox("No RunManager in play. Play the Dungeon.", MessageType.Warning); return; }
            if (run.GetComponent<RunMaps>() == null) EditorGUILayout.HelpBox("The RunManager has no RunMaps. Run FPS0/Runs/Setup Runs.", MessageType.Warning);
            bool can = run.CanStart(runTier);
            using (new EditorGUI.DisabledScope(!can))
                if (GUILayout.Button("Start a run on this map"))
                {
                    RunLaunch.RequestMap(selected);
                    run.ReturnToIdle();
                    run.StartRun(runTier);
                }
            if (!can) GUILayout.Label(run.InRun || run.Current == RunManager.State.Loading ? "A run is going." : $"Up to tier {run.HighestCleared + 1}, once the last run is over.", EditorStyles.miniLabel);
            else if (run.Space is RunMaps maps && maps.Current != null) GUILayout.Label("Last map: " + maps.Current.Map.Label, EditorStyles.miniLabel);
        }

        private void PlayRun()
        {
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(DungeonPath) == null) { Debug.LogWarning("[Map Lab] No Dungeon scene. Run FPS0/Runs/Setup Runs."); return; }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            var dungeon = EditorSceneManager.OpenScene(DungeonPath, OpenSceneMode.Single);
            var manager = BootstrapScenes.InScene<RunManager>(dungeon);
            if (manager.Count == 0 || manager[0].GetComponent<RunMaps>() == null)
            {
                EditorUtility.DisplayDialog("Play a run on this map", "The Dungeon's RunManager has no RunMaps, so runs there can't load maps. Run FPS0/Runs/Setup Runs first.", "OK");
                return;
            }
            MapLabLaunch.Set(selected, runTier);
            EditorApplication.EnterPlaymode();
        }

        // ------------------------------------------------------------------ waves

        private void WavesSection(RunSettingsSO settings)
        {
            if (settings != null)
            {
                var waves = (WaveSettingsSO)EditorGUILayout.ObjectField("Wave settings", settings.waves, typeof(WaveSettingsSO), false);
                if (waves != settings.waves)
                {
                    Undo.RecordObject(settings, "Wave settings");
                    settings.waves = waves;
                    EditorUtility.SetDirty(settings);
                }
                if (waves != null)
                {
                    ShootingLimit(waves);
                    mix.Draw(waves, selected);
                }
            }

            var director = RunningDirector();
            if (director == null)
            {
                EditorGUILayout.HelpBox("Start a run on a map to see its waves.", MessageType.None);
                return;
            }
            var run = RunManager.Active;
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("This run", EditorStyles.boldLabel);
            director.Paused = EditorGUILayout.Toggle(new GUIContent("Hold back new squads", "Enemies already out keep fighting."), director.Paused);
            director.TestTier = Mathf.Max(0, EditorGUILayout.IntField(new GUIContent("Enemy mix as at tier",
                "Squads, ranks and the alive target as at this tier; health and damage stay at the run's tier. 0 = the run's tier."), director.TestTier));
            var ranks = director.Ranks;
            EditorGUILayout.LabelField("Ranks", $"{ranks[0]} Minor, {ranks[1]} Major, {ranks[2]} Elite, {ranks[3]} Miniboss");
            EditorGUILayout.LabelField("Alive near you", $"{director.Near} / {director.Target}" + (director.Coming > 0 ? $", {director.Coming} coming in" : ""));
            EditorGUILayout.LabelField("Alive in all", $"{director.Alive} / {run.Settings.waves.maxAlive}, {director.Far} far behind");
            int limit = run.Settings.waves.gunnersShooting;
            EditorGUILayout.LabelField("Gunners", $"{director.Gunners}, {director.Shooting}{(limit > 0 ? " / " + limit : "")} shooting");
            EditorGUILayout.LabelField("Squads sent", director.SquadsSent > 0 ? $"{director.SquadsSent}, last {director.LastSquad} at {director.LastSpot}" : "none yet");
            EditorGUILayout.LabelField("Next squad", director.NextUp != "" ? director.NextUp + ", waiting for room" : "not picked yet");
            spots.DrawCounts(director);
            var send = SquadPicker(director);
            entriesOpen = EditorGUILayout.Foldout(entriesOpen, "Send a squad through an entry or door", true);
            if (entriesOpen) EntriesList(director, send);
        }

        // Picks the squad the send buttons use, any tier's. Null = the next in line.
        private WaveSettingsSO.SquadEntry SquadPicker(WaveDirector director)
        {
            var entries = new List<WaveSettingsSO.SquadEntry> { null };
            var labels = new List<string> { "Next in line" };
            int at = 0;
            foreach (var e in director.Mix)
            {
                if (e.Size == 0 || entries.Exists(o => o != null && o.squad == e.squad)) continue;
                if (e.squad == squadToSend) at = entries.Count;
                entries.Add(e);
                labels.Add($"{e.squad.Label} ({e.Size})");
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                at = EditorGUILayout.Popup("Squad to send", at, labels.ToArray());
                squadToSend = entries[at]?.squad;
                if (GUILayout.Button(new GUIContent("Send", "From a random usable spot. Doesn't wait for the alive target, only for the cap."), GUILayout.Width(50)) && !director.SendNow(entries[at]))
                    Debug.Log("[Map Lab] No squad sent: no usable spot, the map is full or the run isn't going.");
            }
            return entries[at];
        }

        // Every entry and door that can be played, nearest first. Distance and view don't matter here.
        private void EntriesList(WaveDirector director, WaveSettingsSO.SquadEntry send)
        {
            entryWays.Clear();
            int plain = 0;
            foreach (var w in director.Ways)
            {
                if (w.At == null) continue;
                if (w.IsEntry) entryWays.Add(w);
                else if (w.At.TryGetComponent<EntryMarker>(out _)) plain++;
            }
            Vector3 feet = AITargets.FeetOf(AITargets.Player);
            entryWays.Sort((a, b) => (a.At.position - feet).sqrMagnitude.CompareTo((b.At.position - feet).sqrMagnitude));
            foreach (var w in entryWays)
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUILayout.LabelField(w.At.name, $"{Vector3.Distance(w.At.position, feet):F0} m");
                    if (GUILayout.Button("Show", GUILayout.Width(50))) Focus(w.At.gameObject);
                    using (new EditorGUI.DisabledScope(director.InUse(w)))
                        if (GUILayout.Button("Send", GUILayout.Width(50)) && !director.SendAt(w, send))
                            Debug.Log("[Map Lab] No squad sent: the map is full or the run isn't going.");
                }
            }
            if (plain > 0) GUILayout.Label($"{plain} more have no start point, so they are plain spawn points.", EditorStyles.miniLabel);
        }

        // Works while playing; saved on the wave settings.
        private static void ShootingLimit(WaveSettingsSO waves)
        {
            int limit = EditorGUILayout.IntSlider(new GUIContent("Gunners shooting at once", "0 = no limit."), waves.gunnersShooting, 0, 30);
            if (limit == waves.gunnersShooting) return;
            Undo.RecordObject(waves, "Gunners shooting at once");
            waves.gunnersShooting = limit;
            EditorUtility.SetDirty(waves);
        }

        // ------------------------------------------------------------------ test enemies

        private void EnemiesSection()
        {
            var map = MapEnemyTest.LoadedMap;
            if (map == null)
            {
                EditorGUILayout.HelpBox("Start a run on a map first. Then spawn zombies, pistolers and riflemen in turn at its spawn points or links.", MessageType.None);
                return;
            }
            MapEnemyTest.ProtectPlayer = EditorGUILayout.Toggle(new GUIContent("Player takes no damage", "Only while test enemies are out."), MapEnemyTest.ProtectPlayer);
            if (GUILayout.Button("Spawn one at every spawn point and entry")) MapEnemyTest.SpawnAtSpawnPoints(map);
            if (GUILayout.Button("Spawn one at the top of every link")) MapEnemyTest.SpawnAtLinks(map);
            if (GUILayout.Button(new GUIContent("Walk a rifleman and a pistoler in all 8 directions", "They face you and walk, then run, each way in turn. Look at open ground first. The text over them says which way they should be moving.")))
                MapEnemyTest.WalkGunners();
            if (GunnerWalkTest.Count > 0) GUILayout.Label(GunnerWalkTest.Now, EditorStyles.miniLabel);
            using (new EditorGUI.DisabledScope(MapEnemyTest.Alive + MapEnemyTest.Waiting + GunnerWalkTest.Count == 0))
                if (GUILayout.Button("Clear test enemies")) MapEnemyTest.Clear();
            GUILayout.Label($"{map.Map.Label}: {MapEnemyTest.Alive} alive, {MapEnemyTest.Crossing} crossing a link now", EditorStyles.miniLabel);
        }

        // The map's scene if it is open in the editor (or loaded in play).
        private static Scene MapScene(MapSO map)
        {
            if (map == null || !map.HasScene) return default;
            var s = SceneManager.GetSceneByPath(map.scenePath);
            return s.IsValid() && s.isLoaded ? s : default;
        }
    }
}
