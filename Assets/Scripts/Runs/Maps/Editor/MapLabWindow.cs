using System.Collections.Generic;
using Unity.AI.Navigation;
using Unity.AI.Navigation.Editor;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Combat.Stats.EditorTools;

namespace Combat.Runs.EditorTools
{
    // Run maps in one place: the map list, the selected map's markers.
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
        private bool detailsOpen = true, markersOpen = true;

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

        // The map's scene if it is open in the editor (or loaded in play).
        private static Scene MapScene(MapSO map)
        {
            if (map == null || !map.HasScene) return default;
            var s = SceneManager.GetSceneByPath(map.scenePath);
            return s.IsValid() && s.isLoaded ? s : default;
        }
    }
}
