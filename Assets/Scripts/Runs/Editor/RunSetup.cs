using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Combat.Enemies;
using Combat.Stats.EditorTools;

namespace Combat.Runs.EditorTools
{
    // Creates the run settings, the Boss tier layer (from Miniboss) and the Dungeon scene (a copy of EncounterTest) with a
    // RunManager, RunRooms, PlayerRespawn, a boss health bar and the run HUD. Safe to run again.
    public static class RunSetup
    {
        private const string Folder = "Assets/GameData/Runs";
        private const string SettingsPath = Folder + "/RunSettings.asset";
        private const string SourceScene = "Assets/Scenes/EncounterTest.unity";
        private const string DungeonScene = "Assets/Scenes/Dungeon.unity";
        private const string MinibossTierPath = "Assets/GameData/Enemies/Modifiers/Tiers/Miniboss.asset";
        private const string BossTierPath = "Assets/GameData/Enemies/Modifiers/Tiers/Boss.asset";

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

            SetupBoss(settings, log);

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
            if (manager.GetComponent<PlayerRespawn>() == null)
            {
                manager.gameObject.AddComponent<PlayerRespawn>();
                log.Add("Added PlayerRespawn to the RunManager.");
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
            foreach (var toast in BootstrapScenes.InScene<Combat.UI.PickupToast>(scene))
            {
                var parent = toast.transform.parent;
                if (parent == null || parent.GetComponentInChildren<Combat.UI.BossHealthBar>(true) != null) continue;
                var go = new GameObject("BossHealthBar", typeof(RectTransform));
                go.transform.SetParent(parent, false);
                var rt = (RectTransform)go.transform;
                rt.anchorMin = Vector2.zero;
                rt.anchorMax = Vector2.one;
                rt.offsetMin = rt.offsetMax = Vector2.zero;
                var bar = go.AddComponent<Combat.UI.BossHealthBar>();
                var bso = new SerializedObject(bar);
                bso.FindProperty("style").objectReferenceValue = new SerializedObject(toast).FindProperty("style").objectReferenceValue;
                bso.ApplyModifiedPropertiesWithoutUndo();
                log.Add($"Added BossHealthBar under {parent.name}.");
                changed = true;
                break;
            }
            foreach (var toast in BootstrapScenes.InScene<Combat.UI.PickupToast>(scene))
            {
                var parent = toast.transform.parent;
                if (parent == null || parent.GetComponentInChildren<Combat.UI.RunHud>(true) != null) continue;
                var go = new GameObject("RunHud", typeof(RectTransform));
                go.transform.SetParent(parent, false);
                var rt = (RectTransform)go.transform;
                rt.anchorMin = Vector2.zero;
                rt.anchorMax = Vector2.one;
                rt.offsetMin = rt.offsetMax = Vector2.zero;
                var hud = go.AddComponent<Combat.UI.RunHud>();
                var hso = new SerializedObject(hud);
                hso.FindProperty("style").objectReferenceValue = new SerializedObject(toast).FindProperty("style").objectReferenceValue;
                hso.FindProperty("run").objectReferenceValue = manager;
                hso.FindProperty("toast").objectReferenceValue = toast;
                hso.ApplyModifiedPropertiesWithoutUndo();
                log.Add($"Added RunHud under {parent.name}.");
                changed = true;
                break;
            }
            if (changed) EditorSceneManager.SaveScene(scene);
            if (EditorSceneManager.sceneCount > 1) EditorSceneManager.CloseScene(scene, true);

            AssetDatabase.SaveAssets();
            if (log.Count == 0) log.Add("Already set up.");
            Debug.Log("[RunSetup] Done.\n" + string.Join("\n", log));
        }

        // Boss tier from a copy of Miniboss, then the run settings' boss tier and boss list.
        private static void SetupBoss(RunSettingsSO settings, List<string> log)
        {
            var tier = AssetDatabase.LoadAssetAtPath<EnemyModifierSO>(BossTierPath);
            if (tier == null && AssetDatabase.LoadAssetAtPath<EnemyModifierSO>(MinibossTierPath) != null && AssetDatabase.CopyAsset(MinibossTierPath, BossTierPath))
            {
                tier = AssetDatabase.LoadAssetAtPath<EnemyModifierSO>(BossTierPath);
                tier.displayName = "Boss";
                tier.namePrefix = "Boss";
                tier.raiseRankTo = EnemyRankRaise.Boss;
                tier.scale = 1.8f;
                tier.extraDrops = 4;
                for (int i = 0; i < tier.stats.Count; i++)
                {
                    var e = tier.stats[i];
                    if (e.stat == null) continue;
                    if (e.stat.name == "MaxHealth") e.value = 20f;
                    else if (e.stat.name == "attack_damage") e.value = 3f;
                    tier.stats[i] = e;
                }
                EditorUtility.SetDirty(tier);
                EnemyTierLayers.Invalidate();
                log.Add("Created " + BossTierPath + " from Miniboss.");
            }
            if (tier == null) log.Add("No Miniboss tier at " + MinibossTierPath + "; make a Boss tier layer and set it on the run settings.");

            if (settings.bossTier == null && tier != null)
            {
                settings.bossTier = tier;
                EditorUtility.SetDirty(settings);
                log.Add("Run bosses use the Boss tier.");
            }
            if (settings.bosses.Count == 0)
            {
                foreach (var guid in AssetDatabase.FindAssets("t:EnemyArchetypeSO"))
                {
                    var arch = AssetDatabase.LoadAssetAtPath<EnemyArchetypeSO>(AssetDatabase.GUIDToAssetPath(guid));
                    if (arch != null) settings.bosses.Add(arch);
                }
                EditorUtility.SetDirty(settings);
                log.Add($"Boss list filled with {settings.bosses.Count} archetypes.");
            }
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
