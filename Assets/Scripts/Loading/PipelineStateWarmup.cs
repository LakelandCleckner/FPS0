using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;

namespace Combat.Loading
{
    // Pipeline states (shader + blend + mesh layout + render target) for DirectX 12 and Vulkan, in builds only.
    // A recording build (launched by Performance Live's Record pipeline states) traces them while it shows everything;
    // the loading screen builds the file matching the running graphics API ahead, so first draws don't stall on them.
    public static class PipelineStateWarmup
    {
        // Launch option a recording build gets, followed by the file to save
        public const string RecordFlag = "-recordPipelineStates";
        // Under StreamingAssets, one file per graphics API
        public const string Folder = "PipelineStates";
        // Exit codes a recording build quits with
        public const int Saved = 0, NoWarmup = 2, SaveFailed = 3;

        // States built per warm-up item, so the bar keeps moving
        private const int StatesPerItem = 16;
        // Frames after the warm-up ends before saving, so anything still fading out is drawn too
        private const int SettleFrames = 30;
        // Seconds from launch for the warm-up to start before the recording gives up
        private const float StartTimeout = 60f;

        private static bool warmed;
        private static string recordPath;
        private static GraphicsStateCollection trace;

        public static bool Recording => recordPath != null;

        public static string FileName(GraphicsDeviceType api) => api + ".graphicsstate";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => warmed = false;

        // Null in the editor, on DirectX 11, while recording, without a file for this graphics API, or once warm
        public static WarmupPlan.Step Step()
        {
            // The editor builds shaders its own way; pipeline states only apply to builds.
            // A check rather than #if, so the editor compiles this code too.
            if (Application.isEditor || warmed || Recording) return null;
            var api = SystemInfo.graphicsDeviceType;
            if (api != GraphicsDeviceType.Direct3D12 && api != GraphicsDeviceType.Vulkan) return null;
            string path = Path.Combine(Application.streamingAssetsPath, Folder, FileName(api));
            if (!File.Exists(path)) return null;

            var states = new GraphicsStateCollection();
            if (!states.LoadFromFile(path) || states.graphicsDeviceType != api || states.totalGraphicsStateCount == 0)
            {
                Debug.LogWarning($"[Warmup] {path} couldn't be used on {api}; warming the shader variant list instead.");
                return null;
            }

            int total = Mathf.CeilToInt(states.totalGraphicsStateCount / (float)StatesPerItem);
            return new WarmupPlan.Step
            {
                Label = $"Pipeline states ({states.totalGraphicsStateCount} for {api})",
                Total = total,
                Cost = 2f,
                Make = i =>
                {
                    if (warmed) return;
                    states.WarmUpProgressively(StatesPerItem).Complete();
                    if (states.isWarmedUp || i == total - 1) warmed = true;
                }
            };
        }

        // Recording build only: traces from before the first scene loads, so nothing is missed
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void StartRecording()
        {
            if (Application.isEditor) return;
            var args = System.Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
                if (args[i] == RecordFlag) recordPath = args[i + 1];
            if (recordPath == null) return;

            trace = new GraphicsStateCollection();
            trace.BeginTrace();
            var go = new GameObject("[Pipeline state recorder]");
            Object.DontDestroyOnLoad(go);
            go.AddComponent<Recorder>();
            Debug.Log($"[Pipeline states] Recording on {SystemInfo.graphicsDeviceType} to {recordPath}");
        }

        // Waits for the everything warm-up and rehearsal to end, saves the trace plus a summary, then quits
        private sealed class Recorder : MonoBehaviour
        {
            private IEnumerator Start()
            {
                float until = Time.realtimeSinceStartup + StartTimeout;
                while (!SceneWarmup.Pending)
                {
                    if (Time.realtimeSinceStartup > until) { Quit("The warm-up never started.", NoWarmup); yield break; }
                    yield return null;
                }
                while (SceneWarmup.Pending) yield return null;
                for (int i = 0; i < SettleFrames; i++) yield return null;

                trace.EndTrace();
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(recordPath));
                    if (File.Exists(recordPath)) File.Delete(recordPath);
                    trace.SaveToFile(recordPath);
                    if (!File.Exists(recordPath)) { Quit("Saving wrote no file.", SaveFailed); yield break; }
                    // Read by the editor for its report
                    File.WriteAllText(recordPath + ".txt", $"{SystemInfo.graphicsDeviceType}\n{trace.variantCount}\n{trace.totalGraphicsStateCount}\n");
                }
                catch (System.Exception e) { Debug.LogException(e); Quit("Saving failed.", SaveFailed); yield break; }
                Quit($"Saved {trace.variantCount} variants and {trace.totalGraphicsStateCount} pipeline states.", Saved);
            }

            private static void Quit(string message, int code)
            {
                if (code == Saved) Debug.Log("[Pipeline states] " + message);
                else Debug.LogError("[Pipeline states] " + message);
                Application.Quit(code);
            }
        }
    }
}
