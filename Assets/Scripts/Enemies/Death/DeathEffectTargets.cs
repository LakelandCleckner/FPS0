using System.Collections.Generic;
using Unity.Profiling;
using UnityEngine;
using Combat.Core;
using Combat.Effects;
using Combat.Feedback;
using Combat.Hazards;

namespace Combat.Enemies
{
    // Finds and hits the player and enemies around a death effect.
    public static class DeathEffectTargets
    {
        private static readonly ProfilerMarker HitMarker = new ProfilerMarker("Combat.DeathEffect.Hit");
        private static readonly ProfilerMarker ReceiveMarker = new ProfilerMarker("Combat.DeathEffect.Receive");
        private static readonly ProfilerMarker ResolveMarker = new ProfilerMarker("Combat.DeathEffect.Resolve");
        private static readonly ProfilerMarker NumberMarker = new ProfilerMarker("Combat.DeathEffect.Number");

        // Working lists for one blast or pool tick. Blasts nest, so each rents its own.
        public sealed class Scratch
        {
            public readonly List<HazardTargets.Target> Targets = new List<HazardTargets.Target>(16);
            public readonly List<IHitEffect> Effects = new List<IHitEffect>(2);
            public readonly DamageHitEffect Damage = new DamageHitEffect(default);
        }

        // One reusable hit. Apply is only called while the hit resolves, so it can read Victim off the slot.
        private sealed class HitSlot
        {
            public readonly HitContext Ctx = new HitContext();
            public readonly System.Action<float, DamageTypeSO> Apply;
            public ICombatant Victim;

            public HitSlot() => Apply = DamageVictim;
            private void DamageVictim(float damage, DamageTypeSO type) => Victim.TakeDamage(damage, BodyPart.Torso, type);
        }

        private static readonly Stack<Scratch> freeScratch = new Stack<Scratch>(8);
        private static readonly Stack<HitSlot> freeHits = new Stack<HitSlot>(8);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            freeScratch.Clear();
            freeHits.Clear();
        }

        public static Scratch RentScratch() => freeScratch.Count > 0 ? freeScratch.Pop() : new Scratch();

        public static void Return(Scratch s)
        {
            s.Targets.Clear();
            s.Effects.Clear();
            freeScratch.Push(s);
        }

        // Every field a resolution can write is set here; ContextResetAudit checks the list
        private static HitSlot RentHit(in DeathEffectContext src, in HazardTargets.Target t, List<IHitEffect> effects, DamageTypeSO type)
        {
            var slot = freeHits.Count > 0 ? freeHits.Pop() : new HitSlot();
            slot.Victim = t.Combatant;

            var ctx = slot.Ctx;
            ctx.BumpGeneration();
            ctx.Target = t.Combatant;
            ctx.HitPoint = t.Point;
            ctx.SourceFaction = src.Faction;
            ctx.DamageType = type;
            ctx.Source = HitSource.Direct;
            ctx.HitboxMultiplier = 1f;
            ctx.BodyPartHit = BodyPart.Torso;
            ctx.ApplyStatusTickDamage = slot.Apply;
            ctx.Attacker = src.Owner;
            ctx.Effects = effects;
            ctx.ChainDepth = 0;
            ctx.MaxChainDepth = 0;
            ctx.ChainFalloff = 1f;
            ctx.ChainGrowth = 1f;
            ctx.DedupMode = HitDedupMode.PerShot;
            ctx.ShowFloatingNumber = false;
            ctx.Shot = default;
            ctx.ResetAlreadyHit();
            ctx.DamageDealt = 0f;
            ctx.WasKill = false;
            ctx.WasHeadshot = false;
            ctx.WasDebuffed = false;
            return slot;
        }

        private static void Return(HitSlot slot)
        {
            slot.Victim = null;
            slot.Ctx.Target = null;
            slot.Ctx.Attacker = null;
            slot.Ctx.Effects = null;
            slot.Ctx.ApplyStatusTickDamage = null;
            freeHits.Push(slot);
        }

        public static void Find(Vector3 centre, float radius, EnemyDeathEffectSO so, ICombatant owner, List<HazardTargets.Target> results)
            => HazardTargets.InSphere(centre, radius, so.PlayerMask, so.EnemyMask, owner, results);

        // One hit through the dead enemy's resolver, so resistances, statuses and HUD all apply.
        // Returns the damage dealt.
        public static float Hit(in DeathEffectContext src, EnemyDeathEffectSO so, HazardTargets.Target t, List<IHitEffect> effects, DamageTypeSO type)
        {
            if (src.Resolver == null || t.Combatant == null || t.Combatant.IsDying) return 0f;
            using var _ = HitMarker.Auto();

            var slot = RentHit(src, t, effects, type);
            try { return Resolve(src, so, t, slot.Ctx, type); }
            finally { Return(slot); }
        }

        private static float Resolve(in DeathEffectContext src, EnemyDeathEffectSO so, in HazardTargets.Target t, HitContext ctx, DamageTypeSO type)
        {
            var victim = t.Combatant;
            if (t.Hurtbox != null)
            {
                using (ReceiveMarker.Auto()) t.Hurtbox.Receive(src.Resolver, ctx, src.Owner != null ? src.Owner.transform : null);
                return ctx.DamageDealt;
            }

            using (ResolveMarker.Auto()) src.Resolver.ResolveHit(ctx);
            if (so.showDamageNumbers && ctx.DamageDealt > 0f && DamageNumberPool.Instance != null)
            {
                using var n = NumberMarker.Auto();
                var mb = victim as MonoBehaviour;
                Vector3 pos = mb != null ? mb.transform.position + Vector3.up * 2f : t.Point;
                DamageNumberPool.Instance.SpawnMerged(victim, pos, ctx.DamageDealt, type, ctx.WasDebuffed);
            }
            return ctx.DamageDealt;
        }
    }
}
