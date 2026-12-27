using System.Collections.Generic;
using UnityEngine;
using Combat.Hazards;
using Combat.Loading;

namespace Combat.Enemies
{
    // Pulsing warning that counts down a death blast, then detonates it. Pooled.
    public class DeathBlastFuse : MonoBehaviour
    {
        private static readonly Stack<DeathBlastFuse> pool = new Stack<DeathBlastFuse>();
        // Fuses made by Prewarm so far; a later prewarm only adds the difference
        private static int warmedTo;
        public static int Warmed => warmedTo;
        private static PoolStat stat;
        private static PoolStat Stat => stat ??= PoolStats.Add("Blast fuses", "DeathBlastFuse");

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            pool.Clear();
            warmedTo = 0;
            stat = null;
        }

        private DeathBlastSO blast;
        private DeathEffectContext ctx;
        private DeathDamage.Resolved damage;
        private float time;
        private float duration;
        private Renderer shape;
        private MaterialPropertyBlock block;

        // Duration: the blast's fuse, or its chain delay; 0 = the next frame with a free detonation slot
        public static void Begin(DeathBlastSO so, in DeathEffectContext at, DeathDamage.Resolved damage, float duration)
        {
            DeathBlastFuse f = null;
            while (pool.Count > 0 && f == null) f = pool.Pop();
            bool created = f == null;
            if (created) f = Create();
            Stat.Out(created);
            // Warning sphere only made for blasts that show one
            if (so.showWarning) f.AddShape();
            f.blast = so;
            f.ctx = at;
            f.damage = damage;
            f.time = 0f;
            f.duration = duration;
            f.transform.position = at.Position;
            if (f.shape != null) f.shape.enabled = so.showWarning;
            f.gameObject.SetActive(true);
            f.Pulse();
        }

        // Makes free fuses ahead of time, up to the largest count asked for this session; warning = with the sphere
        public static void Prewarm(int count, bool warning = false)
        {
            for (; warmedTo < count; warmedTo++)
            {
                var f = Create();
                if (warning) f.AddShape();
                f.gameObject.SetActive(false);
                pool.Push(f);
            }
        }

        // Free fuses still without a warning sphere
        public static int MissingWarnings
        {
            get
            {
                int n = 0;
                foreach (var f in pool) if (f != null && f.shape == null) n++;
                return n;
            }
        }

        // Gives one free fuse its warning sphere
        public static void AddWarning()
        {
            foreach (var f in pool)
                if (f != null && f.shape == null) { f.AddShape(); return; }
        }

        private void AddShape()
        {
            if (shape == null) shape = HazardTargets.MakeShape(PrimitiveType.Sphere, "Warning", transform);
        }

        // Kept across scene loads so a warmed pool survives into the next scene
        private static DeathBlastFuse Create()
        {
            var f = new GameObject("DeathBlastFuse").AddComponent<DeathBlastFuse>();
            DontDestroyOnLoad(f.gameObject);
            f.block = new MaterialPropertyBlock();
            Stat.Made();
            return f;
        }

        private void Update()
        {
            time += Time.deltaTime;
            if (time < duration) { Pulse(); return; }
            // Frame's budget spent: try again next frame
            if (!blast.TakeDetonationSlot()) { Pulse(); return; }

            gameObject.SetActive(false);
            pool.Push(this);
            Stat.In();
            blast.Detonate(ctx, damage);
        }

        // Grows toward the blast radius and flashes faster as it nears zero.
        private void Pulse()
        {
            if (shape == null || !shape.enabled) return;
            float t = duration > 0f ? Mathf.Clamp01(time / duration) : 1f;
            float flash = 0.5f + 0.5f * FlashAmount.Share * Mathf.Sin(time * Mathf.Lerp(10f, 40f, t));
            shape.transform.localScale = Vector3.one * (blast.radius * 2f * Mathf.Lerp(0.2f, 0.5f, t));
            var c = blast.ColorFor(damage.Type);
            c.a = Mathf.Lerp(0.2f, 0.8f, flash);
            HazardTargets.Tint(shape, block, c);
        }
    }
}
