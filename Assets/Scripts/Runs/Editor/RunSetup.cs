using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Combat.Stats.EditorTools;

namespace Combat.Runs.EditorTools
{
    // Creates the run settings and the Dungeon scene (a copy of EncounterTest) with a RunManager and RunRooms. Safe to run again.
    public static class RunSetup
    {
        private const string Folder = "Assets/GameData/Runs";
        private const string SettingsPath = Folder + "/RunSettings.asset";
        private const string SourceScene = "Assets/Scenes/EncounterTest.unity";
        private const string DungeonScene = "Assets/Scenes/Dungeon.unity";

        [MenuItem("FPS0/Runs/Setup Runs", priority = 750)]
        private static void Run()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            var log = new List<string>();
            BootstrapScenes.EnsureFolder(Folder);

            var settings = AssetDatabase.LoadAssetAtPath<RunSettingsSO>(SettingsPath);
            if (settings == null)
            {
                settings = ScriptableObject.CreateInstance<RunSettingsSO>();
                AssetDatabase.CreateAsset(settings, SettingsPath);
                log.Add("Created " + SettingsPath + ".");
            }
            if (settings.roomSettings == null)
            {
                var guids = AssetDatabase.FindAssets("t:EncounterRoomSettingsSO");
                if (guids.Length > 0)
                {
                    Undo.RecordObject(settings, "Room settings");
                    settings.roomSettings = AssetDatabase.LoadAssetAtPath<Combat.Encounters.EncounterRoomSettingsSO>(AssetDatabase.GUIDToAssetPath(guids[0]));
                    EditorUtility.SetDirty(settings);
                    log.Add("Run rooms use " + settings.roomSettings.name + ".");
                }
                else log.Add("No EncounterRoomSettingsSO found; set Room Settings on the run settings.");
            }

            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(DungeonScene) == null)
            {
                if (!AssetDatabase.CopyAsset(SourceScene, DungeonScene)) { Debug.LogError("[RunSetup] Couldn't copy " + SourceScene + "."); return; }
                log.Add("Created " + DungeonScene + " from EncounterTest.");
            }
            AddToBuild(DungeonScene, log);

            var scene = EditorSceneManager.OpenScene(DungeonScene, OpenSceneMode.Additive);
            RunManager manager = null;
            foreach (var root in scene.GetRootGameObjects())
            {
                manager = root.GetComponentInChildren<RunManager>(true);
                if (manager != null) break;
            }
            bool changed = false;
            if (manager == null)
            {
                var go = new GameObject("RunManager");
                EditorSceneManager.MoveGameObjectToScene(go, scene);
                manager = go.AddComponent<RunManager>();
                log.Add("Added a RunManager to Dungeon.");
                changed = true;
            }
            if (manager.GetComponent<RunRooms>() == null)
            {
                manager.gameObject.AddComponent<RunRooms>();
                log.Add("Added RunRooms to the RunManager.");
                changed = true;
            }
            var so = new SerializedObject(manager);
            var prop = so.FindProperty("settings");
            if (prop.objectReferenceValue != settings)
            {
                prop.objectReferenceValue = settings;
                so.ApplyModifiedPropertiesWithoutUndo();
                changed = true;
            }
            if (changed) EditorSceneManager.SaveScene(scene);
            if (EditorSceneManager.sceneCount > 1) EditorSceneManager.CloseScene(scene, true);

            AssetDatabase.SaveAssets();
            if (log.Count == 0) log.Add("Already set up.");
            Debug.Log("[RunSetup] Done.\n" + string.Join("\n", log));
        }

        private static void AddToBuild(string path, List<string> log)
        {
            var scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            foreach (var s in scenes) if (s.path == path) return;
            scenes.Add(new EditorBuildSettingsScene(path, true));
            EditorBuildSettings.scenes = scenes.ToArray();
            log.Add("Added Dungeon to build settings.");
        }
    }
}
