using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using Combat.Stats.EditorTools;

namespace Combat.Saving.EditorTools
{
    // Creates the save registry if missing, fills it with every saveable asset in the project and reports id problems.
    // Also rebuilds it before each player build. Safe to run again.
    public static class SaveSetup
    {
        private const string Folder = "Assets/GameData/Saving";

        [MenuItem("FPS0/Save/Setup Save", priority = 760)]
        private static void Run()
        {
            var log = new List<string>();
            var issues = Rebuild(log);
            if (issues.Count == 0) log.Add("All ids are set and unique.");
            else foreach (var i in issues) log.Add("Problem: " + i);
            string text = "[SaveSetup] Done.\n" + string.Join("\n", log);
            if (issues.Count > 0) Debug.LogWarning(text); else Debug.Log(text);
        }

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
