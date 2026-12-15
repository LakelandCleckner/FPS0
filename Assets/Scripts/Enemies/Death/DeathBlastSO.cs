using System.Collections.Generic;
using Unity.Profiling;
using UnityEngine;
using Combat.Core;
using Combat.Effects;
using Combat.Hazards;
using Combat.Loading;
using Combat.Stats;
using Combat.Status;
using Combat.Info;

namespace Combat.Enemies
{
    // Explodes where the enemy died, after an optional warning fuse.
    [CreateAssetMenu(fileName = "DeathBlast", menuName = "Combat/Enemies/Death Blast")]
    public class DeathBlastSO : EnemyDeathEffectSO
    {
        [Header("Blast")]
        public float radius = 3f;
        [Tooltip("Seconds of pulsing warning before it goes off. 0 = instant.")]
        public float fuse = 0.6f;
        [Tooltip("Pulsing sphere during the fuse.")]
        public bool showWarning = false;
        [Tooltip("Raised off the corpse's feet so the blast centres on the body.")]
        public float heightOffset = 1f;

        [Header("Chain")]
        [Tooltip("Wait for a blast set off by another blast's hit, so a chain ripples outward. 0 = instant.")]
        [Min(0f)] public float chainDelay = 0f;
        [Tooltip("Most detonations of this blast per frame; the rest go off on later frames. 0 = no limit.")]
        [Min(0)] public int maxPerFrame = 0;

        [Header("Damage")]
        public DeathDamage damage = new DeathDamage();
        [Tooltip("Damage at the edge as a fraction of the centre.")]
        [Range(0f, 1f)] public float edgeDamage = 0.5f;

        [Header("Status (optional)")]
        public StatusSO applyStatus;

        [Header("Slow (optional)")]
        [Tooltip("Speed taken away from everyone hit (0.4 = 40% slower). 0 = none.")]
        [Range(0f, 0.95f)] public float slow = 0f;
        public float slowDuration = 2f;
        [Tooltip("Stat the slow reduces (move_speed).")]
        public StatDefinitionSO slowStat;

        [Header("Look")]
        [Tooltip("Colour comes from the damage type; this is the fallback, and its alpha sets opacity.")]
        public Color color = new Color(1f, 0.4f, 0.1f, 0.35f);
        [Tooltip("Use the colour above instead of the damage type's, for the VFX too.")]
        public bool overrideColor = false;
        public float vfxLifetime = 0.4f;
        [Tooltip("Spawned at the blast. Empty = placeholder sphere.")]
        public GameObject blastVfx;
        [Tooltip("Radius the VFX prefab was built at. 0 = don't scale.")]
        public float vfxReferenceRadius = 0f;
        [Tooltip("Recolour the VFX to the damage type's colour.")]
        public bool tintVfx = true;
        [Tooltip("VFX made ahead of time per tint, and fuses shared by all blasts, the first time an enemy carrying this blast is set up. 0 = none.")]
        [Min(0)] public int vfxPrewarm = 256;

        private ApplyStatusHitEffect statusEffect;
        private StatusSO statusFor;

        private static readonly ProfilerMarker DetonateMarker = new ProfilerMarker("Combat.DeathBlast");
        private static readonly ProfilerMarker VfxMarker = new ProfilerMarker("Combat.DeathBlast.Vfx");
        private static readonly ProfilerMarker RagdollMarker = new ProfilerMarker("Combat.DeathBlast.Ragdoll");
        private static readonly ProfilerMarker FindMarker = new ProfilerMarker("Combat.DeathBlast.Find");
        private static readonly ProfilerMarker SlowMarker = new ProfilerMarker("Combat.DeathBlast.Slow");

        // Above 0 while any death blast is detonating, so a blast triggered by its hits counts as chained
        private static int detonating;
        // Per-frame detonation budget for maxPerFrame
        private int slotFrame = -1;
        private int slotsUsed;

        // Blast and tint pairs whose VFX are already warmed this session
        private static readonly HashSet<(DeathBlastSO, Color)> warmed = new HashSet<(DeathBlastSO, Color)>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            detonating = 0;
            warmed.Clear();
        }

        // Warms the fuses, and the VFX in the tint this enemy's blast will use, once per blast and tint
        public override void Prewarm(in DeathEffectContext ctx)
        {
            if (vfxPrewarm <= 0) return;
            int count = SceneWarmup.Scaled(vfxPrewarm);
            DeathBlastFuse.Prewarm(count, showWarning);
            if (blastVfx == null) return;
            Color tint = VfxTintFor(ElementFor(ctx, damage.type));
            if (!warmed.Add((this, tint))) return;
            VfxPool.Prewarm(blastVfx, tint, count);
        }

        public override void AddWarmup(WarmupPlan plan, DamageTypeSO enemyElement)
        {
            if (vfxPrewarm <= 0) return;
            plan.AddFuses(vfxPrewarm, showWarning);
            var type = useEnemyElement && enemyElement != null ? enemyElement : damage.type;
            plan.AddVfx("Blasts", blastVfx, VfxTintFor(type), vfxPrewarm);
        }

        // True when this blast may detonate this frame; counts the detonation
        public bool TakeDetonationSlot()
        {
            if (maxPerFrame <= 0) return true;
            if (Time.frameCount != slotFrame) { slotFrame = Time.frameCount; slotsUsed = 0; }
            if (slotsUsed >= maxPerFrame) return false;
            slotsUsed++;
            return true;
        }

        public override void DescribeAs(Describer d, string lead)
        {
            d.Add(lead);
            if (fuse > 0f) d.Add("after ").Seconds(fuse, "fuse").Add(", ");
            d.Keyword("explode", "explodes").Add(" in a ").Meters(radius, "radius").Add(" radius");
            if (damage.Any) { d.Add(" for "); damage.Describe(d, "damage", useEnemyElement); if (edgeDamage < 1f) d.Add(" (").Percent(edgeDamage, "edge").Add(" at the edge)"); }
            if (applyStatus != null) d.Add(", applying ").StatusLink(applyStatus);
            else if (useEnemyElement) d.Add(", applying its element's status");
            if (slow > 0f) d.Add(", ").Keyword("slow", "slowing").Add(" by ").Percent(slow, "slow").Add(" for ").Seconds(slowDuration, "slowTime");
            d.Add(".");
            DescribeTargets(d);
        }

        public override void Trigger(in DeathEffectContext ctx)
        {
            var dmg = damage.Resolve(ctx, ElementFor(ctx, damage.type));
            var at = new DeathEffectContext(ctx.Position + Vector3.up * heightOffset, ctx.Owner, ctx.Resolver);
            float wait = detonating > 0 ? Mathf.Max(fuse, chainDelay) : fuse;
            // Over the frame's budget: a zero fuse goes off on a later frame
            if (wait > 0f || !TakeDetonationSlot()) DeathBlastFuse.Begin(this, at, dmg, wait);
            else Detonate(at, dmg);
        }

        public void Detonate(in DeathEffectContext ctx, DeathDamage.Resolved dmg)
        {
            using var _ = DetonateMarker.Auto();
            detonating++;
            try { DetonateNow(ctx, dmg); }
            finally { detonating--; }
        }

        private void DetonateNow(in DeathEffectContext ctx, DeathDamage.Resolved dmg)
        {
            Vector3 c = ctx.Position;
            using (VfxMarker.Auto()) SpawnVfx(c, dmg.Type);
            using (RagdollMarker.Auto()) EnemyRagdoll.Blast(c, radius);

            // Rented, not shared: a kill here can set off another death effect mid-loop.
            var scratch = DeathEffectTargets.RentScratch();
            try { HitAll(ctx, dmg, scratch); }
            finally { DeathEffectTargets.Return(scratch); }
        }

        private void HitAll(in DeathEffectContext ctx, DeathDamage.Resolved dmg, DeathEffectTargets.Scratch scratch)
        {
            Vector3 c = ctx.Position;
            var found = scratch.Targets;
            using (FindMarker.Auto()) DeathEffectTargets.Find(c, radius, this, ctx.Owner, found);
            if (found.Count == 0) return;

            var status = StatusFor(dmg.Type, applyStatus);
            if (status != statusFor) { statusFor = status; statusEffect = status != null ? new ApplyStatusHitEffect(status) : null; }

            var effects = scratch.Effects;
            effects.Add(scratch.Damage);
            if (statusEffect != null) effects.Add(statusEffect);

            for (int i = 0; i < found.Count; i++)
            {
                var t = found[i];
                float k = Mathf.Clamp01(Vector3.Distance(c, t.Point) / Mathf.Max(0.01f, radius));
                scratch.Damage.SetSpec(dmg.Spec(Mathf.Lerp(1f, edgeDamage, k)));
                DeathEffectTargets.Hit(ctx, this, t, effects, dmg.Type);
                if (slow > 0f && !t.Combatant.IsDying) using (SlowMarker.Auto()) TimedSlow.Apply(t.Combatant.Stats, slowStat, slow, slowDuration, this);
            }
        }

        // Damage type colour at this asset's opacity.
        public Color Color => ColorFor(damage.type);

        public Color ColorFor(DamageTypeSO type)
        {
            var c = !overrideColor && type != null ? type.color : color;
            c.a = color.a;
            return c;
        }

        private void SpawnVfx(Vector3 c, DamageTypeSO type)
        {
            if (blastVfx == null) { BlastPlaceholderVfx.Spawn(c, radius, vfxLifetime, ColorFor(type)); return; }
            float scale = vfxReferenceRadius > 0f ? radius / vfxReferenceRadius : 1f;
            float life = vfxLifetime > 0f ? Mathf.Max(vfxLifetime, 2f) : 0f;
            VfxPool.Spawn(blastVfx, c, Quaternion.identity, null, VfxTintFor(type), life, scale);
        }

        // Pooled per tint, so each instance is built and tinted once; tint only reads hue and saturation, so alpha 1 changes nothing
        private Color VfxTintFor(DamageTypeSO type)
        {
            if (tintVfx && overrideColor) return new Color(color.r, color.g, color.b, 1f);
            if (tintVfx && type != null) return new Color(type.color.r, type.color.g, type.color.b, 1f);
            return Color.clear;
        }
    }
}
