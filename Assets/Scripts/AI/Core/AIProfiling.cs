using Unity.Profiling;

namespace Combat.AI
{
    // Named profiler markers for enemy cost; the stress test and the F8 report read them back per frame.
    public static class AIProfiling
    {
        public const string GoapName = "AI.Goap";
        public const string BrainName = "AI.Brain";
        public const string PerceptionName = "AI.Perception";
        public const string MoverName = "AI.Mover";
        public const string RagdollName = "AI.RagdollDeath";
        public const string StatusVfxName = "AI.StatusVfx";

        // Inside the ones above and the enemy scripts
        public const string FiringPointName = "AI.Search.FiringPoint";
        public const string CoverName = "AI.Search.Cover";
        public const string ShieldCoverName = "AI.Search.ShieldCover";
        public const string ExitName = "AI.Search.Exit";
        public const string HiddenWayName = "AI.Search.HiddenWay";
        public const string DashName = "AI.Search.Dash";
        public const string LineOfFireName = "AI.LineOfFire";
        public const string ChasePathName = "AI.ChasePath";
        public const string PlanName = "AI.Plan";

        public static readonly ProfilerMarker Goap = new ProfilerMarker(ProfilerCategory.Ai, GoapName);
        public static readonly ProfilerMarker Brain = new ProfilerMarker(ProfilerCategory.Ai, BrainName);
        public static readonly ProfilerMarker Perception = new ProfilerMarker(ProfilerCategory.Ai, PerceptionName);
        public static readonly ProfilerMarker Mover = new ProfilerMarker(ProfilerCategory.Ai, MoverName);
        public static readonly ProfilerMarker Ragdoll = new ProfilerMarker(ProfilerCategory.Ai, RagdollName);
        public static readonly ProfilerMarker StatusVfx = new ProfilerMarker(ProfilerCategory.Ai, StatusVfxName);

        public static readonly ProfilerMarker FiringPoint = new ProfilerMarker(ProfilerCategory.Ai, FiringPointName);
        public static readonly ProfilerMarker Cover = new ProfilerMarker(ProfilerCategory.Ai, CoverName);
        public static readonly ProfilerMarker ShieldCover = new ProfilerMarker(ProfilerCategory.Ai, ShieldCoverName);
        public static readonly ProfilerMarker Exit = new ProfilerMarker(ProfilerCategory.Ai, ExitName);
        public static readonly ProfilerMarker HiddenWay = new ProfilerMarker(ProfilerCategory.Ai, HiddenWayName);
        public static readonly ProfilerMarker Dash = new ProfilerMarker(ProfilerCategory.Ai, DashName);
        public static readonly ProfilerMarker LineOfFire = new ProfilerMarker(ProfilerCategory.Ai, LineOfFireName);
        public static readonly ProfilerMarker ChasePath = new ProfilerMarker(ProfilerCategory.Ai, ChasePathName);
        // Empty: one per enemy sent to the planner, so plans can be counted
        public static readonly ProfilerMarker Plan = new ProfilerMarker(ProfilerCategory.Ai, PlanName);
    }
}
