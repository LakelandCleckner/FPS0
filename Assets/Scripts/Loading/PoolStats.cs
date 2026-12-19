using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace Combat.Loading
{
    // One pool's counts. The pool reports every instance it makes, hands out and takes back.
    public sealed class PoolStat
    {
        // Peak below this share of what was ready counts as low use
        private const float LowUse = 0.25f;

        public string Group;
        public string Name;
        // Instances that exist, free or out
        public int Total { get; private set; }
        public int InUse { get; private set; }
        // Most out at once, and instances made because the pool was empty, since the last reset
        public int Peak { get; private set; }
        public int Created { get; private set; }

        // Made ahead of time
        public int Ready => Mathf.Max(0, Total - Created);
        public bool RanOut => Created > 0;
        public bool Oversized => !RanOut && Ready > 0 && Peak < Ready * LowUse;

        private readonly bool owned;
        private readonly Object owner;
        internal bool Gone => owned && owner == null;

        internal PoolStat(string group, string name, Object owner)
        {
            Group = group;
            Name = name;
            this.owner = owner;
            owned = owner != null;
        }

        public void Made() => Total++;

        // Handed out; created = the pool was empty and had to make it (Made is reported separately)
        public void Out(bool created)
        {
            if (created) Created++;
            InUse++;
            if (InUse > Peak) Peak = InUse;
        }

        public void In() { if (InUse > 0) InUse--; }

        public void Destroyed(bool wasOut)
        {
            if (wasOut) In();
            if (Total > 0) Total--;
        }

        internal void Reset()
        {
            Created = 0;
            Peak = InUse;
        }
    }

    // Every pool's counts in one place, for Performance Live and the reports. Counts only; never changes a pool.
    public static class PoolStats
    {
        private static readonly List<PoolStat> rows = new List<PoolStat>();
        private static readonly System.Comparison<PoolStat> Order = (a, b) =>
        {
            int g = string.CompareOrdinal(a.Group, b.Group);
            return g != 0 ? g : string.CompareOrdinal(a.Name, b.Name);
        };

        public static int EnemiesAlive { get; private set; }
        public static int PeakEnemies { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            rows.Clear();
            EnemiesAlive = 0;
            PeakEnemies = 0;
        }

        // Owner = the scene object a pool lives and dies with; none for pools kept across scenes
        public static PoolStat Add(string group, string name, Object owner = null)
        {
            var s = new PoolStat(group, name, owner);
            rows.Add(s);
            return s;
        }

        public static void SetEnemies(int alive)
        {
            EnemiesAlive = alive;
            if (alive > PeakEnemies) PeakEnemies = alive;
        }

        // Pools in the loaded scenes, by group then name
        public static IReadOnlyList<PoolStat> Rows()
        {
            rows.RemoveAll(s => s.Gone);
            rows.Sort(Order);
            return rows;
        }

        // Peaks and mid-run creates start again from now
        public static void ResetCounts()
        {
            foreach (var s in rows) s.Reset();
            PeakEnemies = EnemiesAlive;
        }

        // Plain text: enemies, every pool that was used or filled, then the last warm-up by step
        public static string Report()
        {
            var sb = new StringBuilder();
            sb.AppendLine($"Most enemies alive at once: {PeakEnemies} (warmed for {SceneWarmup.MaxEnemies})");
            sb.AppendLine("Pools (Ready = made ahead, Created = made mid-run because the pool was empty; enemy bodies in use include corpses):");
            sb.Append(Col("Group", 16)).Append(Col("Pool", 44)).Append(Col("Ready", 8)).Append(Col("In use", 8)).Append(Col("Peak", 8)).AppendLine("Created");
            foreach (var s in Rows())
            {
                if (s.Total == 0 && s.Peak == 0) continue;
                sb.Append(Col(s.Group, 16)).Append(Col(s.Name, 44)).Append(Col(s.Ready.ToString(), 8)).Append(Col(s.InUse.ToString(), 8))
                  .Append(Col(s.Peak.ToString(), 8)).Append(Col(s.Created.ToString(), 8)).AppendLine(s.RanOut ? "RAN OUT" : s.Oversized ? "low use" : "");
            }

            if (SceneWarmup.LastSteps.Count > 0)
            {
                sb.AppendLine($"Warm-up: {SceneWarmup.LastSeconds:0.00} s in all, work per step:");
                foreach (var t in SceneWarmup.LastSteps) sb.AppendLine($"  {Col(t.Label, 60)}{Col(t.Made.ToString(), 8)}{t.Ms:0.0} ms");
            }
            return sb.ToString();
        }

        // Padded to the width, always with a space before the next column
        private static string Col(string text, int width) => text.Length < width ? text.PadRight(width) : text + " ";
    }
}
