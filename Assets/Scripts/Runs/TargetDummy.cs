using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using Combat.AI;
using Combat.Core;
using Combat.Enemies;
using Combat.Events;
using Combat.Interaction;
using Combat.Progression;
using Combat.Stats;

namespace Combat.Runs
{
    // An enemy body that only takes hits: AI, movement, attacks and loot off, never dies, refills after a pause.
    // Records the player's hits on it; Player/ResetDummy clears the record, interacting shows or hides the readout.
    // Player/DummyResist cycles its resistance preset: none, each archetype, then custom.
    // Runs before the enemy scripts so their OnEnable and Start never happen.
    [DefaultExecutionOrder(-500)]
    [RequireComponent(typeof(CombatantHealth))]
    public class TargetDummy : Interactable
    {
        [Min(1f)] [SerializeField] private float maxHealth = 5000f;
        [Tooltip("Seconds without damage before health refills.")]
        [Min(0f)] [SerializeField] private float refillDelay = 3f;
        [Tooltip("Seconds of damage the DPS readout sums.")]
        [Min(0.5f)] [SerializeField] private float window = 5f;

        [Header("Resistances")]
        [Tooltip("0 = none, then each archetype below in order, then Custom.")]
        [Min(0)] [SerializeField] private int resistPreset;
        [Tooltip("Archetypes offered as presets. Filled by Setup Hub.")]
        [SerializeField] private List<EnemyArchetypeSO> archetypes = new List<EnemyArchetypeSO>();
        [Tooltip("Damage types whose resistances an archetype preset copies. Filled by Setup Hub.")]
        [SerializeField] private List<DamageTypeSO> damageTypes = new List<DamageTypeSO>();
        [Tooltip("Custom preset: resist per damage type.")]
        [SerializeField] private List<DamageAffinity> customResists = new List<DamageAffinity>();
        [Tooltip("Custom preset: resist to all damage. 0.3 = takes 30% less, -0.3 = takes 30% more.")]
        [SerializeField] private float customGeneral;

        public static readonly List<TargetDummy> Active = new List<TargetDummy>();

        // Readout panel shown; flipped by interacting with any dummy.
        public static bool ReadoutVisible { get; private set; } = true;

        private CombatantHealth health;
        private CombatantStats stats;
        private EnemyDefinitionApplier applier;
        private WeaponEventBus bus;
        private InputAction resetAction, resistAction;
        private readonly object resistOwner = new object();
        private float lastDamageTime = -999f;

        public DummySession Session { get; private set; }
        public CombatantHealth Health => health;
        public Combat.Status.StatusReceiver Statuses { get; private set; }
        public float Window => window;
        public float LastHit => Session.LastHit;
        public float RecentDamage => Session.RecentDamage;
        public float Dps => Session.Dps;
        // Readable name of the reset binding, following rebinds.
        public string ResetKeyName => resetAction != null ? resetAction.GetBindingDisplayString(0) : "";
        public string ResistKeyName => resistAction != null ? resistAction.GetBindingDisplayString(0) : "";

        public IReadOnlyList<EnemyArchetypeSO> Archetypes => archetypes;
        public IReadOnlyList<DamageTypeSO> DamageTypes => damageTypes;
        public int PresetCount => archetypes.Count + 2;
        // Archetype the current preset copies; null for None and Custom.
        public EnemyArchetypeSO PresetArchetype
            => resistPreset >= 1 && resistPreset <= archetypes.Count ? archetypes[resistPreset - 1] : null;

        public int ResistPreset
        {
            get => resistPreset;
            set { resistPreset = PresetCount > 0 ? (value % PresetCount + PresetCount) % PresetCount : 0; ApplyResists(); }
        }

        public string PresetName(int i)
        {
            if (i <= 0) return "None";
            if (i > archetypes.Count) return "Custom";
            var a = archetypes[i - 1];
            return a == null ? "(missing)" : a.StatSourceLabel;
        }

        private void Reset() => prompt = "Show or hide readout";

        private void Awake()
        {
            if (prompt == "Use") prompt = "Show or hide readout";
            health = GetComponent<CombatantHealth>();
            stats = GetComponent<CombatantStats>();
            Statuses = GetComponent<Combat.Status.StatusReceiver>();
            Session = new DummySession(window);
            Strip();
            applier = GetComponent<EnemyDefinitionApplier>();
            if (applier != null && applier.HasDefinition) applier.SetArchetype(null);
            health.CannotDie = true;
            health.MaxHealthOverride = maxHealth;
        }

        private void OnEnable()
        {
            Active.Add(this);
            health.DamageTaken += HandleDamage;
            stats.ModifiersCleared += ApplyResists;
            Listen();
        }

        private void OnDisable()
        {
            Active.Remove(this);
            health.DamageTaken -= HandleDamage;
            stats.ModifiersCleared -= ApplyResists;
            if (bus != null)
            {
                bus.Unsubscribe(WeaponEventType.Hit, HandleHit);
                bus.Unsubscribe(WeaponEventType.ShotFired, HandleShot);
            }
            bus = null;
        }

        private void Start()
        {
            Listen();
            var input = PlayerInputRouter.Local;
            if (input != null) resetAction = input.Inputs.asset.FindAction("Player/ResetDummy");
            if (resetAction == null) Debug.LogWarning("[TargetDummy] ResetDummy missing from the Player input map.");
            if (input != null) resistAction = input.Inputs.asset.FindAction("Player/DummyResist");
            if (resistAction == null) Debug.LogWarning("[TargetDummy] DummyResist missing from the Player input map.");
            ApplyResists();
        }

        private void OnValidate()
        {
            if (!Application.isPlaying || health == null) return;
            health.MaxHealthOverride = maxHealth;
            ResistPreset = resistPreset;
        }

        // The player's own bus carries every hit it resolves: shots, status ticks and chains.
        private void Listen()
        {
            if (bus != null) return;
            var player = FindFirstObjectByType<PlayerMovement>();
            if (player == null) return;
            bus = player.GetComponentInParent<WeaponEventBus>();
            if (bus == null) bus = player.GetComponentInChildren<WeaponEventBus>();
            if (bus == null) return;
            var resolver = bus.GetComponentInChildren<Combat.Core.WeaponHitResolver>(true);
            if (resolver != null) Session.Formula = resolver.Formula;
            bus.Subscribe(WeaponEventType.Hit, HandleHit, null, HitSourceMask.All);
            bus.Subscribe(WeaponEventType.ShotFired, HandleShot);
        }

        private void Update()
        {
            if (resetAction != null && resetAction.WasPressedThisFrame()) ResetDummy();
            if (resistAction != null && resistAction.WasPressedThisFrame()) ResistPreset = resistPreset + 1;
            if (health.CurrentHealth < health.MaxHealth && Time.time - lastDamageTime >= refillDelay)
                health.Heal(health.MaxHealth);
        }

        public override void Interact(Interactor by) => ReadoutVisible = !ReadoutVisible;

        // Full health and an empty record.
        public void ResetDummy()
        {
            Session.Reset();
            lastDamageTime = -999f;
            health.Heal(health.MaxHealth);
        }

        private void HandleHit(WeaponEvent evt)
        {
            var ctx = evt.Hit;
            if (ctx == null || !ReferenceEquals(ctx.Target, stats)) return;
            Session.AddHit(ctx);
        }

        private void HandleShot(WeaponEvent evt) => Session.AddShot();

        // Swaps the preset's stat modifiers onto the dummy; they go through the normal defense step.
        private void ApplyResists()
        {
            var c = stats != null ? stats.Container : null;
            if (c == null) return;
            c.RemoveAllFromOwner(resistOwner);
            var taken = health.DefenseKeys != null ? health.DefenseKeys.damageTaken : null;
            var arch = PresetArchetype;
            if (arch != null)
            {
                foreach (var type in damageTypes)
                    if (type != null && type.resistanceStat != null) SetTo(c, type.resistanceStat, BaseOf(arch, type.resistanceStat));
                if (taken != null) SetTo(c, taken, BaseOf(arch, taken));
            }
            else if (resistPreset > archetypes.Count)
            {
                foreach (var a in customResists)
                    if (a != null && a.type != null && a.type.resistanceStat != null && a.resist != 0f)
                        c.AddModifier(new StatModifier(a.type.resistanceStat, StatResolver.FLAT, a.resist), resistOwner);
                if (taken != null && customGeneral != 0f)
                    c.AddModifier(new StatModifier(taken, StatResolver.FLAT, -customGeneral), resistOwner);
            }
            Session.Reset();
        }

        // A flat modifier that moves the stat's base to the value.
        private void SetTo(StatContainer c, StatDefinitionSO stat, float value)
        {
            float delta = value - c.GetBase(stat);
            if (!Mathf.Approximately(delta, 0f)) c.AddModifier(new StatModifier(stat, StatResolver.FLAT, delta), resistOwner);
        }

        // Tier the time to kill readout uses: highest cleared + 1.
        public static int KillTier => (RunManager.Active != null ? RunManager.Active.HighestCleared : 0) + 1;

        // An archetype's max health at a tier, Minor rank.
        public float HealthAt(EnemyArchetypeSO arch, int tier)
        {
            var stat = health.MaxHealthStat;
            if (arch == null || stat == null) return 0f;
            float hp = BaseOf(arch, stat);
            var scaling = Tier.Scaling;
            return scaling != null ? hp * scaling.HealthFactor(tier) : hp;
        }

        // Session damage scaled from the dummy's preset resistances to an archetype's, as a factor of the total.
        // Uses the preset's values, not live debuffs, so debuffs the player applies still count.
        public float DamageFactorAgainst(EnemyArchetypeSO arch)
        {
            var s = Session;
            if (arch == null || s.Total <= 0f) return 0f;
            var taken = health.DefenseKeys != null ? health.DefenseKeys.damageTaken : null;
            float gFrom = taken != null ? Mathf.Max(0f, 1f + PresetValue(taken)) : 1f;
            float gTo = taken != null ? Mathf.Max(0f, 1f + BaseOf(arch, taken)) : 1f;
            if (gFrom <= 0f) return 0f;
            float sum = 0f;
            foreach (var share in s.ByType)
            {
                var res = share.Type != null ? share.Type.resistanceStat : null;
                float from = res != null ? Mathf.Max(0f, 1f - PresetValue(res)) : 1f;
                float to = res != null ? Mathf.Max(0f, 1f - BaseOf(arch, res)) : 1f;
                if (from > 0f) sum += share.Damage * to / from;
            }
            return sum * gTo / gFrom / s.Total;
        }

        // The dummy's value for a stat under its preset, without live debuffs.
        private float PresetValue(StatDefinitionSO stat)
        {
            var arch = PresetArchetype;
            if (arch != null) return BaseOf(arch, stat);
            float v = stats.Container != null ? stats.Container.GetBase(stat) : stat.defaultValue;
            if (resistPreset <= archetypes.Count) return v;
            foreach (var a in customResists)
                if (a != null && a.type != null && a.type.resistanceStat == stat) v += a.resist;
            var taken = health.DefenseKeys != null ? health.DefenseKeys.damageTaken : null;
            if (stat == taken) v -= customGeneral;
            return v;
        }

        // An archetype's base for a stat: its own list, else its prefab's, else the stat's default.
        public static float BaseOf(EnemyArchetypeSO arch, StatDefinitionSO stat)
        {
            foreach (var b in arch.baseStats)
                if (b.stat == stat) return b.baseValue;
            var prefab = arch.bodyPrefab != null ? arch.bodyPrefab.GetComponentInChildren<CombatantStats>(true) : null;
            if (prefab != null && prefab.TryGetBase(stat, out float v)) return v;
            return stat.defaultValue;
        }

        private void HandleDamage(float damage)
        {
            if (damage > 0f) lastDamageTime = Time.time;
        }

        // Keeps what takes and shows hits: hitboxes, stats, health, statuses, the health bar's definition and the idle pose.
        private void Strip()
        {
            foreach (var b in GetComponentsInChildren<Behaviour>(true))
            {
                if (b == this || b is EnemyHitbox || b is CombatantStats || b is CombatantHealth
                    || b is EnemyDefinitionApplier || b is Animator || b is EnemyShooterAnimator
                    || b.GetType().Namespace == "Combat.Status")
                    continue;
                b.enabled = false;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Active.Clear();
            ReadoutVisible = true;
        }
    }
}
