using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using Combat.Attributes;
using Combat.Stats.EditorTools;

namespace Combat.Progression.EditorTools
{
    // Creates the XP settings and the player, item and mastery XP types, and adds PlayerXp and GearXp to the player in every
    // StatBootstrap scene. Safe to run again.
    public static class XpSetup
    {
        private const string Folder = "Assets/GameData/Progression/Xp";
        private const string SettingsPath = Folder + "/XpSettings.asset";

        [MenuItem("FPS0/Progression/Setup XP", priority = 702)]
        private static void Run()
        {
            var log = new List<string>();
            BootstrapScenes.EnsureFolder(Folder);

            var settings = AssetDatabase.LoadAssetAtPath<XpSettingsSO>(SettingsPath);
            if (settings == null)
            {
                settings = ScriptableObject.CreateInstance<XpSettingsSO>();
                AssetDatabase.CreateAsset(settings, SettingsPath);
                log.Add("Created " + SettingsPath + ".");
            }

            var player = Type("Player", "player", 0.1f, 0, log);
            var item = Type("Item", "item", 0f, ItemScaling.DefaultMaxLevel, log);
            var mastery = Type("Mastery", "mastery", 0.05f, 0, log);
            if (settings.player == null || settings.item == null || settings.mastery == null)
            {
                Undo.RecordObject(settings, "Link XP types");
                if (settings.player == null) settings.player = player;
                if (settings.item == null) settings.item = item;
                if (settings.mastery == null) settings.mastery = mastery;
                EditorUtility.SetDirty(settings);
                log.Add("Linked XP types.");
            }

            // PlayerXp sits next to PlayerAttributes.
            BootstrapScenes.ForEach(scene =>
            {
                bool changed = false;
                foreach (var attrs in BootstrapScenes.InScene<PlayerAttributes>(scene))
                {
                    var host = attrs.gameObject;
                    var xp = host.GetComponent<PlayerXp>();
                    if (xp == null)
                    {
                        xp = Undo.AddComponent<PlayerXp>(host);
                        log.Add($"Added PlayerXp to {host.name} ({scene.name}).");
                        changed = true;
                    }
                    if (host.GetComponent<GearXp>() == null)
                    {
                        Undo.AddComponent<GearXp>(host);
                        log.Add($"Added GearXp to {host.name} ({scene.name}).");
                        changed = true;
                    }
                    var so = new SerializedObject(xp);
                    var prop = so.FindProperty("settings");
                    if (prop.objectReferenceValue != settings)
                    {
                        prop.objectReferenceValue = settings;
                        so.ApplyModifiedProperties();
                        changed = true;
                    }
                }
                return changed;
            }, log);

            // XP bar on the HUD canvas that holds the pickup toast, sharing its style.
            BootstrapScenes.ForEach(scene =>
            {
                bool changed = false;
                foreach (var toast in BootstrapScenes.InScene<Combat.UI.PickupToast>(scene))
                {
                    var parent = toast.transform.parent;
                    if (parent == null || parent.GetComponentInChildren<Combat.UI.XpBar>(true) != null) continue;
                    var go = new GameObject("XpBar", typeof(RectTransform));
                    Undo.RegisterCreatedObjectUndo(go, "Add XP bar");
                    go.transform.SetParent(parent, false);
                    var rt = (RectTransform)go.transform;
                    rt.anchorMin = Vector2.zero;
                    rt.anchorMax = Vector2.one;
                    rt.offsetMin = rt.offsetMax = Vector2.zero;
                    var bar = go.AddComponent<Combat.UI.XpBar>();
                    var so = new SerializedObject(bar);
                    so.FindProperty("style").objectReferenceValue = new SerializedObject(toast).FindProperty("style").objectReferenceValue;
                    so.ApplyModifiedProperties();
                    log.Add($"Added XpBar under {parent.name} ({scene.name}).");
                    changed = true;
                }
                return changed;
            }, log);

            AssetDatabase.SaveAssets();
            if (log.Count == 0) log.Add("Already set up.");
            Debug.Log("[XpSetup] Done.\n" + string.Join("\n", log));
        }

        private static XpTypeSO Type(string name, string id, float ramp, int maxLevel, List<string> log)
        {
            string path = Folder + "/" + name + "Xp.asset";
            var t = AssetDatabase.LoadAssetAtPath<XpTypeSO>(path);
            if (t != null) return t;
            t = ScriptableObject.CreateInstance<XpTypeSO>();
            t.id = id;
            t.displayName = name;
            t.ramp = ramp;
            t.maxLevel = maxLevel;
            AssetDatabase.CreateAsset(t, path);
            log.Add("Created XP type " + name + ".");
            return t;
        }
    }
}
