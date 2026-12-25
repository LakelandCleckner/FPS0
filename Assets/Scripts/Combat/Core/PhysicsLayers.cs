using UnityEngine;

namespace Combat.Core
{
    // Layer masks shared by shots and line-of-sight casts
    public static class PhysicsLayers
    {
        // Upright capsules that stop the player walking through bodies; never stop bullets
        public const string BodyBlocker = "BodyBlocker";

        private static int blockerMask = -1;

        public static int BlockerMask
        {
            get
            {
                if (blockerMask < 0) blockerMask = LayerMask.GetMask(BodyBlocker);
                return blockerMask;
            }
        }

        // Dead enemies: hit by shots, the world and each other; not by living enemies or the player
        public const string Corpse = "Corpse";

        private static int corpseMask = -1;

        public static int CorpseMask
        {
            get
            {
                if (corpseMask < 0) corpseMask = LayerMask.GetMask(Corpse);
                return corpseMask;
            }
        }

        // Wire and bar fences: stop bodies, but not shots or sight
        public const string SeeThrough = "SeeThrough";

        private static int seeThroughMask = -1;

        public static int SeeThroughMask
        {
            get
            {
                if (seeThroughMask < 0) seeThroughMask = LayerMask.GetMask(SeeThrough);
                return seeThroughMask;
            }
        }

        // A cast mask with body blockers and see-through fences removed
        public static int ShotMask(int mask) => mask & ~BlockerMask & ~SeeThroughMask;

        // A cast mask that looks through fences
        public static int NoFences(int mask) => mask & ~SeeThroughMask;

        // A cast mask that looks through corpses
        public static int NoCorpses(int mask) => mask & ~CorpseMask;
    }
}
