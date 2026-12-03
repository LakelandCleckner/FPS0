using System.Collections.Generic;
using UnityEngine;
using Combat.Core;
using Combat.Sources;

namespace Combat.Runs
{
    // Everything the player has done to one target dummy since the last reset. Values are copied out of each hit.
    public sealed class DummySession
    {
        public readonly struct TypeShare
        {
            public readonly DamageTypeSO Type;
            public readonly float Damage;
            public TypeShare(DamageTypeSO type, float damage) { Type = type; Damage = damage; }
        }

        private readonly float window;
        private readonly Queue<(float time, float damage)> recent = new Queue<(float, float)>();
        private readonly HashSet<(IDamageSource, int)> shotsThatHit = new HashSet<(IDamageSource, int)>();
        private readonly List<TypeShare> byType = new List<TypeShare>();
        private readonly float[] bySource = new float[3];
        private int lastHitFrame = -1;

        public DummySession(float window) { this.window = window; }

        public float Window => window;
        public float FirstHitTime { get; private set; } = -1f;
        public float LastHitTime { get; private set; } = -1f;
        public float Total { get; private set; }
        public int Hits { get; private set; }
        public int DirectHits { get; private set; }
        public int Crits { get; private set; }
        public int PrecisionHits { get; private set; }
        public int ShotsFired { get; private set; }
        public int ShotsHit => shotsThatHit.Count;
        public float DirectDamage { get; private set; }
        // Highest damage over one full window, per second
        public float BestDps { get; private set; }
        // Damage of the last frame with a hit (pellets of one shot combine)
        public float LastHit { get; private set; }
        public IReadOnlyList<TypeShare> ByType => byType;

        private float critMultiplierSum;

        public bool Started => FirstHitTime >= 0f;
        // First hit to last hit, at least 1 s
        public float Duration => Started ? Mathf.Max(1f, LastHitTime - FirstHitTime) : 0f;
        public float AverageDps => Started ? Total / Duration : 0f;
        public float CritRate => DirectHits > 0 ? (float)Crits / DirectHits : 0f;
        public float AverageCritMultiplier => Crits > 0 ? critMultiplierSum / Crits : 0f;
        public float PrecisionRate => DirectHits > 0 ? (float)PrecisionHits / DirectHits : 0f;
        public float DamagePerShot => ShotsHit > 0 ? DirectDamage / ShotsHit : 0f;
        // Shots that hit the dummy out of all shots fired
        public float Accuracy => ShotsFired > 0 ? Mathf.Clamp01((float)ShotsHit / ShotsFired) : 0f;
        public float SourceDamage(HitSource s) => bySource[(int)s];

        public float RecentDamage
        {
            get
            {
                Trim();
                float sum = 0f;
                foreach (var r in recent) sum += r.damage;
                return sum;
            }
        }

        // Over the time since the first hit in the window, at least 1 s
        public float Dps
        {
            get
            {
                float sum = RecentDamage;
                if (recent.Count == 0) return 0f;
                return sum / Mathf.Clamp(Time.time - recent.Peek().time, 1f, window);
            }
        }

        public void Reset()
        {
            recent.Clear();
            shotsThatHit.Clear();
            byType.Clear();
            for (int i = 0; i < bySource.Length; i++) bySource[i] = 0f;
            FirstHitTime = LastHitTime = -1f;
            Total = DirectDamage = BestDps = LastHit = critMultiplierSum = 0f;
            Hits = DirectHits = Crits = PrecisionHits = ShotsFired = 0;
            lastHitFrame = -1;
        }

        public void AddShot() => ShotsFired++;

        public void AddHit(HitContext ctx)
        {
            float damage = ctx.DamageDealt;
            if (damage <= 0f) return;
            float now = Time.time;
            if (!Started) FirstHitTime = now;
            LastHitTime = now;
            Total += damage;
            Hits++;

            if (Time.frameCount != lastHitFrame) LastHit = 0f;
            lastHitFrame = Time.frameCount;
            LastHit += damage;

            int s = (int)ctx.Source;
            if (s >= 0 && s < bySource.Length) bySource[s] += damage;
            AddType(ctx.DamageType, damage);

            if (ctx.Source == HitSource.Direct)
            {
                DirectHits++;
                DirectDamage += damage;
                if (ctx.WasCrit) { Crits++; critMultiplierSum += ctx.CritMultiplier; }
                if (ctx.BodyPartHit == BodyPart.Head) PrecisionHits++;
                shotsThatHit.Add((ctx.DamageSource, ctx.Shot.ShotId));
            }

            recent.Enqueue((now, damage));
            Trim();
            // Full windows only, so one opening hit can't set the record
            if (now - FirstHitTime >= window) BestDps = Mathf.Max(BestDps, RecentDamage / window);
        }

        private void AddType(DamageTypeSO type, float damage)
        {
            for (int i = 0; i < byType.Count; i++)
            {
                if (byType[i].Type != type) continue;
                byType[i] = new TypeShare(type, byType[i].Damage + damage);
                return;
            }
            byType.Add(new TypeShare(type, damage));
        }

        private void Trim()
        {
            while (recent.Count > 0 && Time.time - recent.Peek().time > window) recent.Dequeue();
        }
    }
}
