using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Process = System.Diagnostics.Process;
using ProcessStartInfo = System.Diagnostics.ProcessStartInfo;

namespace Combat.Loading.EditorTools
{
    // One button: makes a development build of StressTest, runs it on DirectX 12 then Vulkan with pipeline state
    // recording on, and copies each recording to StreamingAssets, which the loading screen warms in builds.
    // Unity only records pipeline states in a development build, not in editor play mode.
    public static class PipelineStateRecorder
    {
        private const string SceneName = "StressTest";
        private const string ExeName = "FPS0 Pipeline Recording.exe";
        private const string Title = "Record pipeline states";
        // A run that hasn't saved by then is closed
        private const int RunTimeoutSeconds = 600;

        private static readonly (GraphicsDeviceType api, string flag, string label)[] Apis =
        {
            (GraphicsDeviceType.Direct3D12, "-force-d3d12", "DirectX 12"),
            (GraphicsDeviceType.Vulkan, "-force-vulkan", "Vulkan")
        };

        public static string TargetFolder => "Assets/StreamingAssets/" + PipelineStateWarmup.Folder;
        // Beside the project folder, with the other builds
        private static string BuildFolder => Path.GetFullPath(Path.Combine(Application.dataPath, "../../Builds/PipelineRecording"));

        public static string Label(GraphicsDeviceType api)
        {
            foreach (var a in Apis) if (a.api == api) return a.label;
            return api.ToString();
        }

        public static IEnumerable<GraphicsDeviceType> RecordedApis
        {
            get { foreach (var a in Apis) yield return a.api; }
        }

        public static bool HasRecording(GraphicsDeviceType api) => File.Exists(Path.Combine(TargetFolder, PipelineStateWarmup.FileName(api)));

        public static void Record()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) { Report("Leave play mode first, then press Record pipeline states again.", true); return; }
            string scene = FindScene();
            if (scene == null) { Report("There is no scene named " + SceneName + " in the project, so nothing was recorded.", true); return; }
            if (!EditorUtility.DisplayDialog(Title,
                "This makes a development build of " + SceneName + " in " + BuildFolder + ", then runs it twice: on DirectX 12, then on Vulkan. " +
                "It takes a few minutes and the editor is busy until it ends. Leave the game windows alone while they run.", "Record", "Cancel")) return;
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            string exe = Path.Combine(BuildFolder, ExeName);
            var lines = new List<string>();
            bool failed = false;
            try
            {
                Build(scene, exe);
                foreach (var a in Apis)
                {
                    try { lines.Add(Run(exe, a.api, a.flag, a.label)); }
                    catch (Exception e) { failed = true; lines.Add(a.label + ": " + e.Message); }
                }
            }
            catch (Exception e) { failed = true; lines.Add(e.Message); }
            finally { EditorUtility.ClearProgressBar(); }

            AssetDatabase.Refresh();
            if (!failed) lines.Add("Commit the files in " + TargetFolder + " so builds warm them.");
            Report(string.Join("\n\n", lines), failed);
        }

        // The build can't search the project, so it carries the catalog in Resources; removed again straight after
        private static void Build(string scene, string exe)
        {
            EditorUtility.DisplayProgressBar(Title, "Making the recording build", 0.1f);
            Directory.CreateDirectory(Path.GetDirectoryName(RecordingCatalog.AssetPath));
            AssetDatabase.CreateAsset(RecordingCatalog.FromProject(), RecordingCatalog.AssetPath);
            try
            {
                var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
                {
                    scenes = new[] { scene },
                    locationPathName = exe,
                    target = BuildTarget.StandaloneWindows64,
                    options = BuildOptions.Development
                });
                if (report.summary.result != BuildResult.Succeeded)
                    throw new InvalidOperationException($"The recording build didn't finish ({report.summary.result}, {report.summary.totalErrors} errors; see the Console). Nothing was recorded.");
            }
            finally { AssetDatabase.DeleteAsset(RecordingCatalog.AssetPath); }
        }

        // Runs the build on one graphics API until it saves and quits, then copies its recording into the project
        private static string Run(string exe, GraphicsDeviceType api, string flag, string label)
        {
            string output = Path.Combine(BuildFolder, PipelineStateWarmup.FileName(api));
            string summary = output + ".txt";
            string log = Path.Combine(BuildFolder, api + ".log");
            if (File.Exists(output)) File.Delete(output);
            if (File.Exists(summary)) File.Delete(summary);

            string args = $"{flag} {PipelineStateWarmup.RecordFlag} \"{output}\" -screen-fullscreen 0 -screen-width 1280 -screen-height 720 -logFile \"{log}\"";
            using (var p = Process.Start(new ProcessStartInfo(exe, args) { UseShellExecute = false }))
            {
                var start = DateTime.Now;
                while (!p.WaitForExit(250))
                {
                    double seconds = (DateTime.Now - start).TotalSeconds;
                    if (EditorUtility.DisplayCancelableProgressBar(Title, $"Recording on {label} ({seconds:0} seconds)", Mathf.Clamp01((float)(seconds / 120.0))))
                    {
                        p.Kill();
                        throw new OperationCanceledException("Cancelled, so nothing was saved for it.");
                    }
                    if (seconds > RunTimeoutSeconds)
                    {
                        p.Kill();
                        throw new TimeoutException($"Still running after {RunTimeoutSeconds / 60} minutes, so it was closed and nothing was saved. Its log: {log}");
                    }
                }
                if (p.ExitCode != PipelineStateWarmup.Saved)
                    throw new InvalidOperationException($"The build quit with code {p.ExitCode} ({Reason(p.ExitCode)}), so nothing was saved. Its log: {log}");
            }

            if (!File.Exists(output) || !File.Exists(summary))
                throw new InvalidOperationException("The build said it saved, but wrote no file, so nothing was saved. Its log: " + log);
            var parts = File.ReadAllLines(summary);
            string ranOn = parts.Length > 0 ? parts[0] : "unknown";
            if (ranOn != api.ToString())
                throw new InvalidOperationException($"The build ran on {ranOn} instead, so this computer may not support {label}. Nothing was saved for it.");

            Directory.CreateDirectory(TargetFolder);
            string target = Path.Combine(TargetFolder, PipelineStateWarmup.FileName(api));
            File.Copy(output, target, true);
            string variants = parts.Length > 1 ? parts[1] : "?";
            string states = parts.Length > 2 ? parts[2] : "?";
            return $"{label}: saved {states} pipeline states for {variants} shader variants to {target}.";
        }

        private static string Reason(int code)
        {
            switch (code)
            {
                case PipelineStateWarmup.NoWarmup: return "the warm-up never started";
                case PipelineStateWarmup.SaveFailed: return "saving failed";
                default: return "it crashed or was closed";
            }
        }

        private static string FindScene()
        {
            foreach (var guid in AssetDatabase.FindAssets(SceneName + " t:Scene"))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (Path.GetFileNameWithoutExtension(path) == SceneName) return path;
            }
            return null;
        }

        private static void Report(string message, bool failed)
        {
            if (failed) Debug.LogError("[Pipeline states] " + message);
            else Debug.Log("[Pipeline states] " + message);
            EditorUtility.DisplayDialog(failed ? "Pipeline states not recorded" : "Pipeline states recorded", message, "OK");
        }
    }
}
