using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Combat.Runs.EditorTools
{
    // Map inspector: a scene picker in place of the path, and a warning when runs can't load the scene.
    [CustomEditor(typeof(MapSO))]
    public class MapSOEditor : Editor
    {
        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            var path = serializedObject.FindProperty("scenePath");
            DrawPropertiesExcluding(serializedObject, "m_Script", "scenePath", "look", "variant", "squads");

            var current = AssetDatabase.LoadAssetAtPath<SceneAsset>(path.stringValue);
            var picked = (SceneAsset)EditorGUILayout.ObjectField("Scene", current, typeof(SceneAsset), false);
            if (picked != current) path.stringValue = picked != null ? AssetDatabase.GetAssetPath(picked) : "";
            SceneWarnings(path.stringValue);

            EditorGUILayout.PropertyField(serializedObject.FindProperty("look"), true);
            EditorGUILayout.PropertyField(serializedObject.FindProperty("variant"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("squads"), true);
            serializedObject.ApplyModifiedProperties();
        }

        // Missing scene, or a scene outside Build Settings, with a button to add it.
        internal static void SceneWarnings(string scenePath)
        {
            if (string.IsNullOrEmpty(scenePath)) { EditorGUILayout.HelpBox("No scene set.", MessageType.Warning); return; }
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(scenePath) == null) { EditorGUILayout.HelpBox("No scene at " + scenePath + ".", MessageType.Error); return; }
            if (InBuild(scenePath)) return;
            EditorGUILayout.HelpBox("The scene is not in Build Settings, so runs can't load it.", MessageType.Warning);
            if (GUILayout.Button("Add to Build Settings")) AddToBuild(scenePath);
        }

        internal static bool InBuild(string scenePath)
        {
            foreach (var s in EditorBuildSettings.scenes)
                if (s.path == scenePath && s.enabled) return true;
            return false;
        }

        internal static void AddToBuild(string scenePath)
        {
            var scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            scenes.RemoveAll(s => s.path == scenePath);
            scenes.Add(new EditorBuildSettingsScene(scenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();
            Debug.Log("[Maps] Added " + scenePath + " to Build Settings.");
        }
    }
}
