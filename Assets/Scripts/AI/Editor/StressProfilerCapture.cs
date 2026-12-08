using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEditor.Profiling;
using UnityEditorInternal;
using UnityEngine.Profiling;
using Combat.Testing;

namespace Combat.AI.EditorTools
{
    // Records the Profiler for the stress suite's profile window: reads every frame as it lands, streams a .raw, writes a text breakdown.
    [InitializeOnLoad]
    public static class StressProfilerCapture
    {
        private const int TopMain = 30;
        private const int TopRender = 15;
        private const int TopSummary = 5;
        private const int MaxThreads = 128;

        private class Stat
        {
            public string Name;
            public double Self, Total, Calls, Gc;
        }

        private class Totals
        {
            public readonly Dictionary<string, Stat> Stats = new Dictionary<string, Stat>();
            public int Frames;
            public double FrameMs;
        }

        private static Totals main, render;
        private static int nextFrame, firstFrame, missed, renderThread;
        private static bool recording, oldProfileEditor;
        private static string rawPath;
        private static readonly List<int> children = new List<int>();
        private static readonly Stack<int> stack = new Stack<int>();

        static StressProfilerCapture()
        {
            StressSuiteRunner.ProfileBegin = Begin;
            StressSuiteRunner.ProfileEnd = End;
        }

        // Play mode only, not the editor; streams every frame to <stem>.raw when asked
        private static void Begin(string stem, bool saveCapture)
        {
            if (recording) Stop();
            main = new Totals();
            render = new Totals();
            nextFrame = -1;
            firstFrame = -1;
            missed = 0;
            renderThread = 0;
            rawPath = null;

            oldProfileEditor = ProfilerDriver.profileEditor;
            ProfilerDriver.ClearAllFrames();
            ProfilerDriver.profileEditor = false;
            if (saveCapture && !string.IsNullOrEmpty(stem))
            {
                // Unity adds the .raw extension itself
                Profiler.logFile = stem;
                Profiler.enableBinaryLog = true;
                rawPath = stem + ".raw";
            }
            ProfilerDriver.enabled = true;
            recording = true;
            EditorApplication.update += Poll;
        }

        // Reads the frames that landed since the last poll, before the Profiler's history drops them
        private static void Poll()
        {
            if (!recording) return;
            int first = ProfilerDriver.firstFrameIndex, last = ProfilerDriver.lastFrameIndex;
            if (first < 0 || last < first) return;
            if (nextFrame < 0) { nextFrame = first; firstFrame = first; }
            if (nextFrame < first) { missed += first - nextFrame; nextFrame = first; }
            for (int f = nextFrame; f <= last; f++)
            {
                if (renderThread == 0) renderThread = FindThread(f, "Render Thread");
                Read(f, 0, main);
                if (renderThread > 0) Read(f, renderThread, render);
            }
            nextFrame = last + 1;
        }

        private static void Stop()
        {
            EditorApplication.update -= Poll;
            recording = false;
            ProfilerDriver.enabled = false;
            Profiler.enableBinaryLog = false;
            Profiler.logFile = "";
            ProfilerDriver.profileEditor = oldProfileEditor;
        }

        // Null stem: stop without writing
        private static string End(string stem)
        {
            if (recording) Poll();
            Stop();
            if (string.IsNullOrEmpty(stem) || main == null) return null;
            if (main.Frames == 0) return "  no Profiler frames recorded\n";

            var sb = new StringBuilder();
            sb.AppendLine("FPS0 stress profile");
            sb.AppendLine($"Frames read: {main.Frames} (Profiler frames {firstFrame}-{nextFrame - 1}), missed: {missed}");
            sb.AppendLine($"Average frame: {main.FrameMs / main.Frames:0.00} ms (Profiler recording and this readout on, so above the report; per-marker times are unaffected)");
            sb.AppendLine($"Deep profiling: {(ProfilerDriver.deepProfiling ? "on" : "off")}");
            if (rawPath != null) sb.AppendLine($"Full capture: {System.IO.Path.GetFileName(rawPath)} (every frame of the window)");
            sb.AppendLine("Values are per frame. Self = time in the marker itself; Total = including its children. Markers merged by name across the tree.");
            sb.AppendLine();
            Table(sb, "Main thread, top by self time", main, TopMain, true);
            Table(sb, "Main thread, top by total time", main, TopMain, false);
            if (render.Frames > 0) Table(sb, "Render thread, top by self time", render, TopRender, true);
            else sb.AppendLine("Render thread not found in this capture.");

            StressReports.WriteText(System.IO.Path.GetDirectoryName(stem), System.IO.Path.GetFileName(stem) + "_profile.txt", sb.ToString());

            var top = new StringBuilder();
            var list = Sorted(main, true);
            for (int i = 0; i < list.Count && i < TopSummary; i++)
                top.AppendLine($"  {list[i].Self / main.Frames,7:0.00} ms self  {list[i].Name}");
            return top.ToString();
        }

        // One frame of one thread, merged into the totals by marker name
        private static void Read(int frame, int thread, Totals into)
        {
            using (var view = ProfilerDriver.GetHierarchyFrameDataView(frame, thread, HierarchyFrameDataView.ViewModes.MergeSamplesWithTheSameName, HierarchyFrameDataView.columnDontSort, false))
            {
                if (view == null || !view.valid) return;
                into.Frames++;
                into.FrameMs += view.frameTimeMs;
                stack.Clear();
                stack.Push(view.GetRootItemID());
                while (stack.Count > 0)
                {
                    int id = stack.Pop();
                    children.Clear();
                    view.GetItemChildren(id, children);
                    foreach (int c in children)
                    {
                        stack.Push(c);
                        string n = view.GetItemName(c);
                        if (!into.Stats.TryGetValue(n, out var s)) into.Stats[n] = s = new Stat { Name = n };
                        s.Self += view.GetItemColumnDataAsDouble(c, HierarchyFrameDataView.columnSelfTime);
                        s.Total += view.GetItemColumnDataAsDouble(c, HierarchyFrameDataView.columnTotalTime);
                        s.Calls += view.GetItemColumnDataAsDouble(c, HierarchyFrameDataView.columnCalls);
                        s.Gc += view.GetItemColumnDataAsDouble(c, HierarchyFrameDataView.columnGcMemory);
                    }
                }
            }
        }

        // Thread index by name in one frame; -1 when absent
        private static int FindThread(int frame, string threadName)
        {
            for (int t = 1; t < MaxThreads; t++)
            {
                using (var view = ProfilerDriver.GetRawFrameDataView(frame, t))
                {
                    if (view == null || !view.valid) return -1;
                    if (view.threadName == threadName) return t;
                }
            }
            return -1;
        }

        private static List<Stat> Sorted(Totals t, bool bySelf)
        {
            var list = new List<Stat>(t.Stats.Values);
            list.Sort((a, b) => bySelf ? b.Self.CompareTo(a.Self) : b.Total.CompareTo(a.Total));
            return list;
        }

        private static void Table(StringBuilder sb, string title, Totals t, int count, bool bySelf)
        {
            sb.AppendLine(title);
            double avgFrame = t.FrameMs / t.Frames;
            sb.AppendLine($"  {"Self ms",8} {"Total ms",9} {"% frame",8} {"Calls",8} {"GC KB",8}  Marker");
            var list = Sorted(t, bySelf);
            for (int i = 0; i < list.Count && i < count; i++)
            {
                var s = list[i];
                double self = s.Self / t.Frames, total = s.Total / t.Frames;
                double share = avgFrame > 0 ? (bySelf ? self : total) / avgFrame * 100.0 : 0;
                sb.AppendLine($"  {self,8:0.00} {total,9:0.00} {share,7:0.0}% {s.Calls / t.Frames,8:0.0} {s.Gc / t.Frames / 1024.0,8:0.0}  {s.Name}");
            }
            sb.AppendLine();
        }
    }
}
