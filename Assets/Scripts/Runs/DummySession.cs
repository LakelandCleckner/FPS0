using System.Collections.Generic;
using UnityEngine;
using Combat.Core;
using Combat.Events;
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

        // One damage formula multiplier as it applied to a hit
        public readonly struct Factor
        {
            public readonly string Name;
            public readonly float Value;
            public Factor(string name, float value) { Name = name; Value = value; }
        }

        public struct RecentHit
        {
            public float Damage;
            public DamageTypeSO Type;
            public HitSource Source;
            public Combat.Status.StatusSO Status;
            public bool Crit, Precision;
            public IDamageSource From;
            public int ShotId;
        }

        public readonly struct WeaponShare
        {
            public readonly string Name;
            public readonly float Damage;
            public WeaponShare(string name, float damage) { Name = name; Damage = damage; }
        }

        public const int RecentCount = 6;

        private static List<DamageFormulaLayer> defaultLayers;

        private readonly RecentHit[] recentHits = new RecentHit[RecentCount];
        private int recentStored, recentHead;
        private readonly List<Factor> lastFactors = new List<Factor>();
        private readonly Dictionary<Combat.Status.StatusSO, float> statusDamage = new Dictionary<Combat.Status.StatusSO, float>();
        private readonly float window;
        private readonly Queue<(float time, float damage)> recent = new Queue<(float, float)>();
        private readonly HashSet<(IDamageSource, int)> shotsThatHit = new HashSet<(IDamageSource, int)>();
        private readonly List<TypeShare> byType = new List<TypeShare>();
        private readonly List<WeaponShare> byWeapon = new List<WeaponShare>();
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
        // Direct hit damage per weapon, by name
        public IReadOnlyList<WeaponShare> ByWeapon => byWeapon;

        // Formula the player's resolver uses; null = the default layers.
        public DamageFormulaSO Formula { get; set; }

        // Last direct hit, with the formula multipliers that applied to it
        public bool HasLastDirect { get; private set; }
        public float LastDirectDamage { get; private set; }
        public DamageTypeSO LastDirectType { get; private set; }
        public bool LastDirectCrit { get; private set; }
        public bool LastDirectPrecision { get; private set; }
        // Damage before the multipliers; approximate when a hit runs more than one damage effect
        public float LastDirectBase { get; private set; }
        public IReadOnlyList<Factor> LastFactors => lastFactors;

        // Newest first; i below RecentStored.
        public int RecentStored => recentStored;
        public RecentHit Recent(int i) => recentHits[(recentHead - 1 - i + RecentCount * 2) % RecentCount];

        public float StatusDamage(Combat.Status.StatusSO status)
            => status != null && statusDamage.TryGetValue(status, out float d) ? d : 0f;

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
            byWeapon.Clear();
            for (int i = 0; i < bySource.Length; i++) bySource[i] = 0f;
            FirstHitTime = LastHitTime = -1f;
            Total = DirectDamage = BestDps = LastHit = critMultiplierSum = 0f;
            Hits = DirectHits = Crits = PrecisionHits = ShotsFired = 0;
            lastHitFrame = -1;
            recentStored = recentHead = 0;
            lastFactors.Clear();
            statusDamage.Clear();
            HasLastDirect = LastDirectCrit = LastDirectPrecision = false;
            LastDirectDamage = LastDirectBase = 0f;
            LastDirectType = null;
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
                AddWeapon(WeaponName(ctx.DamageSource), damage);
                Explain(ctx);
            }
            if (ctx.SourceStatus != null)
                statusDamage[ctx.SourceStatus] = StatusDamage(ctx.SourceStatus) + damage;
            AddRecent(ctx);

            recent.Enqueue((now, damage));
            Trim();
            // Full windows only, so one opening hit can't set the record
            if (now - FirstHitTime >= window) BestDps = Mathf.Max(BestDps, RecentDamage / window);
        }

        // The formula's multipliers for this hit, read while the hit is live.
        private void Explain(HitContext ctx)
        {
            var layers = Formula != null ? Formula.layers : (defaultLayers ??= DamageFormulaSO.DefaultLayers());
            var mask = ctx.Source.ToMask();
            var type = ctx.DamageType;
            bool chain = ctx.ChainDepth > 0;
            float product = 1f;
            lastFactors.Clear();
            for (int i = 0; i < layers.Count; i++)
            {
                var l = layers[i];
                if (l == null || (l.appliesTo & mask) == 0) continue;
                float f = l.layer == DamageLayer.Stat ? DamageFormulaSO.StatFactor(l, ctx, type)
                                                      : DamageFormulaSO.Factor(l.layer, ctx, type, chain);
                product *= f;
                if (!Mathf.Approximately(f, 1f)) lastFactors.Add(new Factor(FactorName(l), f));
            }
            HasLastDirect = true;
            LastDirectDamage = ctx.DamageDealt;
            LastDirectType = type;
            LastDirectCrit = ctx.WasCrit;
            LastDirectPrecision = ctx.BodyPartHit == BodyPart.Head;
            LastDirectBase = product > 0f ? ctx.DamageDealt / product : 0f;
        }

        private static string FactorName(DamageFormulaLayer l)
        {
            switch (l.layer)
            {
                case DamageLayer.Hitbox: return "Hitbox";
                case DamageLayer.Crit: return "Crit";
                case DamageLayer.Condition: return "Perks";
                case DamageLayer.PelletShare: return "Pellet";
                case DamageLayer.ElementIdentity: return "Element";
                case DamageLayer.Precision: return "Precision";
                case DamageLayer.RangeFalloff: return "Falloff";
                case DamageLayer.ChainFalloff: return "Chain";
                case DamageLayer.ElementDamage: return "Elem dmg";
                case DamageLayer.Defense: return "Defense";
                default: return l.Name;
            }
        }

        // Pellets of one shot share a row.
        private void AddRecent(HitContext ctx)
        {
            bool direct = ctx.Source == HitSource.Direct;
            bool precision = direct && ctx.BodyPartHit == BodyPart.Head;
            if (direct && recentStored > 0)
            {
                int last = (recentHead - 1 + RecentCount) % RecentCount;
                var r = recentHits[last];
                if (r.Source == HitSource.Direct && ReferenceEquals(r.From, ctx.DamageSource) && r.ShotId == ctx.Shot.ShotId)
                {
                    r.Damage += ctx.DamageDealt;
                    r.Crit |= ctx.WasCrit;
                    r.Precision |= precision;
                    recentHits[last] = r;
                    return;
                }
            }
            recentHits[recentHead] = new RecentHit
            {
                Damage = ctx.DamageDealt,
                Type = ctx.DamageType,
                Source = ctx.Source,
                Status = ctx.SourceStatus,
                Crit = ctx.WasCrit,
                Precision = precision,
                From = ctx.DamageSource,
                ShotId = ctx.Shot.ShotId
            };
            recentHead = (recentHead + 1) % RecentCount;
            if (recentStored < RecentCount) recentStored++;
        }

        private static string WeaponName(IDamageSource source)
        {
            if (source is WeaponDamageSource w && w.Weapon != null)
                return string.IsNullOrEmpty(w.Weapon.displayName) ? w.Weapon.name : w.Weapon.displayName;
            return source is Object o && o != null ? o.name : "Other";
        }

        private void AddWeapon(string name, float damage)
        {
            for (int i = 0; i < byWeapon.Count; i++)
            {
                if (byWeapon[i].Name != name) continue;
                byWeapon[i] = new WeaponShare(name, byWeapon[i].Damage + damage);
                return;
            }
            byWeapon.Add(new WeaponShare(name, damage));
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
