using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEditor.Profiling;
using UnityEditor.ShortcutManagement;
using UnityEditor.UIElements;
using UnityEditorInternal;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.UIElements;
using Combat.Testing;

namespace Combat.AI.EditorTools
{
    // Writes Profiler frames to text files in the stress reports folder.
    // F8 in the Game view saves the slowest recent frames; F8 in the Profiler saves the selected one.
    [InitializeOnLoad]
    public static class ProfilerFrameDump
    {
        private const int TopFlat = 40;
        private const int TopRender = 15;
        private const int TopGarbage = 40;
        // Unity opens an empty collection sample on idle frames; less than this isn't collecting
        private const double MinCollectMs = 0.05;
        private const int MaxDepth = 10;
        private const int MaxChildren = 10;
        private const double MinTreeMs = 0.3;
        private const int MaxThreads = 128;
        // Frames this close to a slow one already picked count as the same spike
        private const int SpikeGap = 3;
        // Frames after a dump that can still carry its freeze
        private const int FreezeFrames = 3;
        private const double ButtonCheckSeconds = 1.0;
        private const string ButtonName = "fps0-dump-frame";
        private const string SlowFramesKey = "FPS0.DumpSlowFrames";

        private struct FrameInfo
        {
            public int Frame, PhysicsSteps;
            public double GameMs, TotalMs, PhysicsMs, CollectMs, FinalCollectMs, GcKb, ParticleMs, ManagedMb, EnemyMs;
        }

        private class Stat
        {
            public string Name;
            public double Self, Total, Calls, Gc;
        }

        // Garbage made under one marker over every frame read
        private class Garbage
        {
            public string Name;
            public double Kb;
            public int Allocations, Frames, LastFrame = -1;
            public bool EditorOnly;
        }

        // A sample still open around the current one; its name is read only when garbage needs it
        private struct OpenSample
        {
            public int Index, End;
            public string Name;
        }

        private static readonly Dictionary<string, Garbage> garbage = new Dictionary<string, Garbage>();
        private static readonly List<OpenSample> open = new List<OpenSample>();
        private static readonly List<int> children = new List<int>();
        private static readonly Stack<int> stack = new Stack<int>();

        // Last frame covered by the previous spike dump, with its freeze
        private static int dumpedThrough = -1;
        private static bool keyPressed;
        private static double nextButtonCheck;

        // Slow frames saved per spike dump
        public static int SlowFrames
        {
            get => UnityEngine.Mathf.Clamp(EditorPrefs.GetInt(SlowFramesKey, 5), 1, 20);
            set => EditorPrefs.SetInt(SlowFramesKey, UnityEngine.Mathf.Clamp(value, 1, 20));
        }

        static ProfilerFrameDump()
        {
            Hook();
            EditorApplication.update += Tick;
            EditorApplication.playModeStateChanged += change => { if (change == PlayModeStateChange.EnteredPlayMode) Hook(); };
        }

        private static void Hook()
        {
            InputSystem.onAfterUpdate -= ReadKey;
            InputSystem.onAfterUpdate += ReadKey;
        }

        // Game view key, read in the game's own input updates
        private static void ReadKey()
        {
            if (!UnityEngine.Application.isPlaying || InputState.currentUpdateType == InputUpdateType.Editor) return;
            var kb = Keyboard.current;
            if (kb != null && kb.f8Key.wasPressedThisFrame && !kb.shiftKey.isPressed) keyPressed = true;
        }

        private static void Tick()
        {
            if (keyPressed)
            {
                keyPressed = false;
                if (ProfilerDriver.enabled) DumpSpikes();
                else
                {
                    ProfilerDriver.enabled = true;
                    Notify("Profiler was off and is recording now. Press F8 again after the next hitch.");
                }
            }

            if (EditorApplication.timeSinceStartup < nextButtonCheck) return;
            nextButtonCheck = EditorApplication.timeSinceStartup + ButtonCheckSeconds;
            if (EditorWindow.HasOpenInstances<ProfilerWindow>()) AddButtons();
        }

        // A Dump frame button in the Profiler toolbar's empty space
        private static void AddButtons()
        {
            foreach (var w in UnityEngine.Resources.FindObjectsOfTypeAll<ProfilerWindow>())
            {
                var root = w.rootVisualElement;
                if (root == null || root.Q(ButtonName) != null) continue;
                var button = new ToolbarButton(DumpSelected) { name = ButtonName, text = "Dump frame", tooltip = "Saves the selected frame to the stress reports folder (F8)." };
                button.style.position = Position.Absolute;
                button.style.top = 0;
                button.style.right = 160;
                button.style.height = 20;
                root.Add(button);
            }
        }

        [Shortcut("FPS0/Dump selected Profiler frame", typeof(ProfilerWindow), UnityEngine.KeyCode.F8)]
        private static void DumpFromProfiler() => DumpSelected();

        [MenuItem("FPS0/Profiler/Dump selected frame #F8", priority = 40)]
        private static void DumpSelected()
        {
            var windows = UnityEngine.Resources.FindObjectsOfTypeAll<ProfilerWindow>();
            int frame = windows.Length > 0 ? (int)windows[0].selectedFrameIndex : -1;
            if (frame < 0 || frame < ProfilerDriver.firstFrameIndex || frame > ProfilerDriver.lastFrameIndex)
            {
                Notify("Open the Profiler window and select a frame first.");
                return;
            }

            var sb = new StringBuilder();
            sb.AppendLine("FPS0 profiler frame dump");
            Header(sb);
            if (!WriteFrame(sb, frame, "")) { Notify($"Frame {frame} has no main thread data."); return; }
            Save($"frame_{frame}_{System.DateTime.Now:yyyy-MM-dd_HHmmss}.txt", sb, $"Saved frame {frame}");
        }

        // The slowest frames since the last dump, the one with the most garbage, a typical one, and a line for every frame
        [MenuItem("FPS0/Profiler/Dump spikes", priority = 41)]
        public static void DumpSpikes()
        {
            int first = ProfilerDriver.firstFrameIndex, last = ProfilerDriver.lastFrameIndex;
            if (dumpedThrough > last + FreezeFrames) dumpedThrough = -1;
            var frames = new List<FrameInfo>();
            garbage.Clear();
            EnemyCostTable.Clear();
            if (first >= 0)
                for (int f = System.Math.Max(first, dumpedThrough + 1); f <= last; f++)
                    if (Scan(f, out var info)) frames.Add(info);
            if (frames.Count == 0)
            {
                Notify(dumpedThrough >= 0 ? "No new game frames since the last dump." : "No game frames in the Profiler. Record some in play mode first.");
                return;
            }

            var bySpeed = new List<FrameInfo>(frames);
            bySpeed.Sort((a, b) => b.GameMs.CompareTo(a.GameMs));
            var picked = new SortedDictionary<int, string>();
            int slow = SlowFrames;
            foreach (var f in bySpeed)
            {
                if (picked.Count >= slow) break;
                bool near = false;
                foreach (int p in picked.Keys) near |= System.Math.Abs(p - f.Frame) < SpikeGap;
                if (!near) picked[f.Frame] = $"slow #{picked.Count + 1}";
            }
            var most = frames[0];
            foreach (var f in frames) if (f.GcKb > most.GcKb) most = f;
            picked[most.Frame] = picked.TryGetValue(most.Frame, out string had) ? had + ", most garbage" : "most garbage";
            var enemy = frames[0];
            foreach (var f in frames) if (f.EnemyMs > enemy.EnemyMs) enemy = f;
            if (enemy.EnemyMs > 0) picked[enemy.Frame] = picked.TryGetValue(enemy.Frame, out had) ? had + ", most enemy AI" : "most enemy AI";
            var typical = bySpeed[bySpeed.Count / 2];
            if (!picked.ContainsKey(typical.Frame)) picked[typical.Frame] = "typical";

            var sb = new StringBuilder();
            sb.AppendLine("FPS0 profiler spike dump");
            Header(sb);
            sb.AppendLine($"Frames {frames[0].Frame}-{frames[frames.Count - 1].Frame}, {frames.Count} read. Game ms = PlayerLoop only, without the editor; slow frames are ranked by it. Enemy AI = enemy scripts. Geom = particle geometry on the main thread. Collect = all garbage collection; Final = the part of it in GC.Collect, mostly the last step of a collection. Managed MB = managed memory in use, - when the Profiler's Memory module is off.");
            sb.AppendLine();
            WriteCollections(sb, frames);
            EnemyCostTable.Write(sb);
            WriteGarbage(sb, frames.Count);
            sb.AppendLine("Every frame");
            sb.AppendLine($"  {"Frame",8} {"Game ms",8} {"Frame ms",9} {"Enemy AI",9} {"Physics",8} {"Steps",6} {"GC KB",8} {"Collect",8} {"Final",8} {"Managed MB",11} {"Geom",8}");
            var geometryMs = new Dictionary<int, double>();
            foreach (var f in frames)
            {
                string note = picked.TryGetValue(f.Frame, out string label) ? "  " + label : "";
                geometryMs[f.Frame] = f.ParticleMs;
                sb.AppendLine($"  {f.Frame,8} {f.GameMs,8:0.00} {f.TotalMs,9:0.00} {f.EnemyMs,9:0.00} {f.PhysicsMs,8:0.00} {f.PhysicsSteps,6} {f.GcKb,8:0.0} {f.CollectMs,8:0.00} {f.FinalCollectMs,8:0.00} {(f.ManagedMb > 0 ? f.ManagedMb.ToString("0.0") : "-"),11} {f.ParticleMs,8:0.00}{note}");
            }
            sb.AppendLine();
            ParticleSampler.Write(sb, frames[0].Frame, frames[frames.Count - 1].Frame, geometryMs);
            foreach (var kv in picked)
            {
                sb.AppendLine("==================================================");
                WriteFrame(sb, kv.Key, $" [{kv.Value}]");
            }

            dumpedThrough = last + FreezeFrames;
            Save($"spikes_{System.DateTime.Now:yyyy-MM-dd_HHmmss}.txt", sb, $"Saved {picked.Count} of {frames.Count} frames, worst {bySpeed[0].GameMs:0.0} ms");
        }

        // One frame's game time, physics, garbage and collection time; false without game data
        private static bool Scan(int frame, out FrameInfo info)
        {
            info = new FrameInfo { Frame = frame };
            using (var view = ProfilerDriver.GetRawFrameDataView(frame, 0))
            {
                if (view == null || !view.valid) return false;
                info.TotalMs = view.frameTimeMs;
                int player = view.GetMarkerId("PlayerLoop");
                int physics = view.GetMarkerId("FixedUpdate.PhysicsFixedUpdate");
                int alloc = view.GetMarkerId("GC.Alloc");
                int incremental = view.GetMarkerId("GarbageCollector.CollectIncremental");
                int collect = view.GetMarkerId("GC.Collect");
                int geometry = view.GetMarkerId("ParticleSystem.ScheduleGeometryJobs");
                int managed = view.GetMarkerId("GC Used Memory");
                if (managed != FrameDataView.invalidMarkerId && view.HasCounterValue(managed))
                    info.ManagedMb = view.GetCounterValueAsLong(managed) / (1024.0 * 1024.0);
                // Last sample inside the current PlayerLoop and collection, so nested ones aren't counted twice
                int playerEnd = -1, collectEnd = -1, finalEnd = -1;
                open.Clear();
                EnemyCostTable.BeginFrame(frame);
                for (int i = 0; i < view.sampleCount; i++)
                {
                    int id = view.GetSampleMarkerId(i);
                    if (i <= playerEnd)
                    {
                        while (open.Count > 0 && open[open.Count - 1].End < i) open.RemoveAt(open.Count - 1);
                        int inside = view.GetSampleChildrenCountRecursive(i);
                        if (inside > 0) open.Add(new OpenSample { Index = i, End = i + inside });
                    }
                    if (id == FrameDataView.invalidMarkerId) continue;
                    if (i <= playerEnd) EnemyCostTable.Count(view, i, id);
                    if (id == collect && i > finalEnd)
                    {
                        info.FinalCollectMs += view.GetSampleTimeMs(i);
                        finalEnd = i + view.GetSampleChildrenCountRecursive(i);
                    }
                    if (id == player && i > playerEnd)
                    {
                        info.GameMs += view.GetSampleTimeMs(i);
                        playerEnd = i + view.GetSampleChildrenCountRecursive(i);
                    }
                    else if (id == physics)
                    {
                        info.PhysicsMs += view.GetSampleTimeMs(i);
                        info.PhysicsSteps++;
                    }
                    else if (id == geometry) info.ParticleMs += view.GetSampleTimeMs(i);
                    else if ((id == incremental || id == collect) && i > collectEnd)
                    {
                        info.CollectMs += view.GetSampleTimeMs(i);
                        collectEnd = i + view.GetSampleChildrenCountRecursive(i);
                    }
                    else if (id == alloc && i <= playerEnd && view.GetSampleMetadataCount(i) > 0)
                    {
                        double kb = view.GetSampleMetadataAsLong(i, 0) / 1024.0;
                        info.GcKb += kb;
                        CountGarbage(view, frame, kb);
                    }
                }
                info.EnemyMs = EnemyCostTable.EndFrame();
            }
            return info.GameMs > 0;
        }

        // Adds one allocation to the marker it was made in, named with the script method around it
        private static void CountGarbage(RawFrameDataView view, int frame, double kb)
        {
            string direct = null, method = null;
            bool editorOnly = false;
            for (int i = open.Count - 1; i >= 0 && method == null; i--)
            {
                var sample = open[i];
                if (sample.Name == null)
                {
                    sample.Name = view.GetSampleName(sample.Index);
                    open[i] = sample;
                }
                direct ??= sample.Name;
                if (EditorOnly(sample.Name)) editorOnly = true;
                if (sample.Name.EndsWith("[Invoke]", System.StringComparison.Ordinal) || sample.Name.Contains("[Coroutine")) method = sample.Name;
            }

            string name = direct ?? "PlayerLoop";
            if (method != null && method != direct) name = direct + " in " + method;
            if (!garbage.TryGetValue(name, out var g)) garbage[name] = g = new Garbage { Name = name, EditorOnly = editorOnly };
            g.Kb += kb;
            g.Allocations++;
            if (g.LastFrame == frame) return;
            g.LastFrame = frame;
            g.Frames++;
        }

        // Unity's own editor-only markers, and the message GetComponent builds in the editor when it finds nothing
        private static bool EditorOnly(string marker) =>
            marker.StartsWith("EditorOnly", System.StringComparison.Ordinal) || marker.StartsWith("GetComponentNullError", System.StringComparison.Ordinal);

        // How many collections ran, how long they took and the worst frame of them
        private static void WriteCollections(StringBuilder sb, List<FrameInfo> frames)
        {
            int runs = 0, collecting = 0, previous = -2;
            double total = 0;
            var worst = frames[0];
            foreach (var f in frames)
            {
                if (f.CollectMs < MinCollectMs) continue;
                if (f.Frame != previous + 1) runs++;
                previous = f.Frame;
                collecting++;
                total += f.CollectMs;
                if (f.CollectMs > worst.CollectMs) worst = f;
            }

            sb.AppendLine("Garbage collection (frames in a row that collect count as one collection)");
            if (collecting == 0) sb.AppendLine("  No collection ran in these frames.");
            else
            {
                sb.AppendLine($"  Collections: {runs}, over {collecting} frames, {total:0.0} ms in all.");
                sb.AppendLine($"  Worst frame: {worst.Frame}, {worst.CollectMs:0.00} ms collecting, {worst.FinalCollectMs:0.00} ms of it in the final step.");
            }
            sb.AppendLine();
        }

        // What made the most garbage over every frame read
        private static void WriteGarbage(StringBuilder sb, int frameCount)
        {
            var list = new List<Garbage>(garbage.Values);
            list.Sort((a, b) => b.Kb.CompareTo(a.Kb));
            double total = 0, editorOnly = 0;
            foreach (var g in list)
            {
                total += g.Kb;
                if (g.EditorOnly) editorOnly += g.Kb;
            }

            sb.AppendLine("Garbage by script, all frames read");
            sb.AppendLine($"  {total:0.0} KB in all, {total / frameCount:0.0} KB per frame. Editor only, so not in a build: {editorOnly:0.0} KB.");
            sb.AppendLine($"  {"Total KB",10} {"KB/frame",9} {"Allocations",12} {"Frames",7}  Made in");
            for (int i = 0; i < list.Count && i < TopGarbage; i++)
            {
                var g = list[i];
                sb.AppendLine($"  {g.Kb,10:0.0} {g.Kb / frameCount,9:0.00} {g.Allocations,12} {g.Frames,7}  {g.Name}");
            }
            sb.AppendLine();
        }

        private static void Header(StringBuilder sb)
        {
            sb.AppendLine($"Saved: {System.DateTime.Now:yyyy-MM-dd HH:mm:ss}");
            sb.AppendLine("Self = time in the marker itself; Total = including its children. Flat tables merge markers by name across the tree.");
        }

        // Marker tables and the call tree of one frame; false without main thread data
        private static bool WriteFrame(StringBuilder sb, int frame, string label)
        {
            using (var view = ProfilerDriver.GetHierarchyFrameDataView(frame, 0, HierarchyFrameDataView.ViewModes.MergeSamplesWithTheSameName, HierarchyFrameDataView.columnDontSort, false))
            {
                if (view == null || !view.valid) return false;
                sb.AppendLine($"Frame {frame}: {view.frameTimeMs:0.00} ms{label} (Profiler frames {ProfilerDriver.firstFrameIndex}-{ProfilerDriver.lastFrameIndex} loaded)");
                sb.AppendLine();
                var flat = Flatten(view);
                Table(sb, "Main thread, top by self time", flat, TopFlat, true);
                Table(sb, "Main thread, top by total time", flat, TopFlat, false);
            }

            int render = FindThread(frame, "Render Thread");
            if (render > 0)
                using (var view = ProfilerDriver.GetHierarchyFrameDataView(frame, render, HierarchyFrameDataView.ViewModes.MergeSamplesWithTheSameName, HierarchyFrameDataView.columnDontSort, false))
                    if (view != null && view.valid) Table(sb, "Render thread, top by self time", Flatten(view), TopRender, true);

            using (var tree = ProfilerDriver.GetHierarchyFrameDataView(frame, 0, HierarchyFrameDataView.ViewModes.Default, HierarchyFrameDataView.columnTotalTime, false))
            {
                if (tree != null && tree.valid)
                {
                    sb.AppendLine($"Main thread call tree (total ms, self ms, calls); children under {MinTreeMs} ms and past the top {MaxChildren} are left out");
                    Tree(sb, tree, tree.GetRootItemID(), 0);
                    sb.AppendLine();
                }
            }
            return true;
        }

        private static void Save(string file, StringBuilder sb, string message)
        {
            string path = StressReports.WriteText(StressReports.Folder, file, sb.ToString());
            Notify(path != null ? message : "Write failed; see the console.");
            if (path != null) UnityEngine.Debug.Log("[Profiler dump] Saved " + path);
        }

        // Over the window in use, else in the console
        private static void Notify(string message)
        {
            var w = EditorWindow.focusedWindow;
            if (w != null) w.ShowNotification(new UnityEngine.GUIContent(message), 2.0);
            else UnityEngine.Debug.Log("[Profiler dump] " + message);
        }

        // Every marker in the frame, merged by name
        private static List<Stat> Flatten(HierarchyFrameDataView view)
        {
            var stats = new Dictionary<string, Stat>();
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
                    if (!stats.TryGetValue(n, out var s)) stats[n] = s = new Stat { Name = n };
                    s.Self += view.GetItemColumnDataAsDouble(c, HierarchyFrameDataView.columnSelfTime);
                    s.Total += view.GetItemColumnDataAsDouble(c, HierarchyFrameDataView.columnTotalTime);
                    s.Calls += view.GetItemColumnDataAsDouble(c, HierarchyFrameDataView.columnCalls);
                    s.Gc += view.GetItemColumnDataAsDouble(c, HierarchyFrameDataView.columnGcMemory);
                }
            }
            return new List<Stat>(stats.Values);
        }

        private static void Table(StringBuilder sb, string title, List<Stat> list, int count, bool bySelf)
        {
            list.Sort((a, b) => bySelf ? b.Self.CompareTo(a.Self) : b.Total.CompareTo(a.Total));
            sb.AppendLine(title);
            sb.AppendLine($"  {"Self ms",8} {"Total ms",9} {"Calls",8} {"GC KB",8}  Marker");
            for (int i = 0; i < list.Count && i < count; i++)
            {
                var s = list[i];
                sb.AppendLine($"  {s.Self,8:0.00} {s.Total,9:0.00} {s.Calls,8:0} {s.Gc / 1024.0,8:0.0}  {s.Name}");
            }
            sb.AppendLine();
        }

        // Children by total time, indented by depth
        private static void Tree(StringBuilder sb, HierarchyFrameDataView view, int id, int depth)
        {
            if (depth >= MaxDepth) return;
            var kids = new List<int>();
            view.GetItemChildren(id, kids);
            kids.Sort((a, b) => view.GetItemColumnDataAsDouble(b, HierarchyFrameDataView.columnTotalTime)
                .CompareTo(view.GetItemColumnDataAsDouble(a, HierarchyFrameDataView.columnTotalTime)));
            for (int i = 0; i < kids.Count && i < MaxChildren; i++)
            {
                int c = kids[i];
                double total = view.GetItemColumnDataAsDouble(c, HierarchyFrameDataView.columnTotalTime);
                if (total < MinTreeMs) break;
                double self = view.GetItemColumnDataAsDouble(c, HierarchyFrameDataView.columnSelfTime);
                double calls = view.GetItemColumnDataAsDouble(c, HierarchyFrameDataView.columnCalls);
                sb.AppendLine($"{new string(' ', 2 + depth * 2)}{total,7:0.00} {self,7:0.00} {calls,6:0}  {view.GetItemName(c)}");
                Tree(sb, view, c, depth + 1);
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
    }
}
