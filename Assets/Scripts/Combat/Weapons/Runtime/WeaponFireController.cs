using System;
using System.Collections.Generic;
using UnityEngine;
using Combat.Core;
using Combat.Delivery;
using Combat.Events;
using Combat.Sources;

namespace Combat.Weapons
{
    // The weapon runtime coordinator. Wires the (decoupled) firing behavior and
    // delivery together and drives ammo/reload. Emits events (fired/reload/dry) and
    // knows nothing about animation/presentation.
    //
    // Phase 2f: passes the weapon's RESOLVED RPM (from its StatContainer) to the
    // behavior instead of the retired StatBlock.
    //
    // Fire rework: owns the shot-id counter, stamps it onto the behaviour's ShotInfo,
    // and picks a delivery per burst index so a burst can vary what it launches.
    //
    // INPUT POLICY lives here, not in WeaponAmmo. The ammo state machine stays
    // ungated so perks can drive it; this component decides what the PLAYER may do
    // with the weapon right now.
    public class WeaponFireController : MonoBehaviour
    {
        [Header("Weapon")]
        [SerializeField] private WeaponDamageSource damageSource;
        [SerializeField] private WeaponAmmo ammo;

        [Header("Scene refs injected into delivery")]
        [SerializeField] private WeaponHitResolver resolver;
        [SerializeField] private Transform muzzle;
        // projectilePrefab REMOVED - it lives on ProjectileSO now. A prefab here meant
        // every weapon using this controller fired the same projectile.

        [Header("Aim Assist")]
        [Tooltip("Layers holding enemy hitbox colliders.")]
        [SerializeField] private LayerMask magnetismMask;
        [Tooltip("Layers that block line of sight to a magnetism target.")]
        [SerializeField] private LayerMask lineOfSightMask = ~0;

        private PlayerAim playerAim;
        private PlayerInputRouter input;
        private WeaponRecoil recoil;
        private readonly Collider[] assistHits = new Collider[32];

        public event Action OnFired;
        public event Action OnReloadStarted;
        public event Action OnDryFire;

        private IFireBehavior behavior;
        private IDelivery delivery;                       // default for this mode
        private Dictionary<int, IDelivery> burstOverrides; // by burst index, -1 = final
        private WeaponSoundPlayback sounds;
        // One empty click per trigger pull
        private bool clicked;
        private bool triggerHeldLast;
        private float reloadBuffer;

        private const float ReloadBufferWindow = 0.2f;

        // PER-WEAPON shot counter. Monotonic for the life of this controller - it
        // deliberately survives BuildFireMode, because resetting it on an equip would
        // let a new shot reuse an id still held by an in-flight projectile or a live
        // DOT entry, which is the collision the id exists to prevent.
        //
        // Ids are unique per weapon, not globally. Perks are routed per weapon by the
        // event bus so that's normally invisible; a perk with a wider scope that
        // compares ids across weapons should key on (DamageSource, ShotId), both of
        // which are on the hit context.
        private int nextShotId = 1;

        // Perk events: ShotFired after each delivered shot, DryFire on an empty trigger pull
        private WeaponEventBus bus;
        private WeaponEventBus Bus => bus != null ? bus : (bus = GetComponentInParent<WeaponEventBus>());

        // Set by WeaponLoadout. False while stowed or mid-swap. The component keeps
        // running (its weapon can still be reloaded by a perk); it just stops taking
        // player input.
        public bool IsActive { get; set; } = true;

        // Firing specifically. False while sprinting and during the sprint-out
        // recovery, when IsActive is still true - the weapon is in your hands, it
        // just isn't on target yet.
        public bool CanFire { get; set; } = true;

        public WeaponDamageSource DamageSource => damageSource;
        public WeaponHitResolver Resolver => resolver;

        // Set by WeaponLoadout from the spawned gun model's GunModel. Called in the
        // loadout's Awake, before this component's Start builds the delivery, so the
        // delivery is built with it - no rebuild needed.
        public void SetMuzzle(Transform newMuzzle) => muzzle = newMuzzle;

        private void Awake()
        {
            playerAim = GetComponentInParent<PlayerAim>();
            input = PlayerInputRouter.For(this);
            recoil = WeaponRecoil.For(this);
            sounds = new WeaponSoundPlayback(damageSource != null ? damageSource.Weapon : null, ammo);
        }

        private void OnEnable()
        {
            if (ammo == null) return;
            ammo.ReloadStarted += sounds.ReloadStarted;
            ammo.ReloadCancelled += sounds.Stop;
            ammo.ShellInserted += sounds.ShellInserted;
            ammo.ShellsDone += sounds.ShellsDone;
        }

        private void Start()
        {
            BuildFireMode();
        }

        public void BuildFireMode()
        {
            var weapon = damageSource != null ? damageSource.Weapon : null;
            var archetype = weapon != null ? weapon.archetype : null;
            var mode = archetype != null ? archetype.primaryFire : null;

            if (mode == null || mode.behavior == null || mode.delivery == null)
            {
                Debug.LogError("[WeaponFireController] Missing fire mode / behavior / delivery.");
                return;
            }

            behavior = mode.behavior.CreateBehavior();
            behavior.FireRequested = HandleFireRequested;

            var buildCtx = new DeliveryBuildContext(resolver, muzzle);
            delivery = mode.delivery.CreateDelivery(buildCtx);

            // Build any per-burst-index deliveries once, here, rather than per shot.
            burstOverrides = null;
            if (mode.deliveryOverrides != null && mode.deliveryOverrides.Count > 0)
            {
                burstOverrides = new Dictionary<int, IDelivery>(mode.deliveryOverrides.Count);
                foreach (var o in mode.deliveryOverrides)
                {
                    if (o == null || o.delivery == null) continue;
                    var built = o.delivery.CreateDelivery(buildCtx);
                    if (built != null) burstOverrides[o.burstIndex] = built;
                }
            }
        }

        private void Update()
        {
            sounds.Tick();
            if (behavior == null) return;
            if (input == null) input = PlayerInputRouter.For(this);
            if (!TriggerHeld) clicked = false;

            // Reload intent is buffered BEFORE the gates, and deliberately so.
            // Pressing reload while sprinting cancels the sprint (WeaponLoadout), but
            // PlayerMovement recomputes IsSprinting in its own Update, so IsActive can
            // still be false on the frame the key goes down. wasPressedThisFrame is
            // true for exactly one frame - without a buffer that press is simply lost
            // and the player has to press reload twice to come out of a sprint.
            //
            // Buffering while stowed is harmless: IsActive gates the attempt and the
            // window expires in a fifth of a second.
            if (input != null && input.Player.Reload.WasPressedThisFrame())
                reloadBuffer = ReloadBufferWindow;

            if (reloadBuffer > 0f) reloadBuffer -= Time.deltaTime;

            // Sprinting or swapping cuts a burst; otherwise it would freeze and fire its rest later.
            if ((!IsActive || !CanFire) && behavior is BurstFireBehavior cut && cut.Bursting)
                cut.Cut(damageSource != null ? damageSource.ResolvedRPM : 0f);

            if (!IsActive) return;

            // A burst is committed once started - releasing the trigger doesn't cut it
            // short, so a reload can't interrupt one either. Without this the behaviour
            // freezes mid-burst at the IsReloading gate below and resumes afterwards,
            // firing its remaining shots seconds later. Narrow window, but reachable
            // and it reads as broken.
            bool midBurst = (behavior as BurstFireBehavior)?.Bursting ?? false;

            if (!midBurst && ammo != null && reloadBuffer > 0f)
            {
                if (ammo.BeginReload())
                {
                    reloadBuffer = 0f;
                    OnReloadStarted?.Invoke();
                }
            }

            if (!CanFire) return;

            // A reload is committed once started, so firing waits rather than
            // cancelling it. The input isn't lost: an auto weapon reads Held live and
            // fires the instant the reload completes. Semi-auto needs a fresh press,
            // because triggerHeldLast stops updating below this line - no banked shot
            // from a trigger you were already holding.
            //
            // EXCEPTION: a per-shell reload (shotgun) is interruptible. Pulling the
            // trigger asks WeaponAmmo to stop after the current shell; it then pays a
            // handling-driven ready time and the shot goes out once IsReloading clears.
            if (ammo != null && ammo.IsReloading)
            {
                if (ammo.IsShellReload && TriggerHeld)
                    ammo.RequestInterrupt();
                return;
            }

            bool held = TriggerHeld;
            bool pressed = held && !triggerHeldLast;

            // A gun left mid-reload finishes the reload first; holding the trigger through it doesn't bank a shot
            if (pressed && ammo != null && ammo.ReloadPending && ammo.BeginReload())
            {
                triggerHeldLast = held;
                OnReloadStarted?.Invoke();
                return;
            }
            bool released = !held && triggerHeldLast;
            triggerHeldLast = held;

            var trigger = new TriggerState(held, pressed, released);
            float rpm = damageSource != null ? damageSource.ResolvedRPM : 0f;
            behavior.Tick(Time.deltaTime, trigger, rpm);
        }

        private bool TriggerHeld => input != null && input.Player.Fire.IsPressed();

        private void HandleFireRequested(ShotInfo shot)
        {
            if (ammo != null && !ammo.TryConsume())
            {
                if (!clicked) sounds.Empty();
                clicked = true;
                OnDryFire?.Invoke();
                Bus?.Publish(WeaponEvent.ForWeapon(WeaponEventType.DryFire, damageSource));

                // A burst that runs dry stops rather than dry-firing its remainder:
                // two rounds left on a three-round burst gives two shots and one dry
                // click, not two shots and two clicks.
                (behavior as BurstFireBehavior)?.NotifyShotFailed();
                return;
            }

            // The behaviour doesn't know the id - the controller owns the counter, so
            // the behaviour stays a pure timing machine.
            Ray ray = Camera.main.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            float aimBlend = playerAim != null ? playerAim.Blend : 0f;

            // Origin and aim blend stamped for range falloff
            var stamped = new ShotInfo(nextShotId++, shot.BurstIndex, shot.BurstCount, shot.ChargeLevel)
                .WithOrigin(ray.origin, aimBlend);

            // Pellet patterns recentre on the bent direction
            Vector3 direction = ApplyMagnetism(ray, aimBlend);

            sounds.Shot(shot.BurstIndex);

            SelectDelivery(in stamped).Fire(ray.origin, direction, damageSource, in stamped);

            // After delivery, so a next-shot buff applies to this shot before its charge is spent
            Bus?.Publish(WeaponEvent.ForWeapon(WeaponEventType.ShotFired, damageSource));

            // Kick after the shot, so the first round lands where you aimed
            if (recoil != null) recoil.Kick(damageSource, aimBlend);

            OnFired?.Invoke();
        }

        // Bends a near-miss toward the hitbox point closest to the ray
        private Vector3 ApplyMagnetism(Ray ray, float aimBlend)
        {
            if (damageSource == null || magnetismMask.value == 0) return ray.direction;

            float angle = damageSource.AssistAngle(aimBlend);
            float maxDist = damageSource.AssistMaxDistance(aimBlend);
            if (angle <= 0f || maxDist <= 0f) return ray.direction;

            // Direct hit already: no assist
            int losMask = PhysicsLayers.ShotMask(lineOfSightMask);
            if (Physics.Raycast(ray, out var direct, maxDist, losMask, QueryTriggerInteraction.Ignore)
                && direct.collider.GetComponentInParent<EnemyHitbox>() != null)
                return ray.direction;

            float tan = Mathf.Tan(angle * Mathf.Deg2Rad);
            Vector3 end = ray.origin + ray.direction * maxDist;
            int count = Physics.OverlapCapsuleNonAlloc(ray.origin, end, maxDist * tan,
                assistHits, magnetismMask, QueryTriggerInteraction.Ignore);

            var owner = damageSource.Attacker as Component;
            float bestAngle = angle;
            Vector3 best = ray.direction;

            for (int i = 0; i < count; i++)
            {
                var col = assistHits[i];
                var hitbox = col.GetComponentInParent<EnemyHitbox>();
                if (hitbox == null) continue;
                if (owner != null && col.transform.IsChildOf(owner.transform)) continue;

                // Point on the hitbox nearest the ray
                Vector3 c = col.bounds.center;
                float along = Mathf.Clamp(Vector3.Dot(c - ray.origin, ray.direction), 0f, maxDist);
                Vector3 p = col.ClosestPoint(ray.origin + ray.direction * along);
                p = Vector3.MoveTowards(p, c, 0.02f);   // aim just inside the surface

                Vector3 to = p - ray.origin;
                float dist = to.magnitude;
                if (dist <= 0.01f || dist > maxDist) continue;

                float a = Vector3.Angle(ray.direction, to);
                if (a >= bestAngle) continue;

                // Line of sight: first thing hit must be this target
                if (Physics.Raycast(ray.origin, to / dist, out var los, dist + 0.1f, losMask, QueryTriggerInteraction.Ignore))
                {
                    var losBox = los.collider.GetComponentInParent<EnemyHitbox>();
                    if (losBox == null || losBox.combatant != hitbox.combatant) continue;
                }

                bestAngle = a;
                best = to / dist;
            }

            return best;
        }

        // Exact index first, then -1 meaning "the final shot" - so an override stays
        // correct if the burst count changes.
        private IDelivery SelectDelivery(in ShotInfo shot)
        {
            if (burstOverrides == null) return delivery;

            if (burstOverrides.TryGetValue(shot.BurstIndex, out var exact)) return exact;
            if (shot.IsFinalInBurst && burstOverrides.TryGetValue(-1, out var final)) return final;

            return delivery;
        }

        // Called by WeaponLoadout as the weapon comes up
        public void PlayDrawSound() => sounds.Draw();

        // Called by WeaponAnimator when the first draw of a run lets go of the handle
        public void PlayReadySound() => sounds.Ready();

        private void OnDisable()
        {
            if (ammo != null)
            {
                ammo.ReloadStarted -= sounds.ReloadStarted;
                ammo.ReloadCancelled -= sounds.Stop;
                ammo.ShellInserted -= sounds.ShellInserted;
                ammo.ShellsDone -= sounds.ShellsDone;
            }
            sounds.Stop();
            behavior?.Reset();
        }
    }
}