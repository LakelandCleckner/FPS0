using UnityEditor;
using UnityEngine;

namespace Combat.AI.EditorTools
{
    // Play-mode AI controls: how often enemies re-plan by distance.
    public class AILiveWindow : EditorWindow
    {
        private Vector2 scroll;
        private GoapControllerMono planner;
        private bool plannerLookedUp;

        [MenuItem("FPS0/Enemies/AI Live", priority = 30)]
        private static void Open() => GetWindow<AILiveWindow>("AI Live");

        private void OnEnable() { EditorApplication.hierarchyChanged += Forget; }
        private void OnDisable() { EditorApplication.hierarchyChanged -= Forget; }
        private void Forget() { plannerLookedUp = false; planner = null; }

        private void OnInspectorUpdate() { if (Application.isPlaying) Repaint(); }

        private void OnGUI()
        {
            scroll = EditorGUILayout.BeginScrollView(scroll);
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Planning", EditorStyles.boldLabel);
            PlanningSection();
            EditorGUILayout.EndScrollView();
        }

        // Scene lookup cached until the hierarchy changes
        private GoapControllerMono Planner
        {
            get
            {
                if (Application.isPlaying && GoapControllerMono.Active != null) return GoapControllerMono.Active;
                if (!plannerLookedUp) { planner = FindFirstObjectByType<GoapControllerMono>(FindObjectsInactive.Include); plannerLookedUp = true; }
                return planner;
            }
        }

        // How often enemies re-plan by distance, and how many plans that comes to
        private void PlanningSection()
        {
            var p = Planner;
            if (p == null) { EditorGUILayout.HelpBox("No GOAP controller in the scene.", MessageType.None); return; }

            var so = new SerializedObject(p);
            so.Update();
            EditorGUILayout.PropertyField(so.FindProperty("nearRate"), new GUIContent("Near plans per second"));
            EditorGUILayout.PropertyField(so.FindProperty("nearDistance"), new GUIContent("Near up to (meters)"));
            EditorGUILayout.PropertyField(so.FindProperty("midRate"), new GUIContent("Middle plans per second"));
            EditorGUILayout.PropertyField(so.FindProperty("farDistance"), new GUIContent("Middle up to (meters)"));
            EditorGUILayout.PropertyField(so.FindProperty("farRate"), new GUIContent("Far plans per second"));
            EditorGUILayout.PropertyField(so.FindProperty("planEveryFrame"));
            so.ApplyModifiedProperties();

            if (Application.isPlaying)
            {
                EditorGUILayout.LabelField("Enemies near / middle / far", $"{p.NearCount} / {p.MidCount} / {p.FarCount}");
                EditorGUILayout.LabelField("Plans", $"{p.PlansPerSecond:0} per second, {p.PlansPerFrame:0.0} per frame", EditorStyles.boldLabel);
            }
            EditorGUILayout.HelpBox("Spotting the player, being hit while unaware, a broken shield or a new cover spot plans on the next frame at any distance. Values are saved per scene; changes made in play mode are lost.", MessageType.None);
        }
    }
}
