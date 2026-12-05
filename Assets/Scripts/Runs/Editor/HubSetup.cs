using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Combat.Encounters;
using Combat.Interaction;
using Combat.Spawning;
using Combat.Stats.EditorTools;
using Combat.UI;

namespace Combat.Runs.EditorTools
{
    // Creates the Hub scene from a copy of Dungeon without its enemies and run parts, adds RunReturn to Dungeon and both scenes to Build Settings.
    // Safe to run again: an existing Hub only gets what it's missing.
    public static class HubSetup
    {
        private const string HubScene = "Assets/Scenes/Hub.unity";
        private const string DungeonScene = "Assets/Scenes/Dungeon.unity";
        private const string DummyPrefab = "Assets/Prefabs/Enemies/EnemyRoot_Rifleman_Base.prefab";
        private static readonly Vector3 DummySpot = new Vector3(5f, 0f, 5f);
        private static readonly Vector3 SpawnSpot = new Vector3(0f, 1f, -6f);
        private const float Size = 25f;
        private const float WallHeight = 4f;

        [MenuItem("FPS0/Runs/Setup Hub", priority = 751)]
        private static void Run()
        {
            if (EditorApplication.isPlaying) { Debug.LogWarning("[HubSetup] Leave play mode first."); return; }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            var log = new List<string>();

            bool created = AssetDatabase.LoadAssetAtPath<SceneAsset>(HubScene) == null;
            if (created)
            {
                if (!AssetDatabase.CopyAsset(DungeonScene, HubScene)) { Debug.LogError("[HubSetup] Couldn't copy " + DungeonScene + "; run FPS0/Runs/Setup Runs first."); return; }
                log.Add("Created " + HubScene + " from Dungeon.");
            }
            RunSetup.AddToBuild(HubScene, log);
            RunSetup.AddToBuild(DungeonScene, log);

            var scene = SceneManager.GetSceneByPath(HubScene);
            bool wasOpen = scene.isLoaded;
            if (!wasOpen) scene = EditorSceneManager.OpenScene(HubScene, OpenSceneMode.Additive);

            bool changed = created;
            if (created) Strip(scene);
            changed |= AddRoom(scene, log);
            changed |= AddDummy(scene, log);
            changed |= FillDummy(scene, log);
            changed |= AddInteractor(scene, log);
            changed |= AddHud<InteractPrompt>(scene, "interact prompt", log);
            changed |= AddHud<TierPicker>(scene, "tier picker", log);
            if (AddHud<TargetDummyPanel>(scene, "target dummy panel", log)) { changed = true; DrawAboveBars(scene); }
            changed |= AddBench(scene, log);
            changed |= AddBenchTab(scene, log);

            if (changed) EditorSceneManager.SaveScene(scene);
            if (!wasOpen) EditorSceneManager.CloseScene(scene, true);
            AddReturn(log);

            if (log.Count == 0) log.Add("Already set up.");
            Debug.Log("[HubSetup] Done.\n" + string.Join("\n", log));
        }

        // Enemies, rooms and run parts; the RunManager stays for highest cleared.
        private static void Strip(Scene scene)
        {
            foreach (var e in BootstrapScenes.InScene<Encounter>(scene)) if (e != null) Object.DestroyImmediate(e.gameObject);
            foreach (var s in BootstrapScenes.InScene<EnemySpawner>(scene)) if (s != null) Object.DestroyImmediate(s.gameObject);
            // Spawn keys need a spawner.
            foreach (var p in BootstrapScenes.InScene<Combat.Testing.SpawnTestProbe>(scene))
            {
                p.enabled = false;
                PrefabUtility.RecordPrefabInstancePropertyModifications(p);
            }
            // RunRooms last: the others require it.
            Remove<RunRewards>(scene);
            Remove<PlayerRespawn>(scene);
            Remove<RunDebugKeys>(scene);
            Remove<RunRooms>(scene);
        }

        private static void Remove<T>(Scene scene) where T : Component
        {
            foreach (var c in BootstrapScenes.InScene<T>(scene)) Object.DestroyImmediate(c);
        }

        // Walls around the copied floor, the Run Stone, the player's spawn and spots for later stations.
        private static bool AddRoom(Scene scene, List<string> log)
        {
            if (BootstrapScenes.InScene<RunStone>(scene).Count > 0) return false;

            var root = new GameObject("Hub Room");
            SceneManager.MoveGameObjectToScene(root, scene);
            GameObject floor = null;
            foreach (var go in scene.GetRootGameObjects()) if (go.name == "GroundBase") floor = go;
            if (floor == null)
            {
                floor = Box(root.transform, "Floor", Vector3.zero, new Vector3(Size, 0.1f, Size), null);
                floor.layer = LayerMask.NameToLayer("Ground");
            }
            var material = floor.GetComponent<Renderer>().sharedMaterial;

            float half = Size * 0.5f, y = WallHeight * 0.5f;
            Box(root.transform, "Wall N", new Vector3(0f, y, half), new Vector3(Size, WallHeight, 0.3f), material);
            Box(root.transform, "Wall S", new Vector3(0f, y, -half), new Vector3(Size, WallHeight, 0.3f), material);
            Box(root.transform, "Wall E", new Vector3(half, y, 0f), new Vector3(0.3f, WallHeight, Size), material);
            Box(root.transform, "Wall W", new Vector3(-half, y, 0f), new Vector3(0.3f, WallHeight, Size), material);

            Box(root.transform, "Run Stone", new Vector3(0f, 1.25f, 8f), new Vector3(1.2f, 2.4f, 0.5f), null).AddComponent<RunStone>();

            for (int i = 0; i < 3; i++)
            {
                var spot = new GameObject("Station Spot " + (i + 1));
                spot.transform.SetParent(root.transform, false);
                spot.transform.localPosition = new Vector3(-9f, 0.05f, -5f + i * 5f);
            }

            foreach (var m in BootstrapScenes.InScene<PlayerMovement>(scene))
            {
                m.transform.SetPositionAndRotation(SpawnSpot, Quaternion.identity);
                PrefabUtility.RecordPrefabInstancePropertyModifications(m.transform);
            }
            log.Add("Added the hub room and Run Stone.");
            return true;
        }

        // The upgrade bench on the first station spot, along the west wall.
        private static bool AddBench(Scene scene, List<string> log)
        {
            if (BootstrapScenes.InScene<Combat.Economy.UpgradeBench>(scene).Count > 0) return false;
            Transform spot = null;
            foreach (var t in BootstrapScenes.InScene<Transform>(scene)) if (t.name == "Station Spot 1") { spot = t; break; }
            if (spot == null) { log.Add("No Station Spot 1 in Hub; the upgrade bench wasn't added."); return false; }

            var bench = Box(spot.parent, "Upgrade Bench", spot.localPosition + new Vector3(0f, 0.5f, 0f), new Vector3(0.8f, 1f, 1.8f), null);
            bench.AddComponent<Combat.Economy.UpgradeBench>();
            log.Add("Added the upgrade bench at Station Spot 1.");
            return true;
        }

        // The inventory screen's bench tab, which the upgrade bench opens.
        private static bool AddBenchTab(Scene scene, List<string> log)
        {
            var screens = BootstrapScenes.InScene<InventoryScreen>(scene);
            if (screens.Count == 0) { log.Add("No inventory screen in Hub; the bench tab wasn't added."); return false; }
            return Combat.UI.EditorTools.InventoryScreenBuilder.AddBench(screens[0], log);
        }

        // An enemy body beside the Run Stone, facing the spawn; TargetDummy turns it into a target.
        private static bool AddDummy(Scene scene, List<string> log)
        {
            if (BootstrapScenes.InScene<TargetDummy>(scene).Count > 0) return false;
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(DummyPrefab);
            if (prefab == null) { log.Add("No " + DummyPrefab + "; the target dummy wasn't added."); return false; }

            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
            go.name = "Target Dummy";
            Vector3 face = SpawnSpot - DummySpot;
            face.y = 0f;
            go.transform.SetPositionAndRotation(DummySpot, Quaternion.LookRotation(face));
            go.AddComponent<TargetDummy>();
            log.Add("Added the target dummy.");
            return true;
        }

        // Every archetype and damage type in the project on the dummy, for its resistance presets.
        private static bool FillDummy(Scene scene, List<string> log)
        {
            var dummies = BootstrapScenes.InScene<TargetDummy>(scene);
            if (dummies.Count == 0) return false;
            var so = new SerializedObject(dummies[0]);
            bool changed = SetList<Combat.Enemies.EnemyArchetypeSO>(so.FindProperty("archetypes"));
            changed |= SetList<Combat.Core.DamageTypeSO>(so.FindProperty("damageTypes"));
            if (!changed) return false;
            so.ApplyModifiedPropertiesWithoutUndo();
            log.Add("Filled the target dummy's archetypes and damage types.");
            return true;
        }

        // All assets of a type, by name; true when the list changed.
        private static bool SetList<T>(SerializedProperty list) where T : Object
        {
            var all = new List<T>();
            foreach (var guid in AssetDatabase.FindAssets("t:" + typeof(T).Name))
            {
                var a = AssetDatabase.LoadAssetAtPath<T>(AssetDatabase.GUIDToAssetPath(guid));
                if (a != null) all.Add(a);
            }
            all.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
            bool same = list.arraySize == all.Count;
            for (int i = 0; same && i < all.Count; i++) same = list.GetArrayElementAtIndex(i).objectReferenceValue == all[i];
            if (same) return false;
            list.arraySize = all.Count;
            for (int i = 0; i < all.Count; i++) list.GetArrayElementAtIndex(i).objectReferenceValue = all[i];
            return true;
        }

        private static GameObject Box(Transform parent, string name, Vector3 position, Vector3 size, Material material)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = position;
            go.transform.localScale = size;
            if (material != null) go.GetComponent<Renderer>().sharedMaterial = material;
            return go;
        }

        // RunReturn on the Dungeon's RunManager, so launched runs come back here.
        private static void AddReturn(List<string> log)
        {
            var scene = SceneManager.GetSceneByPath(DungeonScene);
            bool wasOpen = scene.isLoaded;
            if (!wasOpen) scene = EditorSceneManager.OpenScene(DungeonScene, OpenSceneMode.Additive);
            var managers = BootstrapScenes.InScene<RunManager>(scene);
            if (managers.Count == 0) log.Add("No RunManager in Dungeon; run FPS0/Runs/Setup Runs.");
            else if (managers[0].GetComponent<RunReturn>() == null)
            {
                managers[0].gameObject.AddComponent<RunReturn>();
                EditorSceneManager.SaveScene(scene);
                log.Add("Added RunReturn to the Dungeon's RunManager.");
            }
            if (!wasOpen) EditorSceneManager.CloseScene(scene, true);
        }

        private static bool AddInteractor(Scene scene, List<string> log)
        {
            if (BootstrapScenes.InScene<Interactor>(scene).Count > 0) return false;
            var players = BootstrapScenes.InScene<PlayerMovement>(scene);
            if (players.Count == 0) { log.Add("No player in Hub; add one and run this again."); return false; }
            players[0].gameObject.AddComponent<Interactor>();
            log.Add("Added an Interactor to the player.");
            return true;
        }

        // Right after the health bars: over them, under menus like the tier picker.
        private static void DrawAboveBars(Scene scene)
        {
            var panels = BootstrapScenes.InScene<TargetDummyPanel>(scene);
            var bars = BootstrapScenes.InScene<EnemyHealthBars>(scene);
            if (panels.Count == 0) return;
            var t = panels[0].transform;
            if (bars.Count > 0 && bars[0].transform.parent == t.parent) t.SetSiblingIndex(bars[0].transform.GetSiblingIndex() + 1);
            else t.SetSiblingIndex(0);
        }

        // A full-screen HUD element next to the pickup toast, using its style.
        private static bool AddHud<T>(Scene scene, string label, List<string> log) where T : MonoBehaviour
        {
            if (BootstrapScenes.InScene<T>(scene).Count > 0) return false;
            var toasts = BootstrapScenes.InScene<PickupToast>(scene);
            if (toasts.Count == 0) { log.Add($"No HUD in Hub; the {label} wasn't added."); return false; }

            var go = new GameObject(typeof(T).Name, typeof(RectTransform));
            go.transform.SetParent(toasts[0].transform.parent, false);
            UIKit.Stretch((RectTransform)go.transform);
            var so = new SerializedObject(go.AddComponent<T>());
            so.FindProperty("style").objectReferenceValue = new SerializedObject(toasts[0]).FindProperty("style").objectReferenceValue;
            so.ApplyModifiedPropertiesWithoutUndo();
            log.Add($"Added the {label} to the HUD.");
            return true;
        }
    }
}
