using Unity.Profiling;

namespace Combat.AI
{
    // Named profiler markers for enemy cost; the stress test reads them back per frame.
    public static class AIProfiling
    {
        public const string GoapName = "AI.Goap";
        public const string BrainName = "AI.Brain";
        public const string PerceptionName = "AI.Perception";
        public const string MoverName = "AI.Mover";
        public const string RagdollName = "AI.RagdollDeath";
        public const string StatusVfxName = "AI.StatusVfx";

        public static readonly ProfilerMarker Goap = new ProfilerMarker(ProfilerCategory.Ai, GoapName);
        public static readonly ProfilerMarker Brain = new ProfilerMarker(ProfilerCategory.Ai, BrainName);
        public static readonly ProfilerMarker Perception = new ProfilerMarker(ProfilerCategory.Ai, PerceptionName);
        public static readonly ProfilerMarker Mover = new ProfilerMarker(ProfilerCategory.Ai, MoverName);
        public static readonly ProfilerMarker Ragdoll = new ProfilerMarker(ProfilerCategory.Ai, RagdollName);
        public static readonly ProfilerMarker StatusVfx = new ProfilerMarker(ProfilerCategory.Ai, StatusVfxName);
    }
}
