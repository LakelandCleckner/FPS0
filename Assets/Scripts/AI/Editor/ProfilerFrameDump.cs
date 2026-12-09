using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEditor.Profiling;
using UnityEditorInternal;
using Combat.Testing;

namespace Combat.AI.EditorTools
{
    // Writes the frame selected in the Profiler window (live or a loaded capture) to a text file in the stress reports folder.
    public static class ProfilerFrameDump
    {
        private const int TopFlat = 40;
        private const int TopRender = 15;
        private const int MaxDepth = 10;
        private const int MaxChildren = 10;
        private const double MinTreeMs = 0.3;
        private const int MaxThreads = 128;

        private class Stat
        {
            public string Name;
            public double Self, Total, Calls, Gc;
        }

        private static readonly List<int> children = new List<int>();
        private static readonly Stack<int> stack = new Stack<int>();

        [MenuItem("FPS0/Profiler/Dump selected frame", priority = 40)]
        private static void Dump()
        {
            var windows = UnityEngine.Resources.FindObjectsOfTypeAll<ProfilerWindow>();
            int frame = windows.Length > 0 ? (int)windows[0].selectedFrameIndex : -1;
            if (frame < 0 || frame < ProfilerDriver.firstFrameIndex || frame > ProfilerDriver.lastFrameIndex)
            {
                EditorUtility.DisplayDialog("Dump selected frame", "Open the Profiler window and select a frame first.", "OK");
                return;
            }

            var sb = new StringBuilder();
            sb.AppendLine("FPS0 profiler frame dump");
            sb.AppendLine($"Saved: {System.DateTime.Now:yyyy-MM-dd HH:mm:ss}");
            using (var view = ProfilerDriver.GetHierarchyFrameDataView(frame, 0, HierarchyFrameDataView.ViewModes.MergeSamplesWithTheSameName, HierarchyFrameDataView.columnDontSort, false))
            {
                if (view == null || !view.valid)
                {
                    EditorUtility.DisplayDialog("Dump selected frame", $"Frame {frame} has no main thread data.", "OK");
                    return;
                }
                sb.AppendLine($"Frame {frame}: {view.frameTimeMs:0.00} ms (Profiler frames {ProfilerDriver.firstFrameIndex}-{ProfilerDriver.lastFrameIndex} loaded)");
                sb.AppendLine("Self = time in the marker itself; Total = including its children. Flat tables merge markers by name across the tree.");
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

            string path = StressReports.WriteText(StressReports.Folder, $"frame_{frame}_{System.DateTime.Now:yyyy-MM-dd_HHmmss}.txt", sb.ToString());
            if (path != null) EditorUtility.RevealInFinder(path);
            UnityEngine.Debug.Log(path != null ? "[Profiler dump] Saved " + path : "[Profiler dump] Write failed; see the console.");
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
