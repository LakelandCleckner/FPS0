#if UNITY_EDITOR
using System.Text;
using UnityEngine;
using Combat.Loading;
using Combat.Testing;

namespace Combat.Runs
{
    // Editor only: saves a pool report to the stress reports folder when a run ends.
    public static class RunPoolReport
    {
        private static float startedAt;

        // The manager's events die with it, so nothing to detach
        public static void Attach(RunManager run)
        {
            run.Started += HandleStarted;
            run.Ended += HandleEnded;
        }

        private static void HandleStarted(RunManager run)
        {
            startedAt = Time.time;
            PoolStats.ResetCounts();
        }

        private static void HandleEnded(RunManager run)
        {
            string result = run.Current == RunManager.State.Cleared ? "cleared" : "failed";
            string where = run.Space is RunRooms rooms ? $"{rooms.RoomsEntered} rooms entered" : "on a map";
            var lines = new StringBuilder();
            lines.AppendLine($"Tier {run.RunTier} run {result} after {Time.time - startedAt:0} s, {run.Deaths} deaths, {where}");

            string stem = $"dungeon_{System.DateTime.Now:yyyy-MM-dd_HHmmss}_tier{run.RunTier}_{result}";
            string path = StressReports.Save(stem, lines.ToString(), PoolStats.Report(), title: "FPS0 run pool report");
            if (path != null) Debug.Log("[Pools] Run report saved: " + path);
        }
    }
}
#endif
