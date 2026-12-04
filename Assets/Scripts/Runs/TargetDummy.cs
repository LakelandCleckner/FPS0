using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using Combat.AI;
using Combat.Enemies;
using Combat.Events;
using Combat.Interaction;
using Combat.Stats;

namespace Combat.Runs
{
    // An enemy body that only takes hits: AI, movement, attacks and loot off, never dies, refills after a pause.
    // Records the player's hits on it; Player/ResetDummy clears the record, interacting shows or hides the readout.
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

        public static readonly List<TargetDummy> Active = new List<TargetDummy>();

        // Readout panel shown; flipped by interacting with any dummy.
        public static bool ReadoutVisible { get; private set; } = true;

        private CombatantHealth health;
        private CombatantStats stats;
        private EnemyDefinitionApplier applier;
        private WeaponEventBus bus;
        private InputAction resetAction;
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
            Listen();
        }

        private void OnDisable()
        {
            Active.Remove(this);
            health.DamageTaken -= HandleDamage;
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
        }

        private void OnValidate()
        {
            if (Application.isPlaying && health != null) health.MaxHealthOverride = maxHealth;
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
