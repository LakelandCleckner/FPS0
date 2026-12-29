using System;
using System.Collections.Generic;
using UnityEngine;
using Combat.Audio;
using Combat.Core;
using Combat.Delivery;
using Combat.Effects;
using Combat.Enemies;
using Combat.Feedback;
using Combat.Hazards;
using Combat.Loot;
using Combat.Saving;
using Combat.Spawning;
using Combat.Status;
using Combat.Weapons;

namespace Combat.Loading
{
    // A scene component that knows what its scene will spawn (runs, spawners, the stress test).
    public interface IWarmupSource
    {
        void AddWarmup(WarmupPlan plan);
    }

    // What to make behind the loading screen. Sources add enemies; their shields, blasts and loot follow from the definition.
    public sealed class WarmupPlan
    {
        // Prewarm counts on shields and blasts are tuned for this many enemies at once
        public const int ReferenceEnemies = 200;
        // At the reference: floating numbers (328 out at once seen with 100 enemies) and damage totals
        private const int ReferenceNumbers = 800;
        private const int ReferenceTotals = 300;
        // Longer clips are music and ambience, left to load when played
        private const float MaxClipSeconds = 10f;
        // Bolts in the air at once per enemy shooter, and caps on projectiles made ahead
        private const int BoltsPerShooter = 2;
        private const int MaxEnemyProjectiles = 400;
        private const int MaxPlayerProjectiles = 64;
        // Caps on tracers, trails per style and tracer bodies per type made ahead; chain arcs at the reference
        private const int MaxTracers = 256;
        private const int MaxPlayerTracers = 64;
        private const int MaxTrailsPerStyle = 128;
        private const int MaxTracerBodiesPerType = 64;
        private const int ReferenceArcs = 96;
        // Hit effects and blasts per damage type at the reference; the Conductive element also sparks where every arc lands
        private const int ReferenceHits = 36;
        private const int ReferenceArcHits = 112;
        private const int ReferenceBlasts = 80;

        // One kind of thing to make; Make builds item i of Total
        public sealed class Step
        {
            public string Label;
            public float Cost = 1f;
            public int Total;
            // Runs when the step starts, for totals only known then
            public Action<Step> Prepare;
            public Action<int> Make;
        }

        private sealed class Body
        {
            public EnemySpawnDef Def;
            public int Alive, Spare;
            public bool Corpses, Shields;
        }

        private sealed class Vfx
        {
            public string Group;
            public GameObject Prefab;
            public Color Tint;
            public bool Colorize;
            public int Reference, Carriers;
        }

        private readonly List<Body> bodies = new List<Body>();
        private readonly List<Vfx> vfx = new List<Vfx>();
        private readonly List<LootTableSO> tables = new List<LootTableSO>();
        private readonly Dictionary<Component, int> pickups = new Dictionary<Component, int>();
        private readonly HashSet<AudioClip> clips = new HashSet<AudioClip>();
        private readonly HashSet<StatusSO> statuses = new HashSet<StatusSO>();
        private readonly HashSet<DamageTypeSO> types = new HashSet<DamageTypeSO>();
        // Projectiles in flight at once: enemy shooters add up, player weapons take the most of any one
        private readonly Dictionary<Projectile, int> enemyShots = new Dictionary<Projectile, int>();
        private readonly Dictionary<Projectile, int> playerShots = new Dictionary<Projectile, int>();
        // Shots per second and how long each flies (hitscan range for tracers, or projectile flight seconds)
        private readonly List<(float rate, float range, float seconds)> playerTracerShots = new List<(float, float, float)>();
        private readonly List<DamageTypeSO> tracerTypes = new List<DamageTypeSO>();
        private readonly List<RoundSO> rounds = new List<RoundSO>();
        private int enemyTracers;
        private int tracers;
        private readonly List<Step> extras = new List<Step>();
        private readonly HashSet<WeaponSO> weapons = new HashSet<WeaponSO>();
        // Recording runs only: every enemy look, and each weapon's first-person model
        private readonly List<EnemySpawnDef> looks = new List<EnemySpawnDef>();
        private readonly List<GameObject> weaponModels = new List<GameObject>();
        private int fuses;
        private bool fuseWarnings;
        private int groundPools;
        // One look per hazard, for the rehearsal
        private readonly List<(HazardPoolSpec spec, Color color)> hazards = new List<(HazardPoolSpec, Color)>();
        private int expected;

        public bool Empty => bodies.Count == 0;
        public int MaxEnemies => expected > 0 ? expected : ReferenceEnemies;

        // Most enemies alive at once; effect counts scale with it. Without one the reference counts are used in full.
        public void Expect(int enemies) => expected = Mathf.Max(expected, enemies);

        // Adds to the body's pool. Spare = bodies on top; corpses = room for the body's corpse cap too.
        public void AddEnemy(EnemySpawnDef def, int alive, int spare = 0, bool corpses = true)
        {
            var prefab = def.Prefab;
            if (!def.IsSet || prefab == null || alive <= 0) return;

            var body = bodies.Find(b => b.Def.Prefab == prefab);
            if (body == null) bodies.Add(body = new Body { Def = def });
            body.Alive += alive;
            body.Spare = Mathf.Max(body.Spare, spare);
            body.Corpses |= corpses;

            var arch = def.Archetype;
            var layers = new List<EnemyModifierSO>();
            def.CollectLayers(layers);
            DamageTypeSO element = null;
            EnemyShieldSO shield = null;
            var table = arch.lootTable;
            foreach (var m in layers)
            {
                if (m.kind == EnemyModifierKind.Element && m.element != null) element = m.element;
                if (m.shield != null) shield = m.shield;
                if (m.lootTable != null) table = m.lootTable;
            }

            body.Shields |= shield != null;
            if (shield != null) shield.AddWarmup(this, element, alive);
            foreach (var e in arch.deathEffects) if (e != null) e.AddWarmup(this, element);
            foreach (var m in layers)
                foreach (var e in m.deathEffects) if (e != null) e.AddWarmup(this, element);

            var loot = prefab.GetComponentInChildren<EnemyLootDropper>(true);
            if (loot != null) loot.AddWarmup(this, table);

            var ranged = prefab.GetComponentInChildren<EnemyRangedAttack>(true);
            if (ranged != null && ranged.Delivery is ProjectileDeliverySO bolt && bolt.projectile != null && bolt.projectile.prefab != null)
            {
                enemyShots.TryGetValue(bolt.projectile.prefab, out int n);
                enemyShots[bolt.projectile.prefab] = Mathf.Min(MaxEnemyProjectiles, n + alive * BoltsPerShooter);
                enemyTracers += alive * BoltsPerShooter;
            }
            else if (ranged != null) enemyTracers += alive;
        }

        // Reference = count at ReferenceEnemies. Carriers = enemies holding one each, never scaled down.
        public void AddVfx(string group, GameObject prefab, Color tint, int reference, bool colorize = false, int carriers = 0)
        {
            if (prefab == null || reference <= 0) return;
            var e = vfx.Find(v => v.Prefab == prefab && v.Tint == tint && v.Colorize == colorize);
            if (e == null) vfx.Add(e = new Vfx { Group = group, Prefab = prefab, Tint = tint, Colorize = colorize });
            e.Reference = Mathf.Max(e.Reference, reference);
            e.Carriers += carriers;
        }

        // Warning = a blast that shows the warning sphere, so the fuses get one too
        public void AddFuses(int reference, bool warning = false)
        {
            fuses = Mathf.Max(fuses, reference);
            fuseWarnings |= warning;
        }

        // Ground pools are shared by all death hazards, so the largest count wins
        public void AddGroundPools(HazardPoolSpec spec, Color color, int reference)
        {
            if (spec == null || reference <= 0) return;
            groundPools = Mathf.Max(groundPools, reference);
            if (!hazards.Exists(h => h.spec == spec)) hazards.Add((spec, color));
        }

        // For a source that makes its own items; total is what it still needs
        public void AddStep(string label, int total, float cost, Action<int> make) => Add(extras, label, total, cost, make);

        public void AddLootTable(LootTableSO table)
        {
            if (table != null && !tables.Contains(table)) tables.Add(table);
        }

        public void AddPickup(Component prefab, int count)
        {
            if (prefab == null || count <= 0) return;
            pickups.TryGetValue(prefab, out int n);
            pickups[prefab] = Mathf.Max(n, count);
            if (prefab is IWarmupSource source) source.AddWarmup(this);
        }

        // Samples of short clips load behind the cover instead of on first play
        public void AddClip(AudioClip clip)
        {
            if (clip != null && clip.length <= MaxClipSeconds && clip.loadType != AudioClipLoadType.Streaming) clips.Add(clip);
        }

        // All of a sound's clips
        public void AddSound(SoundSO sound)
        {
            if (sound == null) return;
            foreach (var clip in sound.clips) AddClip(clip);
        }

        // Its aura and end effect, and whatever it converts to
        public void AddStatus(StatusSO status)
        {
            if (status != null && statuses.Add(status)) status.AddWarmup(this);
        }

        // The type's hit sound, hit effect, blast and the status it applies
        public void AddDamageType(DamageTypeSO type)
        {
            if (type == null || !types.Add(type)) return;
            AddClip(type.hitSound);
            AddVfx("Hits", type.hitVfx, type.color, type.status is ConductiveStatusSO ? ReferenceArcHits : ReferenceHits, type.colorizeVfx);
            AddVfx("Blasts", type.blastVfx, type.color, ReferenceBlasts, type.colorizeVfx);
            AddStatus(type.status);
        }

        // Any weapon can drop or be equipped mid-run, so all of them count
        private void AddWeapons()
        {
            var registry = SaveRegistry.Active;
            if (registry != null)
                foreach (var w in registry.weapons) AddWeapon(w);
            // By index: reaching a type can load another, which adds to the list
            for (int i = 0; i < DamageTypeSO.Loaded.Count; i++) AddDamageType(DamageTypeSO.Loaded[i]);
        }

        private void AddWeapon(WeaponSO w)
        {
            if (w == null || !weapons.Add(w)) return;
            AddClip(w.fireClip);
            AddClip(w.emptyClip);
            AddClip(w.reloadClip);
            AddDamageType(w.baseDamageType);
            AddWeaponShots(w);
            var round = w.roundOverride != null ? w.roundOverride : w.archetype != null ? w.archetype.round : null;
            if (round != null && !rounds.Contains(round)) rounds.Add(round);
        }

        // Recording runs (shader variants in the editor, pipeline states in a recording build): one of every enemy, preset,
        // modifier look, status, damage type and weapon in the catalog, so the rehearsal draws all of them
        public void AddEverything(RecordingCatalog catalog)
        {
            if (catalog == null) { Debug.LogError("[Warmup] Recording without a catalog, so only the scene's own content is shown."); return; }
            foreach (var a in catalog.archetypes) if (a != null) AddLook(new EnemySpawnDef(null, a));
            foreach (var v in catalog.variants) if (v != null) AddLook(new EnemySpawnDef(v));
            // Each modifier once on the first archetype with a body: its look, glow, element and shield
            var host = catalog.archetypes.Find(a => a != null && a.bodyPrefab != null);
            if (host != null)
                foreach (var m in catalog.modifiers) if (m != null) AddLook(new EnemySpawnDef(null, host, new List<EnemyModifierSO> { m }));

            foreach (var s in catalog.statuses) if (s != null) Guard(s, () => AddStatus(s));
            foreach (var t in catalog.damageTypes) if (t != null) Guard(t, () => AddDamageType(t));
            foreach (var w in catalog.weapons)
                if (w != null)
                    Guard(w, () =>
                    {
                        AddWeapon(w);
                        var model = w.viewmodel != null ? w.viewmodel.gunPrefab : null;
                        if (model != null && !weaponModels.Contains(model)) weaponModels.Add(model);
                    });
        }

        private void AddLook(EnemySpawnDef def)
        {
            if (!def.IsSet || def.Prefab == null) return;
            Guard(def.Archetype, () =>
            {
                AddEnemy(def, 1, 0, false);
                looks.Add(def);
            });
        }

        // One broken asset is logged and skipped, so the rest still record
        private static void Guard(UnityEngine.Object asset, Action add)
        {
            try { add(); }
            catch (Exception e) { Debug.LogException(e, asset); }
        }

        // Projectile deliveries on the weapon's fire mode, burst overrides included
        private void AddWeaponShots(WeaponSO w)
        {
            var arch = w.archetype;
            if (arch == null || arch.primaryFire == null) return;
            float rpm = arch.roundsPerMinute + w.roundsPerMinuteDelta;
            AddDeliveryShots(arch.primaryFire.delivery, rpm);
            foreach (var o in arch.primaryFire.deliveryOverrides)
                if (o != null) AddDeliveryShots(o.delivery, rpm);
        }

        // Shots in flight at the fire rate over one flight, pellets counted
        private void AddDeliveryShots(DeliverySO delivery, float rpm)
        {
            int pellets = 1;
            if (delivery is PelletDeliverySO pellet)
            {
                pellets = Mathf.Max(1, pellet.pattern.Count);
                delivery = pellet.pelletDelivery;
            }
            float rate = Mathf.Max(0f, rpm) / 60f * pellets;
            if (delivery is HitscanDeliverySO hitscan) playerTracerShots.Add((rate, hitscan.range, 0f));
            if (!(delivery is ProjectileDeliverySO pd) || pd.projectile == null || pd.projectile.prefab == null) return;

            var c = pd.projectile.config;
            float flight = Mathf.Min(c.maxLifetime, c.maxDistance / Mathf.Max(0.1f, c.speed));
            playerTracerShots.Add((rate, 0f, flight));
            int shots = Mathf.CeilToInt(Mathf.Max(0f, rpm) / 60f * flight) + 1;
            int count = Mathf.Clamp(shots * pellets, pellets, MaxPlayerProjectiles);
            var prefab = pd.projectile.prefab;
            playerShots.TryGetValue(prefab, out int n);
            playerShots[prefab] = Mathf.Max(n, count);
        }

        // Tracers in flight at once: enemy shooters plus the busiest player weapon, at the slowest tracer
        private void AddTracers()
        {
            float speed = float.MaxValue, linger = 0f;
            foreach (var t in types)
                if (TracerVfx.Uses(t))
                {
                    tracerTypes.Add(t);
                    speed = Mathf.Min(speed, t.tracerSpeed);
                    linger = Mathf.Max(linger, t.tracerLinger);
                }
            if (tracerTypes.Count == 0) return;

            int player = 0;
            foreach (var (rate, range, seconds) in playerTracerShots)
            {
                float life = (range > 0f ? range / speed : seconds) + linger;
                player = Mathf.Max(player, Mathf.CeilToInt(rate * life) + 1);
            }
            tracers = Mathf.Min(MaxTracers, Mathf.Min(player, MaxPlayerTracers) + enemyTracers);

            int bodies = Mathf.Min(tracers, MaxTracerBodiesPerType);
            foreach (var t in tracerTypes)
                if (t.tracerVfx != null) AddVfx("Tracers", t.tracerVfx, t.color, bodies, t.colorizeVfx, bodies);
        }

        // Each tracer type with a round, then each other round, for the rehearsal
        public void EachTracer(Action<DamageTypeSO, RoundSO> play)
        {
            if (tracerTypes.Count == 0) return;
            var first = rounds.Count > 0 ? rounds[0] : null;
            foreach (var t in tracerTypes) play(t, first);
            for (int i = 1; i < rounds.Count; i++) play(tracerTypes[0], rounds[i]);
        }

        // Each arc material in use (null = the default line), for the rehearsal
        public void EachArc(Action<Material, Color> play)
        {
            var seen = new HashSet<Material>();
            foreach (var t in types)
                if (t.arcMaterial != null && seen.Add(t.arcMaterial)) play(t.arcMaterial, t.color);
            play(null, Color.white);
        }

        // What the rehearsal plays once
        public void EachVfx(Action<GameObject, Color, bool> play)
        {
            foreach (var v in vfx) play(v.Prefab, v.Tint, v.Colorize);
        }

        public void EachHazard(Action<HazardPoolSpec, Color> play)
        {
            foreach (var (spec, color) in hazards) play(spec, color);
        }

        public void EachBody(Action<EnemySpawnDef> play)
        {
            foreach (var b in bodies) play(b.Def);
        }

        public void EachStatus(Action<StatusSO> play)
        {
            foreach (var s in statuses) play(s);
        }

        // Recording runs only (empty otherwise): every enemy look, one body each
        public void EachLook(Action<EnemySpawnDef> play)
        {
            foreach (var d in looks) play(d);
        }

        // Recording runs only (empty otherwise): each weapon's first-person gun model
        public void EachWeaponModel(Action<GameObject> play)
        {
            foreach (var m in weaponModels) play(m);
        }

        // ---- steps ----

        // Only what the pools are missing, so a second visit is quick. Call after SceneWarmup has taken this plan's MaxEnemies.
        public List<Step> Build()
        {
            var steps = new List<Step>();
            foreach (var sound in GameSoundsSO.Active.Shared()) AddSound(sound);
            AddWeapons();
            AddTracers();

#if UNITY_EDITOR
            if (CodeWarmup.Wanted) steps.Add(CodeWarmup.Step());
#endif
            // Recording runs draw everything cold, so nothing is warmed ahead. Pipeline states cover the shaders too,
            // so the variant list only runs without a matching pipeline state file (DirectX 11, or none recorded yet).
            if (!ShaderVariantRecording.Active)
            {
                var states = PipelineStateWarmup.Step();
                if (states != null) steps.Add(states);
                else
                {
                    var shaders = ShaderWarmup.Step();
                    if (shaders != null) steps.Add(shaders);
                }
            }

            if (tables.Count > 0)
                Add(steps, "Loot tables", tables.Count, 10f, i => tables[i].WarmPools());

            // Before the bodies, whose loot droppers would otherwise fill these in one go
            foreach (var kv in pickups)
            {
                var prefab = kv.Key;
                Add(steps, "Pickups: " + prefab.name, kv.Value - PickupPool.FreeOf(prefab), 1f, i => PickupPool.AddFree(prefab));
            }

            var spawner = UnityEngine.Object.FindFirstObjectByType<EnemySpawner>();
            if (spawner != null)
                foreach (var b in bodies)
                {
                    var def = b.Def;
                    int total = b.Alive + b.Spare + (b.Corpses ? EnemySpawner.CorpseRoom(def) : 0);
                    spawner.PoolCounts(def, out _, out int have);
                    Add(steps, "Enemies: " + def.Archetype.StatSourceLabel, total - have, 10f, i => spawner.PrewarmTotal(def, have + i + 1, b.Shields));
                }

            foreach (var v in vfx)
            {
                var e = v;
                int count = Mathf.Max(SceneWarmup.Scaled(e.Reference), e.Carriers);
                VfxPool.SetGroup(e.Prefab, e.Tint, e.Colorize, e.Group);
                int free = VfxPool.FreeCount(e.Prefab, e.Tint, e.Colorize);
                Add(steps, e.Group + ": " + e.Prefab.name, count - free, 2f, i => VfxPool.Prewarm(e.Prefab, e.Tint, free + i + 1, e.Colorize));
            }

            var shots = new Dictionary<Projectile, int>(enemyShots);
            foreach (var kv in playerShots)
            {
                shots.TryGetValue(kv.Key, out int n);
                shots[kv.Key] = n + kv.Value;
            }
            if (shots.Count > 0)
            {
                var projectiles = ProjectilePool.Instance;
                foreach (var kv in shots)
                {
                    var prefab = kv.Key;
                    Add(steps, "Projectiles: " + prefab.name, kv.Value - projectiles.FreeCount(prefab), 1f, i => projectiles.AddFree(prefab));
                }
            }

            if (tracers > 0)
            {
                bool withRound = rounds.Count > 0;
                Add(steps, "Tracers", tracers - TracerVfx.FreeCount, 1f, i => TracerVfx.AddFree(withRound));
                var styles = new HashSet<TrailStyle>();
                foreach (var t in tracerTypes) if (t.trailStyle != TrailStyle.None) styles.Add(t.trailStyle);
                int trails = Mathf.Min(tracers, MaxTrailsPerStyle);
                foreach (var s in styles)
                {
                    var style = s;
                    Add(steps, "Element trails: " + style, trails - ElementTrail.FreeCount(style), 2f, i => ElementTrail.AddFree(style));
                }
            }
            Add(steps, "Chain arcs", SceneWarmup.Scaled(ReferenceArcs) - ArcVfx.FreeCount, 0.5f, i => ArcVfx.AddFree());

            int fusesMade = DeathBlastFuse.Warmed;
            bool warning = fuseWarnings;
            if (warning) Add(steps, "Blast warning spheres", DeathBlastFuse.MissingWarnings, 0.5f, i => DeathBlastFuse.AddWarning());
            Add(steps, "Blast fuses", SceneWarmup.Scaled(fuses) - fusesMade, 0.2f, i => DeathBlastFuse.Prewarm(fusesMade + i + 1, warning));
            if (groundPools > 0) Add(steps, "Ground pools", SceneWarmup.Scaled(groundPools) - HazardPool.FreeCount, 0.5f, i => HazardPool.AddFree());

            var floating = DamageNumberPool.Instance;
            if (floating != null) Add(steps, "Damage numbers", SceneWarmup.Scaled(ReferenceNumbers) - floating.FreeCount, 1f, i => floating.AddFree());
            var rolling = DamageAccumulatorRegistry.Instance;
            if (rolling != null) Add(steps, "Damage totals", SceneWarmup.Scaled(ReferenceTotals) - rolling.FreeCount, 1f, i => rolling.AddFree());

            steps.AddRange(extras);

            // Added even with nothing to load, so the readout shows how many clips it knows
            var unloaded = new List<AudioClip>();
            foreach (var c in clips) if (c.loadState == AudioDataLoadState.Unloaded) unloaded.Add(c);
            steps.Add(new Step
            {
                Label = $"Sounds ({clips.Count} clips, {clips.Count - unloaded.Count} already loaded)",
                Total = unloaded.Count,
                Make = i => unloaded[i].LoadAudioData()
            });
            return steps;
        }

        private static void Add(List<Step> steps, string label, int total, float cost, Action<int> make)
        {
            if (total > 0) steps.Add(new Step { Label = label, Total = total, Cost = cost, Make = make });
        }
    }
}
