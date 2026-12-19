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
            PipelineStatesRow();

            if (!Application.isPlaying || SceneWarmup.Pending) return;
            var steps = SceneWarmup.LastSteps;
            if (steps.Count > 0)
            {
                stepsOpen = EditorGUILayout.Foldout(stepsOpen, $"Last warm-up: {SceneWarmup.LastSeconds:0.00} seconds", true);
                if (stepsOpen)
                    foreach (var t in steps) EditorGUILayout.LabelField("  " + t.Label, $"{t.Made} in {t.Ms:0.0} milliseconds");
            }
        }

        // One button records every shader variant the game draws; saved, the loading screen warms them
        private void ShaderVariantsRow()
        {
            EditorGUILayout.Space(4f);
            var saved = AssetDatabase.LoadAssetAtPath<ShaderVariantCollection>(ShaderWarmup.AssetPath);
            EditorGUILayout.LabelField("Shader variants", $"{ShaderVariantRecorder.TrackedVariants} tracked in {ShaderVariantRecorder.TrackedShaders} shaders, {(saved != null ? saved.variantCount : 0)} saved");
            string status = ShaderVariantRecorder.Status;
            if (status != null) { EditorGUILayout.HelpBox(status, MessageType.Info); return; }
            using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode))
                if (GUILayout.Button(new GUIContent("Record shader variants", "Plays StressTest with every enemy, effect, status and weapon in the project in its warm-up, saves every shader variant drawn to " + ShaderWarmup.AssetPath + ", then leaves play mode. Press it again after content changes, then commit that file.")))
                    EditorApplication.delayCall += ShaderVariantRecorder.Record;
        }

        // Builds on DirectX 12 and Vulkan warm these instead of the variant list; recording needs a build
        private void PipelineStatesRow()
        {
            EditorGUILayout.Space(4f);
            var have = new System.Collections.Generic.List<string>();
            foreach (var api in PipelineStateRecorder.RecordedApis)
                have.Add(PipelineStateRecorder.Label(api) + (PipelineStateRecorder.HasRecording(api) ? " recorded" : " not recorded"));
            EditorGUILayout.LabelField("Pipeline states", string.Join(", ", have));
            using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode))
                if (GUILayout.Button(new GUIContent("Record pipeline states", "Makes a development build of StressTest, runs it on DirectX 12 then Vulkan showing every enemy, effect, status and weapon, and saves what each recorded to " + PipelineStateRecorder.TargetFolder + ". Takes a few minutes. Press it again after content changes, then commit those files.")))
                    EditorApplication.delayCall += PipelineStateRecorder.Record;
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
