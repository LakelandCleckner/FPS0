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

        // Colors of the flashes, read the first time they aren't shown in full; null for every other system
        private ParticleSystem.MinMaxGradient?[] flashes;
        private float[] flashLights;
        private Light[] lights;
        private MeshVfx[] meshes;
        private float shownFlash = 1f;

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
        internal void Restart(float flash)
        {
            systems ??= GetComponentsInChildren<ParticleSystem>(true);
            trails ??= GetComponentsInChildren<TrailRenderer>(true);
            ShowParticleAmount();
            ShowFlash(flash);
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

        // Dims flashes, rings and shockwaves (the groups that are never thinned), lights and mesh layers. Sparks and smoke stay.
        private void ShowFlash(float share)
        {
            if (share == shownFlash) return;
            shownFlash = share;
            if (flashes == null) ReadFlashes();
            for (int i = 0; i < systems.Length; i++)
            {
                if (systems[i] == null || !flashes[i].HasValue) continue;
                var main = systems[i].main;
                main.startColor = Faded(flashes[i].Value, share);
            }
            for (int i = 0; i < lights.Length; i++)
                if (lights[i] != null) lights[i].intensity = flashLights[i] * share;
            for (int i = 0; i < meshes.Length; i++)
                if (meshes[i] != null) meshes[i].SetStrength(share);
        }

        private void ReadFlashes()
        {
            full ??= System.Array.ConvertAll(systems, ReadEmission);
            flashes = new ParticleSystem.MinMaxGradient?[systems.Length];
            for (int i = 0; i < systems.Length; i++)
                if (systems[i] != null && Size(full[i]) <= ParticleAmount.KeptWhole) flashes[i] = systems[i].main.startColor;
            lights = GetComponentsInChildren<Light>(true);
            flashLights = System.Array.ConvertAll(lights, l => l.intensity);
            meshes = GetComponentsInChildren<MeshVfx>(true);
        }

        // Particles of a system alive at once, roughly
        private static float Size(Emission from)
        {
            float n = from.Rate * from.Lifetime;
            foreach (var burst in from.Bursts)
                n += burst.count.mode == ParticleSystemCurveMode.Constant || burst.count.mode == ParticleSystemCurveMode.TwoConstants
                    ? burst.count.constantMax : burst.count.curveMultiplier;
            return n;
        }

        private static ParticleSystem.MinMaxGradient Faded(ParticleSystem.MinMaxGradient color, float share)
        {
            switch (color.mode)
            {
                case ParticleSystemGradientMode.Color:
                    return new ParticleSystem.MinMaxGradient(Faded(color.color, share));
                case ParticleSystemGradientMode.TwoColors:
                    return new ParticleSystem.MinMaxGradient(Faded(color.colorMin, share), Faded(color.colorMax, share));
                case ParticleSystemGradientMode.TwoGradients:
                    return new ParticleSystem.MinMaxGradient(Faded(color.gradientMin, share), Faded(color.gradientMax, share));
                default:
                    return new ParticleSystem.MinMaxGradient(Faded(color.gradient, share)) { mode = color.mode };
            }
        }

        private static Color Faded(Color c, float share) => new Color(c.r, c.g, c.b, c.a * share);

        private static Gradient Faded(Gradient from, float share)
        {
            if (from == null) return null;
            var alphas = from.alphaKeys;
            for (int i = 0; i < alphas.Length; i++) alphas[i].alpha *= share;
            var to = new Gradient { mode = from.mode };
            to.SetKeys(from.colorKeys, alphas);
            return to;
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
