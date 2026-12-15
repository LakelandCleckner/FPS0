using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using Combat.AI.EditorTools;
using static Combat.Progression.EditorTools.LabGui;

namespace Combat.Loading.EditorTools
{
    // Play-mode performance controls: warm-up toggles, pool counts and Profiler spike dumps, in any scene.
    public class PerformanceLiveWindow : EditorWindow
    {
        private const float CountWidth = 56f;

        private Vector2 scroll;
        private bool warmupOpen = true, poolsOpen = true, dumpsOpen = true, stepsOpen;

        [MenuItem("FPS0/Testing/Performance Live", priority = 36)]
        private static void Open() => GetWindow<PerformanceLiveWindow>("Performance Live");

        private void OnInspectorUpdate() { if (Application.isPlaying) Repaint(); }

        private void OnGUI()
        {
            scroll = EditorGUILayout.BeginScrollView(scroll);
            if (Section(ref warmupOpen, "Warm-up")) WarmupSection();
            if (Section(ref poolsOpen, "Pools")) PoolsSection();
            if (Section(ref dumpsOpen, "Profiler dumps")) DumpsSection();
            EditorGUILayout.EndScrollView();
        }

        private static bool Section(ref bool open, string title)
        {
            EditorGUILayout.Space();
            open = EditorGUILayout.Foldout(open, title, true, EditorStyles.foldoutHeader);
            return open;
        }

        // ------------------------------------------------------------------ warm-up

        private void WarmupSection()
        {
            bool compile = CodeWarmup.Enabled;
            bool picked = EditorGUILayout.ToggleLeft(new GUIContent("Compile code during the warm-up", "Editor only. Compiles the game's methods on the first warm-up of a play session, so the first fight doesn't stall on it. Set it before play."), compile);
            if (picked != compile) CodeWarmup.Enabled = picked;
            bool rehearse = WarmupRehearsal.Enabled;
            picked = EditorGUILayout.ToggleLeft(new GUIContent("Rehearse effects during the warm-up", "Plays each effect once and drops a few ragdolls behind the loading screen. Nothing is killed. Builds always do it. Set it before play."), rehearse);
            if (picked != rehearse) WarmupRehearsal.Enabled = picked;
            ShaderVariantsRow();

            if (!Application.isPlaying || SceneWarmup.Pending) return;
            var steps = SceneWarmup.LastSteps;
            if (steps.Count > 0)
            {
                stepsOpen = EditorGUILayout.Foldout(stepsOpen, $"Last warm-up: {SceneWarmup.LastSeconds:0.00} seconds", true);
                if (stepsOpen)
                    foreach (var t in steps) EditorGUILayout.LabelField("  " + t.Label, $"{t.Made} in {t.Ms:0.0} milliseconds");
            }
        }

        // Unity tracks every shader variant drawn this editor session; saved, the loading screen warms them
        private void ShaderVariantsRow()
        {
            EditorGUILayout.Space(4f);
            var saved = AssetDatabase.LoadAssetAtPath<ShaderVariantCollection>(ShaderWarmup.AssetPath);
            EditorGUILayout.LabelField("Shader variants", $"{TrackedCount("GetCurrentShaderVariantCollectionVariantCount")} tracked in {TrackedCount("GetCurrentShaderVariantCollectionShaderCount")} shaders, {(saved != null ? saved.variantCount : 0)} saved");
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button(new GUIContent("Clear tracked shader variants", "Starts tracking again from now. Clear, then play through the content to record."))) CallShaderUtil("ClearCurrentShaderVariantCollection");
                if (GUILayout.Button(new GUIContent("Save tracked shader variants", "Writes the tracked variants to " + ShaderWarmup.AssetPath + ", which the loading screen warms."))) SaveShaderVariants();
            }
        }

        private void SaveShaderVariants()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(ShaderWarmup.AssetPath));
            if (!CallShaderUtil("SaveCurrentShaderVariantCollection", ShaderWarmup.AssetPath)) return;
            AssetDatabase.ImportAsset(ShaderWarmup.AssetPath);
            ShowNotification(new GUIContent("Saved"));
        }

        // ShaderUtil keeps these internal; Graphics settings uses the same calls
        private static object ShaderUtilCall(string method, params object[] args)
        {
            var m = typeof(ShaderUtil).GetMethod(method, BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
            if (m == null) { Debug.LogWarning("ShaderUtil." + method + " not found in this Unity version."); return null; }
            return m.Invoke(null, args);
        }

        private static bool CallShaderUtil(string method, params object[] args)
        {
            try { ShaderUtilCall(method, args); return true; }
            catch (System.Exception e) { Debug.LogException(e); return false; }
        }

        private static string TrackedCount(string method)
        {
            try { return ShaderUtilCall(method)?.ToString() ?? "?"; }
            catch (System.Exception) { return "?"; }
        }

        // ------------------------------------------------------------------ pools

        // Every pool in the open scenes: red ran out mid-run, grey used under a quarter of what was made ahead
        private void PoolsSection()
        {
            if (!Application.isPlaying) { EditorGUILayout.HelpBox("Shows in play mode, in any scene. Dungeon runs also save a pool report to the reports folder (set in Stress Test) when they end.", MessageType.None); return; }
            if (SceneWarmup.Pending) { EditorGUILayout.HelpBox("Warming up...", MessageType.None); return; }

            int max = SceneWarmup.MaxEnemies;
            var old = GUI.contentColor;
            GUI.contentColor = PoolStats.PeakEnemies > max ? Bad : old;
            EditorGUILayout.LabelField(new GUIContent("Most enemies alive", "Highest count since the last reset. Over the number warmed for means Max Enemies is too low."),
                new GUIContent($"{PoolStats.PeakEnemies} (warmed for {max}, {PoolStats.EnemiesAlive} now)"), EditorStyles.boldLabel);
            GUI.contentColor = old;

            PoolRow("Pool", "Ready", "In use", "Peak", "Created", EditorStyles.miniBoldLabel);
            string group = null;
            foreach (var s in PoolStats.Rows())
            {
                if (s.Total == 0 && s.Peak == 0) continue;
                if (s.Group != group) { group = s.Group; EditorGUILayout.LabelField(group, EditorStyles.boldLabel); }
                GUI.contentColor = s.RanOut ? Bad : s.Oversized ? Color.gray : old;
                PoolRow("  " + s.Name, s.Ready.ToString(), s.InUse.ToString(), s.Peak.ToString(), s.Created.ToString(), EditorStyles.label);
                GUI.contentColor = old;
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button(new GUIContent("Reset pool counts", "Peaks and mid-run creates start again from now."))) PoolStats.ResetCounts();
                if (GUILayout.Button("Copy pool report")) { EditorGUIUtility.systemCopyBuffer = PoolStats.Report(); ShowNotification(new GUIContent("Copied")); }
            }
            EditorGUILayout.HelpBox("Ready = made ahead. Created = made mid-run because the pool was empty (red). Grey = peak under a quarter of ready. Enemy bodies in use include corpses. Counts reset after each warm-up, at each run start and on Clear.", MessageType.None);
        }

        private static void PoolRow(string name, string ready, string inUse, string peak, string created, GUIStyle style)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label(new GUIContent(name, name.Trim()), style, GUILayout.MinWidth(80), GUILayout.ExpandWidth(true));
                GUILayout.Label(ready, style, GUILayout.Width(CountWidth));
                GUILayout.Label(inUse, style, GUILayout.Width(CountWidth));
                GUILayout.Label(peak, style, GUILayout.Width(CountWidth));
                GUILayout.Label(created, style, GUILayout.Width(CountWidth));
            }
        }

        // ------------------------------------------------------------------ dumps

        private void DumpsSection()
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                int slow = EditorGUILayout.IntSlider(new GUIContent("Slow frames per dump", "How many of the slowest frames each spike dump saves in full."), ProfilerFrameDump.SlowFrames, 1, 20);
                if (slow != ProfilerFrameDump.SlowFrames) ProfilerFrameDump.SlowFrames = slow;
                if (GUILayout.Button(new GUIContent("Dump spikes", "Saves the slowest frames the Profiler recorded since the last dump. F8 in the Game view does the same."), GUILayout.Width(90))) ProfilerFrameDump.DumpSpikes();
            }
            EditorGUILayout.HelpBox("Dumps save to the reports folder, set in Stress Test.", MessageType.None);
        }
    }
}
