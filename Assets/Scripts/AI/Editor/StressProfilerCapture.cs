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
        private const int TopWorst = 20;
        private const int SlowestListed = 5;
        private const int BrokenDown = 3;
        // The editor stalls as recording starts; these first frames are left out of the slowest frames
        private const int SkipStartFrames = 30;
        private const int TopLogs = 10;
        private const int LogKeyLength = 160;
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
        // Main thread markers of the frame being read; copied into worstFrames when it's among the slowest so far
        private static Dictionary<string, Stat> frameStats;
        // Slowest first, each with its own marker breakdown; evicted breakdowns are reused
        private static readonly List<(int Frame, Totals Stats)> worstFrames = new List<(int, Totals)>(BrokenDown);
        private static readonly Stack<Totals> spareTotals = new Stack<Totals>();
        private static readonly List<(int Frame, double Ms)> slowest = new List<(int, double)>();
        // Console lines during the window, by message (first line), with their log type
        private static readonly Dictionary<string, (int Count, UnityEngine.LogType Type)> logs = new Dictionary<string, (int, UnityEngine.LogType)>();
        private static int logTotal;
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
            frameStats = new Dictionary<string, Stat>();
            worstFrames.Clear();
            spareTotals.Clear();
            slowest.Clear();
            logs.Clear();
            logTotal = 0;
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
            UnityEngine.Application.logMessageReceived += OnLog;
        }

        private static void OnLog(string message, string stackTrace, UnityEngine.LogType type)
        {
            if (!recording) return;
            logTotal++;
            string key = message ?? "";
            int nl = key.IndexOf('\n');
            if (nl >= 0) key = key.Substring(0, nl);
            if (key.Length > LogKeyLength) key = key.Substring(0, LogKeyLength) + "...";
            logs.TryGetValue(key, out var e);
            logs[key] = (e.Count + 1, type);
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
                double ms = Read(f, 0, main, frameStats);
                if (ms >= 0 && f - firstFrame >= SkipStartFrames) NoteFrame(f, ms);
                if (renderThread > 0) Read(f, renderThread, render);
            }
            nextFrame = last + 1;
        }

        private static void Stop()
        {
            EditorApplication.update -= Poll;
            UnityEngine.Application.logMessageReceived -= OnLog;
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
            if (worstFrames.Count > 0) Worst(sb);
            Logs(sb);

            StressReports.WriteText(System.IO.Path.GetDirectoryName(stem), System.IO.Path.GetFileName(stem) + "_profile.txt", sb.ToString());

            var top = new StringBuilder();
            var list = Sorted(main, true);
            for (int i = 0; i < list.Count && i < TopSummary; i++)
                top.AppendLine($"  {list[i].Self / main.Frames,7:0.00} ms self  {list[i].Name}");
            if (worstFrames.Count > 0) top.AppendLine($"  worst frame {worstFrames[0].Stats.FrameMs:0.00} ms (breakdown in the profile file)");
            if (logTotal > 0) top.AppendLine($"  {logTotal} console lines in the window");
            return top.ToString();
        }

        // Keeps the slowest frames list and full marker breakdowns of the few slowest
        private static void NoteFrame(int frame, double ms)
        {
            int at = slowest.Count;
            while (at > 0 && slowest[at - 1].Ms < ms) at--;
            if (at < SlowestListed)
            {
                slowest.Insert(at, (frame, ms));
                if (slowest.Count > SlowestListed) slowest.RemoveAt(slowest.Count - 1);
            }

            at = worstFrames.Count;
            while (at > 0 && worstFrames[at - 1].Stats.FrameMs < ms) at--;
            if (at >= BrokenDown) return;

            if (worstFrames.Count >= BrokenDown)
            {
                spareTotals.Push(worstFrames[worstFrames.Count - 1].Stats);
                worstFrames.RemoveAt(worstFrames.Count - 1);
            }
            var into = spareTotals.Count > 0 ? spareTotals.Pop() : new Totals();
            into.Frames = 1;
            into.FrameMs = ms;
            foreach (var s in into.Stats.Values) s.Self = s.Total = s.Calls = s.Gc = 0;
            foreach (var kv in frameStats)
            {
                var src = kv.Value;
                if (src.Calls <= 0) continue;
                if (!into.Stats.TryGetValue(kv.Key, out var dst)) into.Stats[kv.Key] = dst = new Stat { Name = kv.Key };
                dst.Self = src.Self;
                dst.Total = src.Total;
                dst.Calls = src.Calls;
                dst.Gc = src.Gc;
            }
            worstFrames.Insert(at, (frame, into));
        }

        private static void Worst(StringBuilder sb)
        {
            sb.Append("Slowest frames:");
            for (int i = 0; i < slowest.Count; i++) sb.Append($"{(i == 0 ? " " : ", ")}{slowest[i].Frame} ({slowest[i].Ms:0.00} ms)");
            sb.AppendLine();
            sb.AppendLine($"The first {SkipStartFrames} frames (the editor stalling as recording starts) are left out; the averages above still include them.");
            sb.AppendLine("The report's max frame is from the measure window before this one, so it may not be among these.");
            sb.AppendLine();
            for (int i = 0; i < worstFrames.Count; i++)
            {
                var (frame, t) = worstFrames[i];
                string rank = i == 0 ? "Worst frame" : $"Slow frame #{i + 1}:";
                Table(sb, $"{rank} {frame} ({t.FrameMs:0.00} ms), main thread top by self time; values are for this frame only", t, TopWorst, true);
                Table(sb, $"{rank} {frame}, main thread top by total time", t, TopWorst, false);
            }
        }

        private static void Logs(StringBuilder sb)
        {
            sb.AppendLine($"Console lines during the window: {logTotal}");
            if (logTotal == 0) { sb.AppendLine(); return; }
            var list = new List<KeyValuePair<string, (int Count, UnityEngine.LogType Type)>>(logs);
            list.Sort((a, b) => b.Value.Count.CompareTo(a.Value.Count));
            for (int i = 0; i < list.Count && i < TopLogs; i++)
                sb.AppendLine($"  {list[i].Value.Count,6}  {list[i].Value.Type,-9}  {list[i].Key}");
            if (list.Count > TopLogs) sb.AppendLine($"  ... {list.Count - TopLogs} more distinct lines");
            sb.AppendLine();
        }

        // One frame of one thread, merged into the totals by marker name; also into frameInto (reset first) when given. Returns the frame ms, or -1.
        private static double Read(int frame, int thread, Totals into, Dictionary<string, Stat> frameInto = null)
        {
            using (var view = ProfilerDriver.GetHierarchyFrameDataView(frame, thread, HierarchyFrameDataView.ViewModes.MergeSamplesWithTheSameName, HierarchyFrameDataView.columnDontSort, false))
            {
                if (view == null || !view.valid) return -1;
                if (frameInto != null)
                    foreach (var s in frameInto.Values) s.Self = s.Total = s.Calls = s.Gc = 0;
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
                        double self = view.GetItemColumnDataAsDouble(c, HierarchyFrameDataView.columnSelfTime);
                        double total = view.GetItemColumnDataAsDouble(c, HierarchyFrameDataView.columnTotalTime);
                        double calls = view.GetItemColumnDataAsDouble(c, HierarchyFrameDataView.columnCalls);
                        double gc = view.GetItemColumnDataAsDouble(c, HierarchyFrameDataView.columnGcMemory);
                        Add(into.Stats, n, self, total, calls, gc);
                        if (frameInto != null) Add(frameInto, n, self, total, calls, gc);
                    }
                }
                return view.frameTimeMs;
            }
        }

        private static void Add(Dictionary<string, Stat> stats, string name, double self, double total, double calls, double gc)
        {
            if (!stats.TryGetValue(name, out var s)) stats[name] = s = new Stat { Name = name };
            s.Self += self;
            s.Total += total;
            s.Calls += calls;
            s.Gc += gc;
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
            for (int i = 0, shown = 0; i < list.Count && shown < count; i++)
            {
                var s = list[i];
                // Markers left over from earlier frames, absent from this one
                if (s.Calls <= 0) continue;
                shown++;
                double self = s.Self / t.Frames, total = s.Total / t.Frames;
                double share = avgFrame > 0 ? (bySelf ? self : total) / avgFrame * 100.0 : 0;
                sb.AppendLine($"  {self,8:0.00} {total,9:0.00} {share,7:0.0}% {s.Calls / t.Frames,8:0.0} {s.Gc / t.Frames / 1024.0,8:0.0}  {s.Name}");
            }
            sb.AppendLine();
        }
    }
}
