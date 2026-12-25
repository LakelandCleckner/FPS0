using System;
using System.Collections.Generic;
using System.Text;
using UnityEditor.Profiling;

namespace Combat.AI.EditorTools
{
    // What each part of the enemy AI costs over every frame a spike dump reads, from Unity's marker per script and AIProfiling's.
    public static class EnemyCostTable
    {
        private enum Kind
        {
            Script,   // an enemy script's own update; these add up to the total
            Search,   // inside the scripts, already part of their time
            Inside,
            Plan,
            Engine    // Unity's own navigation, outside the scripts
        }

        private class Part
        {
            public string Name;
            public Kind Kind;
            // This frame
            public double Ms;
            public int Calls;
            // All frames
            public double Total, Worst;
            public long TotalCalls;
            public int WorstFrame = -1, MostCalls;
        }

        private static readonly List<Part> parts = new List<Part>();
        private static readonly Dictionary<string, Part> byClass = new Dictionary<string, Part>();
        private static readonly Dictionary<string, Part> byMarker = new Dictionary<string, Part>();
        // Marker ids already looked up in this dump; null = not enemy AI
        private static readonly Dictionary<int, Part> byId = new Dictionary<int, Part>();

        // Named like enemy scripts, but debug tools and the HUD
        private static readonly HashSet<string> ignored = new HashSet<string> { "EnemyAIDebugOverlay", "EnemyStressTest", "EnemyHealthBars" };
        private static readonly HashSet<string> updates = new HashSet<string> { "Update", "LateUpdate", "FixedUpdate", "OnAnimatorMove", "OnAnimatorIK", "MoveNext" };

        private static readonly Part brain = Script("Decisions, searches included", "EnemyBrain");
        private static readonly Part planning = Script("Planning");
        private static readonly Part gun = Script("Gun: aiming and firing", "EnemyRangedAttack");
        private static readonly Part other = Script("Other enemy scripts");
        private static readonly Part plans = Marker("Plans", Kind.Plan, AIProfiling.PlanName);

        private static int frame, scriptEnd, frames, worstFrame, mostSearches;
        private static double total, worst;
        private static long totalSearches;

        static EnemyCostTable()
        {
            Script("Carrying out the plan", "AgentBehaviour");
            Script("Sight and hearing", "EnemyPerception");
            Script("Movement", "EnemyMover");
            Script("Climbs, drops and jumps", "EnemyTraversal", "TraversalRootMotion");
            Script("Gun and arm posing", "EnemyWeaponModel");
            Script("Gunner animation", "EnemyShooterAnimator");
            Script("Melee", "EnemyMeleeAttack");
            Script("Hit reactions", "EnemyHitReaction");

            Marker("Find a firing point", Kind.Search, AIProfiling.FiringPointName);
            Marker("Find cover to fight from", Kind.Search, AIProfiling.CoverName);
            Marker("Find cover for a broken shield", Kind.Search, AIProfiling.ShieldCoverName);
            Marker("Guess where the player comes out", Kind.Search, AIProfiling.ExitName);
            Marker("Find a hidden way in (calls = parts of a search)", Kind.Search, AIProfiling.HiddenWayName);
            Marker("Find a short dash", Kind.Search, AIProfiling.DashName);
            Marker("Check for an ally in the line of fire", Kind.Inside, AIProfiling.LineOfFireName);
            Marker("Ask for a path while chasing", Kind.Inside, AIProfiling.ChasePathName);

            Marker("Paths and crowd, before scripts", Kind.Engine, "PreUpdate.AIUpdate");
            Marker("Paths and crowd, after scripts", Kind.Engine, "PreLateUpdate.AIUpdatePostScript");
        }

        private static Part Script(string name, params string[] classes)
        {
            var part = new Part { Name = name, Kind = Kind.Script };
            parts.Add(part);
            foreach (string c in classes) byClass[c] = part;
            return part;
        }

        private static Part Marker(string name, Kind kind, string marker)
        {
            var part = new Part { Name = name, Kind = kind };
            parts.Add(part);
            byMarker[marker] = part;
            return part;
        }

        public static void Clear()
        {
            byId.Clear();
            frames = mostSearches = 0;
            worstFrame = -1;
            total = worst = 0;
            totalSearches = 0;
            foreach (var p in parts)
            {
                p.Total = p.Worst = 0;
                p.TotalCalls = 0;
                p.MostCalls = 0;
                p.WorstFrame = -1;
            }
        }

        public static void BeginFrame(int index)
        {
            frame = index;
            scriptEnd = -1;
            foreach (var p in parts)
            {
                p.Ms = 0;
                p.Calls = 0;
            }
        }

        // One sample of the game's own part of the frame
        public static void Count(RawFrameDataView view, int sample, int markerId)
        {
            if (!byId.TryGetValue(markerId, out var part)) byId[markerId] = part = Find(view.GetMarkerName(markerId));
            if (part == null) return;
            if (part.Kind == Kind.Script)
            {
                // Inside another enemy script: already counted there
                if (sample <= scriptEnd) return;
                scriptEnd = sample + view.GetSampleChildrenCountRecursive(sample);
            }
            part.Ms += view.GetSampleTimeMs(sample);
            part.Calls++;
        }

        // Adds the frame up; returns the time of all enemy scripts in it
        public static double EndFrame()
        {
            double sum = 0;
            int searches = 0;
            foreach (var p in parts)
            {
                if (p.Kind == Kind.Script) sum += p.Ms;
                else if (p.Kind == Kind.Search) searches += p.Calls;
            }
            // Loading and empty rooms would only pull the averages down
            if (brain.Calls == 0) return sum;

            frames++;
            total += sum;
            if (sum > worst) { worst = sum; worstFrame = frame; }
            totalSearches += searches;
            mostSearches = Math.Max(mostSearches, searches);
            foreach (var p in parts)
            {
                p.Total += p.Ms;
                p.TotalCalls += p.Calls;
                p.MostCalls = Math.Max(p.MostCalls, p.Calls);
                if (p.Ms > p.Worst) { p.Worst = p.Ms; p.WorstFrame = frame; }
            }
            return sum;
        }

        public static void Write(StringBuilder sb)
        {
            sb.AppendLine("Enemy AI cost, over the frames with enemies in them");
            if (frames == 0)
            {
                sb.AppendLine("  No enemies in these frames.");
                sb.AppendLine();
                return;
            }

            sb.AppendLine($"  Frames: {frames}. Average = per frame. Worst = the most in one frame. A garbage collection step can land inside a script and raise its worst frame.");
            sb.AppendLine($"  {"Per frame",-20} {"Average",8} {"Most",6}");
            CountLine(sb, "Enemies", brain.TotalCalls, brain.MostCalls);
            CountLine(sb, "Gunners", gun.TotalCalls, gun.MostCalls);
            CountLine(sb, "Enemies planning", plans.TotalCalls, plans.MostCalls);
            CountLine(sb, "Searches", totalSearches, mostSearches);
            sb.AppendLine();

            sb.AppendLine($"  {"Average ms",11} {"Worst ms",9} {"Worst frame",12} {"Calls",7} {"Most calls",11}  Part");
            Section(sb, "Enemy scripts, each counted once", Kind.Script);
            sb.AppendLine($"  {total / frames,11:0.000} {worst,9:0.00} {(worstFrame >= 0 ? worstFrame.ToString() : "-"),12} {"",7} {"",11}  All enemy scripts");
            Section(sb, "Searches, already part of the scripts above", Kind.Search);
            Section(sb, "Other work, already part of the scripts above", Kind.Inside);
            Section(sb, "Unity's own navigation, not part of the scripts above", Kind.Engine);
            sb.AppendLine();
        }

        private static void CountLine(StringBuilder sb, string name, long sum, int most)
            => sb.AppendLine($"  {name,-20} {sum / (double)frames,8:0.0} {most,6}");

        // Most expensive on average first; parts that never ran stay in, so a zero is plain to see
        private static void Section(StringBuilder sb, string title, Kind kind)
        {
            var list = parts.FindAll(p => p.Kind == kind);
            list.Sort((a, b) => b.Total.CompareTo(a.Total));
            sb.AppendLine($"  {title}");
            foreach (var p in list)
                sb.AppendLine($"  {p.Total / frames,11:0.000} {p.Worst,9:0.00} {(p.WorstFrame >= 0 ? p.WorstFrame.ToString() : "-"),12} {p.TotalCalls / (double)frames,7:0.0} {p.MostCalls,11}  {p.Name}");
        }

        // The part a marker belongs to; null when it isn't enemy AI
        private static Part Find(string marker)
        {
            if (string.IsNullOrEmpty(marker)) return null;
            if (byMarker.TryGetValue(marker, out var part)) return part;
            if (!marker.EndsWith("[Invoke]", StringComparison.Ordinal) && !marker.Contains("[Coroutine")) return null;

            // "Assembly.dll!Namespace::Class.Update() [Invoke]"
            int bracket = marker.IndexOf('(');
            string path = bracket > 0 ? marker.Substring(0, bracket) : marker;
            int dot = path.LastIndexOf('.');
            if (dot <= 0 || !updates.Contains(path.Substring(dot + 1))) return null;
            path = path.Substring(0, dot);
            // A coroutine runs in a class of its own, inside the script's
            int nested = path.IndexOfAny(new[] { '+', '/', '<' });
            if (nested > 0) path = path.Substring(0, nested);
            string script = path.Substring(path.LastIndexOfAny(new[] { '.', ':', '!' }) + 1);

            if (byClass.TryGetValue(script, out part)) return part;
            if (ignored.Contains(script)) return null;
            if (script.StartsWith("Goap", StringComparison.Ordinal) || path.Contains("CrashKonijn")) return planning;
            return script.StartsWith("Enemy", StringComparison.Ordinal) ? other : null;
        }
    }
}
