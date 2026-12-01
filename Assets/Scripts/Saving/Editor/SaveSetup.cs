using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Combat.Stats.EditorTools;

namespace Combat.Saving.EditorTools
{
    // Creates and fills the save registry, reports id problems and adds a SaveManager to the Dungeon scene.
    // The registry also rebuilds before each player build. Safe to run again.
    public static class SaveSetup
    {
        private const string Folder = "Assets/GameData/Saving";
        private const string DungeonScene = "Assets/Scenes/Dungeon.unity";

        [MenuItem("FPS0/Save/Setup Save", priority = 760)]
        private static void Run()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            var log = new List<string>();
            var issues = Rebuild(log);
            AddManager(SaveRegistry.Active, log);
            if (issues.Count == 0) log.Add("All ids are set and unique.");
            else foreach (var i in issues) log.Add("Problem: " + i);
            string text = "[SaveSetup] Done.\n" + string.Join("\n", log);
            if (issues.Count > 0) Debug.LogWarning(text); else Debug.Log(text);
        }

        [MenuItem("FPS0/Save/Open Save Folder", priority = 770)]
        private static void OpenFolder()
        {
            System.IO.Directory.CreateDirectory(SaveFiles.Folder);
            string file = SaveFiles.PathOf(SaveFiles.ActiveSlot);
            EditorUtility.RevealInFinder(System.IO.File.Exists(file) ? file : SaveFiles.Folder);
        }

        [MenuItem("FPS0/Save/Delete Active Slot", priority = 771)]
        private static void DeleteActive()
        {
            int slot = SaveFiles.ActiveSlot;
            if (!SaveFiles.Exists(slot)) { Debug.Log($"[SaveSetup] Slot {slot} has no save."); return; }
            if (!EditorUtility.DisplayDialog("Delete save", $"Delete slot {slot} and its backup?", "Delete", "Cancel")) return;
            SaveFiles.Delete(slot);
            Debug.Log($"[SaveSetup] Slot {slot} deleted.");
        }

        [MenuItem("FPS0/Save/Delete Active Slot", true)]
        private static bool CanDelete() => !Application.isPlaying;

        // Creates the registry if needed, refills it from the project and returns its validation issues.
        public static List<string> Rebuild(List<string> log = null)
        {
            BootstrapScenes.EnsureFolder(Folder);
            var registry = AssetDatabase.LoadAssetAtPath<SaveRegistrySO>(SaveRegistry.AssetPath);
            if (registry == null)
            {
                registry = ScriptableObject.CreateInstance<SaveRegistrySO>();
                AssetDatabase.CreateAsset(registry, SaveRegistry.AssetPath);
                log?.Add("Created " + SaveRegistry.AssetPath + ".");
            }

            Fill(registry.weapons, "Weapons", log);
            Fill(registry.armor, "Armor", log);
            Fill(registry.perks, "Perks", log);
            Fill(registry.affixes, "Affixes", log);
            Fill(registry.armorSlots, "Armor slots", log);
            Fill(registry.ammoPools, "Ammo pools", log);
            Fill(registry.archetypes, "Archetypes", log);
            Fill(registry.xpTypes, "XP types", log);
            Fill(registry.attributes, "Attributes", log);

            registry.Invalidate();
            EditorUtility.SetDirty(registry);
            AssetDatabase.SaveAssets();
            SaveRegistry.Active = registry;
            return registry.Validate();
        }

        // One SaveManager in Dungeon, pointing at the registry.
        private static void AddManager(SaveRegistrySO registry, List<string> log)
        {
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(DungeonScene) == null) { log.Add("No Dungeon scene; run FPS0/Runs/Setup Runs first."); return; }
            var scene = SceneManager.GetSceneByPath(DungeonScene);
            bool wasOpen = scene.isLoaded;
            if (!wasOpen) scene = EditorSceneManager.OpenScene(DungeonScene, OpenSceneMode.Additive);

            SaveManager manager = null;
            foreach (var root in scene.GetRootGameObjects())
            {
                manager = root.GetComponentInChildren<SaveManager>(true);
                if (manager != null) break;
            }
            bool changed = false;
            if (manager == null)
            {
                var go = new GameObject("SaveManager");
                SceneManager.MoveGameObjectToScene(go, scene);
                manager = go.AddComponent<SaveManager>();
                log.Add("Added a SaveManager to Dungeon.");
                changed = true;
            }
            var so = new SerializedObject(manager);
            var prop = so.FindProperty("registry");
            if (prop.objectReferenceValue != registry)
            {
                prop.objectReferenceValue = registry;
                so.ApplyModifiedPropertiesWithoutUndo();
                log.Add("SaveManager uses the save registry.");
                changed = true;
            }
            if (changed) EditorSceneManager.SaveScene(scene);
            if (!wasOpen) EditorSceneManager.CloseScene(scene, true);
        }

        // Replaces the list with every asset of the type, sorted by name so the registry diffs cleanly.
        private static void Fill<T>(List<T> list, string label, List<string> log) where T : ScriptableObject
        {
            var found = new List<T>();
            foreach (var guid in AssetDatabase.FindAssets("t:" + typeof(T).Name))
            {
                var a = AssetDatabase.LoadAssetAtPath<T>(AssetDatabase.GUIDToAssetPath(guid));
                if (a != null && !found.Contains(a)) found.Add(a);
            }
            found.Sort((a, b) => string.CompareOrdinal(a.name, b.name));

            int added = 0, removed = 0;
            foreach (var a in found) if (!list.Contains(a)) added++;
            foreach (var a in list) if (a == null || !found.Contains(a)) removed++;

            list.Clear();
            list.AddRange(found);
            log?.Add($"{label}: {found.Count}" + (added + removed > 0 ? $" (+{added} / -{removed})" : ""));
        }
    }

    // Keeps builds from shipping a registry that misses newer content.
    public class SaveRegistryBuildStep : IPreprocessBuildWithReport
    {
        public int callbackOrder => 0;

        public void OnPreprocessBuild(BuildReport report)
        {
            var issues = SaveSetup.Rebuild();
            if (issues.Count > 0)
                Debug.LogError("[SaveSetup] Save registry problems; affected items won't load:\n" + string.Join("\n", issues));
        }
    }
}
