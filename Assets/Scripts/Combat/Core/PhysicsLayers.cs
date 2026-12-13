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

        // A cast mask with body blockers removed
        public static int ShotMask(int mask) => mask & ~BlockerMask;

        // A cast mask that looks through corpses
        public static int NoCorpses(int mask) => mask & ~CorpseMask;
    }
}
