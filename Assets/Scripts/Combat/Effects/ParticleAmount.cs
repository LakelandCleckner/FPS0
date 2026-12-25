using UnityEngine;

namespace Combat.Effects
{
    // How many particles effects throw out, from the Particle amount setting.
    public static class ParticleAmount
    {
        // Groups this small are a flash, a ring or a shockwave: they show what happened and how far it reached, so they are never thinned
        public const int KeptWhole = 3;

        public static float Share => GameSettings.ParticleAmount.Value / 100f;

        // A one-time burst of this many particles, thinned to a whole number.
        public static float Of(float count) => Mathf.Round(Thin(count, Share));

        // The share of its rate a steady emitter keeps. Its size is how many of its particles are alive at once.
        public static float OfRate(float perSecond, float lifetime, float share)
        {
            float alive = perSecond * lifetime;
            return alive > 0f ? Thin(alive, share) / alive : 1f;
        }

        private static float Thin(float count, float share) => count <= KeptWhole || share >= 1f ? count : Mathf.Max(KeptWhole, count * share);

        // The longest a system's particles live, in seconds
        public static float Lifetime(ParticleSystem system)
        {
            var life = system.main.startLifetime;
            bool curve = life.mode == ParticleSystemCurveMode.Curve || life.mode == ParticleSystemCurveMode.TwoCurves;
            return curve ? life.curveMultiplier : life.constantMax;
        }
    }
}
