using UnityEngine;
using Combat.Loading;

namespace Combat.Effects
{
    // Per-instance bookkeeping for VfxPool.
    public sealed class VfxInstance : MonoBehaviour
    {
        internal GameObject Prefab;
        internal Vector3 BaseScale;
        internal Color Tint;
        internal bool Colorize;
        internal float ReleaseAt;
        internal bool Timed;
        internal PoolStat Stat;
        internal bool InUse;
        private ParticleSystem[] systems;
        private TrailRenderer[] trails;
        // What the prefab emits, read the first time the particle amount isn't 100 %
        private Emission[] full;
        private float shownShare = 1f;

        private struct Emission
        {
            public float Rate, DistanceRate, Lifetime;
            public ParticleSystem.Burst[] Bursts;
        }

        // Lost with its parent, e.g. a shell on an enemy whose scene unloads
        private void OnDestroy()
        {
            if (Stat != null) Stat.Destroyed(InUse);
        }

        // Replays particles and clears trails so a reused instance starts fresh.
        internal void Restart()
        {
            systems ??= GetComponentsInChildren<ParticleSystem>(true);
            trails ??= GetComponentsInChildren<TrailRenderer>(true);
            ShowParticleAmount();
            for (int i = 0; i < trails.Length; i++)
                if (trails[i] != null) trails[i].Clear();
            for (int i = 0; i < systems.Length; i++)
            {
                if (systems[i] == null) continue;
                systems[i].Clear(false);
                systems[i].Play(false);
            }
        }

        // The prefab's own rate, before the particle amount setting.
        internal float FullRate(ParticleSystem system)
        {
            if (full != null)
                for (int i = 0; i < systems.Length; i++)
                    if (systems[i] == system) return full[i].Rate;
            return system.emission.rateOverTimeMultiplier;
        }

        internal void ShowParticleAmount()
        {
            float share = ParticleAmount.Share;
            if (share == shownShare || systems == null) return;
            shownShare = share;
            full ??= System.Array.ConvertAll(systems, ReadEmission);
            for (int i = 0; i < systems.Length; i++)
            {
                if (systems[i] == null) continue;
                var emission = systems[i].emission;
                var from = full[i];
                emission.rateOverTimeMultiplier = from.Rate * ParticleAmount.OfRate(from.Rate, from.Lifetime, share);
                emission.rateOverDistanceMultiplier = from.DistanceRate * share;
                for (int b = 0; b < from.Bursts.Length; b++)
                {
                    var burst = from.Bursts[b];
                    burst.count = Thinned(burst.count);
                    emission.SetBurst(b, burst);
                }
            }
        }

        private static Emission ReadEmission(ParticleSystem system)
        {
            if (system == null) return default;
            var emission = system.emission;
            var bursts = new ParticleSystem.Burst[emission.burstCount];
            emission.GetBursts(bursts);
            return new Emission
            {
                Rate = emission.rateOverTimeMultiplier,
                DistanceRate = emission.rateOverDistanceMultiplier,
                Lifetime = ParticleAmount.Lifetime(system),
                Bursts = bursts
            };
        }

        private static ParticleSystem.MinMaxCurve Thinned(ParticleSystem.MinMaxCurve count)
        {
            switch (count.mode)
            {
                case ParticleSystemCurveMode.Constant:
                    return new ParticleSystem.MinMaxCurve(ParticleAmount.Of(count.constant));
                case ParticleSystemCurveMode.TwoConstants:
                    return new ParticleSystem.MinMaxCurve(ParticleAmount.Of(count.constantMin), ParticleAmount.Of(count.constantMax));
                default:
                    count.curveMultiplier = ParticleAmount.Of(count.curveMultiplier);
                    return count;
            }
        }
    }
}
