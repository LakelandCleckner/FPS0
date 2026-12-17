using System.Collections.Generic;
using Unity.AI.Navigation;
using Unity.AI.Navigation.Editor;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Combat.Encounters;
using Combat.Stats.EditorTools;

namespace Combat.Runs.EditorTools
{
    // Run maps in one place: the map list, the selected map's markers, and marker placing.
    public class MapLabWindow : EditorWindow
    {
        private const string SettingsPath = "Assets/GameData/Runs/RunSettings.asset";
        private const string MapAssetFolder = "Assets/GameData/Runs/Maps";
        private const string MapSceneFolder = "Assets/Scenes/Maps";
        private const string MarkersRoot = "Markers";

        private readonly List<MapSO> maps = new List<MapSO>();
        private MapSO selected;
        private Editor mapEditor;
        private Vector2 listScroll, scroll;
        private string newName = "";
        private bool detailsOpen = true, markersOpen = true, placeOpen = true;

        [MenuItem("FPS0/Runs/Map Lab", priority = 752)]
        private static void Open() => GetWindow<MapLabWindow>("Map Lab");

        private void OnEnable()
        {
            Refresh();
            EditorSceneManager.sceneOpened += HandleSceneChange;
            EditorSceneManager.sceneClosed += HandleSceneClosed;
        }

        private void OnDisable()
        {
            EditorSceneManager.sceneOpened -= HandleSceneChange;
            EditorSceneManager.sceneClosed -= HandleSceneClosed;
            if (mapEditor != null) DestroyImmediate(mapEditor);
        }

        private void HandleSceneChange(Scene s, OpenSceneMode m) => Repaint();
        private void HandleSceneClosed(Scene s) => Repaint();
        private void OnFocus() => Refresh();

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
            MarkerList("Player start", m.Starts);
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
            var so = new SerializedObject(entry);
            so.FindProperty("kind").enumValueIndex = (int)kind;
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

        // The map's scene if it is open in the editor (or loaded in play).
        private static Scene MapScene(MapSO map)
        {
            if (map == null || !map.HasScene) return default;
            var s = SceneManager.GetSceneByPath(map.scenePath);
            return s.IsValid() && s.isLoaded ? s : default;
        }
    }
}
