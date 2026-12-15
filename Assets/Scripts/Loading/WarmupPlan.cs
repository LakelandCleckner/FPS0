using System;
using System.Collections.Generic;
using UnityEngine;
using Combat.Core;
using Combat.Effects;
using Combat.Enemies;
using Combat.Feedback;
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
        private readonly List<Step> extras = new List<Step>();
        private int fuses;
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

        public void AddFuses(int reference) => fuses = Mathf.Max(fuses, reference);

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

        // Its aura and end effect, and whatever it converts to
        public void AddStatus(StatusSO status)
        {
            if (status != null && statuses.Add(status)) status.AddWarmup(this);
        }

        // The type's hit sound and the status it applies
        public void AddDamageType(DamageTypeSO type)
        {
            if (type == null || !types.Add(type)) return;
            AddClip(type.hitSound);
            AddStatus(type.status);
        }

        // Any weapon can drop or be equipped mid-run, so all of them count
        private void AddWeapons()
        {
            var registry = SaveRegistry.Active;
            if (registry != null)
                foreach (var w in registry.weapons)
                {
                    if (w == null) continue;
                    AddClip(w.fireClip);
                    AddClip(w.emptyClip);
                    AddClip(w.reloadClip);
                    AddDamageType(w.baseDamageType);
                }
            // By index: reaching a type can load another, which adds to the list
            for (int i = 0; i < DamageTypeSO.Loaded.Count; i++) AddDamageType(DamageTypeSO.Loaded[i]);
        }

        // What the rehearsal plays once
        public void EachVfx(Action<GameObject, Color, bool> play)
        {
            foreach (var v in vfx) play(v.Prefab, v.Tint, v.Colorize);
        }

        public void EachBody(Action<EnemySpawnDef> play)
        {
            foreach (var b in bodies) play(b.Def);
        }

        public void EachStatus(Action<StatusSO> play)
        {
            foreach (var s in statuses) play(s);
        }

        // ---- steps ----

        // Only what the pools are missing, so a second visit is quick. Call after SceneWarmup has taken this plan's MaxEnemies.
        public List<Step> Build()
        {
            var steps = new List<Step>();
            AddWeapons();

#if UNITY_EDITOR
            if (CodeWarmup.Wanted) steps.Add(CodeWarmup.Step());
#endif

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

            int fusesMade = DeathBlastFuse.Warmed;
            Add(steps, "Blast fuses", SceneWarmup.Scaled(fuses) - fusesMade, 0.2f, i => DeathBlastFuse.Prewarm(fusesMade + i + 1));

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
