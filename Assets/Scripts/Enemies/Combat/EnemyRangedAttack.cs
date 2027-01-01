using System;
using System.Collections.Generic;
using UnityEngine;
using Combat.AI;
using Combat.Core;
using Combat.Delivery;
using Combat.Effects;
using Combat.Sources;
using Combat.Stats;
using Combat.Spawning;
using Combat.Weapons;

namespace Combat.Enemies
{
    // Bursts at the believed target position through a DeliverySO; aim settles over time on target, raising the weapon is the wind-up.
    public class EnemyRangedAttack : MonoBehaviour, IDamageSource, IRangeFalloffSource, IPoolable, IRoundSource
    {
        public enum Phase { Lowered, Raising, Ready, Bursting, Reloading }

        [Header("References")]
        [SerializeField] private CombatantStats combatantStats;
        [SerializeField] private WeaponHitResolver resolver;
        [SerializeField] private Animator animator;
        [SerializeField] private EnemyRangedStatKeys statKeys;
        [Tooltip("Hitscan or projectile. Projectile deliveries spawn straight from the pool so ranged_projectile_speed applies.")]
        [SerializeField] private DeliverySO delivery;
        [Tooltip("Shot origin when there is no EnemyWeaponModel; with one, the gun's own muzzle is used.")]
        [SerializeField] private Transform muzzle;
        [Tooltip("Override. Empty = the element of the gun on EnemyWeaponModel.")]
        [SerializeField] private DamageTypeSO damageType;

        [Header("Base Stats (pushed as stat bases at Start)")]
        [SerializeField] private float baseDamage = 10f;
        [SerializeField] private float baseFireRate = 420f;
        [SerializeField] private float baseBurstSize = 3f;
        [SerializeField] private float baseBurstSeparation = 1.4f;
        [SerializeField] private float baseAimError = 6f;
        [SerializeField] private float baseAimErrorMin = 1.5f;
        [SerializeField] private float baseAimSettleTime = 3f;
        [SerializeField] private float baseBurstSpread = 1.2f;
        [SerializeField] private float baseTargetDelay = 0.15f;
        [SerializeField] private float baseTracking = 0.5f;
        [SerializeField] private float baseLeading = 0.6f;
        [SerializeField] private float baseProjectileSpeed = 1f;
        [SerializeField] private float baseMaxRange = 30f;
        [Tooltip("Share of its damage left at the edge of its sight. Full damage within its best range, dropping off from there.")]
        [Range(0f, 1f)] [SerializeField] private float farDamage = 0.5f;
        [SerializeField] private float baseMagazine = 24f;
        [SerializeField] private float baseReloadTime = 2.2f;
        [SerializeField] private float baseWindup = 0.35f;

        [Header("Aim")]
        [Tooltip("Height on the target the aim point sits at (m).")]
        [SerializeField] private float targetAimHeight = 1.2f;
        [Tooltip("Max angle between facing and the target before a burst may start (deg).")]
        [SerializeField] private float maxStartAngle = 25f;
        [Tooltip("Seconds hidden or with the gun down before the aim starts to slip.")]
        [SerializeField] private float settleLossTime = 0.5f;
        [Tooltip("How fast the aim slips then: 0.25 = a second of settling lost every four seconds.")]
        [SerializeField, Min(0f)] private float settleLossRate = 0.25f;
        [Tooltip("How fast it slips when the target broke the line of sight, not the enemy ducking into cover: 2 = two seconds of settling lost every second.")]
        [SerializeField, Min(0f)] private float hiddenSettleLossRate = 2f;

        [Header("Animator")]
        [SerializeField] private string aimingBool = "Aiming";
        [SerializeField] private string fireTrigger = "Fire";
        [SerializeField] private string reloadTrigger = "Reload";
        [SerializeField] private string reloadSpeedFloat = "ReloadSpeed";
        [Tooltip("Length of the reload clip at speed 1; the reload state is sped up to fit ranged_reload_time.")]
        [SerializeField] private float reloadClipLength = 2.2f;

        [Header("Debug")]
        [SerializeField] private bool logShots = false;

        // Staggered: the burst was cut (EnemyHitReaction)
        public event Action Flinched;

        // Each shot leaving the muzzle (presentation kick)
        public event Action Fired;

        public Phase CurrentPhase { get; private set; }
        public bool Engaged { get; private set; }
        public bool IsReloading => CurrentPhase == Phase.Reloading;
        public int Rounds { get; private set; }
        public int MagazineSize => Mathf.RoundToInt(Stat(statKeys != null ? statKeys.magazine : null, baseMagazine));
        public bool NeedsReload => MagazineSize > 0 && Rounds <= 0 && !IsReloading;
        public float MaxRange => Stat(statKeys != null ? statKeys.maxRange : null, baseMaxRange);
        public float AimCone { get; private set; }
        public float SettleProgress => Mathf.Clamp01(settle / Mathf.Max(0.01f, AimSettleTime));
        public Vector3 LastAimPoint { get; private set; }
        // The current burst started without sight of the target
        public bool Suppressing => CurrentPhase == Phase.Bursting && suppressingBurst;
        public Transform Muzzle => muzzle;
        // Another enemy stands in front of the gun
        public bool LineBlocked => blockedSince >= 0f && Time.time - blockedCheck < 0.2f;
        // Ready to fire, but enough others are shooting
        public bool WaitingForTurn => Time.time - turnDenied < 0.1f;
        // Mid-stagger: the weapon is off the aim line
        public bool Staggered => Time.time < staggeredUntil;

        private float FireRate => Mathf.Max(1f, Stat(statKeys != null ? statKeys.fireRate : null, baseFireRate));
        private int BurstSize => Mathf.Max(1, Mathf.RoundToInt(Stat(statKeys != null ? statKeys.burstSize : null, baseBurstSize)));
        private float BurstSeparation => Mathf.Max(0f, Stat(statKeys != null ? statKeys.burstSeparation : null, baseBurstSeparation));
        private float AimError => Mathf.Max(0f, Stat(statKeys != null ? statKeys.aimError : null, baseAimError));
        private float AimErrorMin => Mathf.Max(0f, Stat(statKeys != null ? statKeys.aimErrorMin : null, baseAimErrorMin));
        private float AimSettleTime => Mathf.Max(0f, Stat(statKeys != null ? statKeys.aimSettleTime : null, baseAimSettleTime));
        private float BurstSpread => Mathf.Max(0f, Stat(statKeys != null ? statKeys.burstSpread : null, baseBurstSpread));
        private float TargetDelay => Mathf.Max(0f, Stat(statKeys != null ? statKeys.targetDelay : null, baseTargetDelay));
        private float Tracking => Mathf.Clamp01(Stat(statKeys != null ? statKeys.tracking : null, baseTracking));
        private float Leading => Mathf.Clamp01(Stat(statKeys != null ? statKeys.leading : null, baseLeading));
        private float ProjectileSpeedScale => Mathf.Max(0.05f, Stat(statKeys != null ? statKeys.projectileSpeed : null, baseProjectileSpeed));
        private float ReloadTime => Mathf.Max(0.05f, Stat(statKeys != null ? statKeys.reloadTime : null, baseReloadTime));
        private float Windup => Mathf.Max(0f, Stat(statKeys != null ? statKeys.windup : null, baseWindup));

        // Hitscan or projectile, for the loading screen's warm-up
        public DeliverySO Delivery => delivery;

        private EnemyPerception perception;
        private EnemyBrain brain;
        private EnemyMover mover;
        private EnemyDefinitionApplier definition;
        private EnemyBehaviourProfileSO profile;
        private IDelivery hitscanDelivery;
        private ProjectileDeliverySO projectileDelivery;
        private readonly List<IHitEffect> effects = new List<IHitEffect>(2);

        private float settle;
        private float lastSettled = float.NegativeInfinity;
        private float lastVisibleTime = float.NegativeInfinity;
        private bool wasVisible;
        // The target hid from us, until we see it again
        private const float HidCheckInterval = 0.25f;
        private bool targetHid;
        private float nextHidCheck;
        // Seeing it again after that: the first burst doesn't wait to be aimed
        private bool looseBurst;
        private float targetDelayUntil;
        private float raisedAt;
        private float cooldownUntil;
        private float holdFireUntil;
        private float staggeredUntil;
        private float jolt;
        // Waits this long for an ally to clear the line, then fires past it (s)
        private const float AllyWait = 1f;
        private float blockedSince = -1f;
        private float blockedCheck;
        private float turnDenied = float.NegativeInfinity;
        private float joltSettle = 0.4f;
        private float reloadUntil;
        private float nextShotAt;
        private int shotsLeft;
        private int burstIndex;
        private int burstCount;
        private int shotId;
        private Vector3 burstAim;
        private bool aiming;
        private bool suppressingBurst;

        private int aimingHash, fireHash, reloadHash, reloadSpeedHash;
        private bool hasAiming, hasFire, hasReload, hasReloadSpeed;

        // ---- IDamageSource ----
        public List<IHitEffect> GetEffects() => effects;
        public int Faction => combatantStats != null ? combatantStats.Faction : 0;
        public DamageTypeSO BaseDamageType => damageType != null ? damageType : weapon != null ? weapon.baseDamageType : null;

        // The held gun: its round in flight, and its element unless overridden
        private WeaponSO weapon;
        public RoundSO Round => weapon == null ? null
            : weapon.roundOverride != null ? weapon.roundOverride
            : weapon.archetype != null ? weapon.archetype.round : null;
        public int MaxChainDepth => 0;
        public float ChainFalloff => 1f;
        public float ChainGrowth => 1f;
        public HitDedupMode DedupMode => HitDedupMode.PerShot;
        public ICombatant Attacker => combatantStats;
        public StatContainer SourceStats => combatantStats != null ? combatantStats.Container : null;

        private void Awake()
        {
            if (combatantStats == null) combatantStats = GetComponent<CombatantStats>();
            if (resolver == null) resolver = GetComponentInChildren<WeaponHitResolver>();
            if (animator == null) animator = GetComponentInChildren<Animator>();
            perception = GetComponent<EnemyPerception>();
            brain = GetComponent<EnemyBrain>();
            mover = GetComponent<EnemyMover>();
            definition = GetComponent<EnemyDefinitionApplier>();
            var weaponModel = GetComponentInChildren<EnemyWeaponModel>();
            if (weaponModel != null && weaponModel.EnsureModel() != null && weaponModel.Muzzle != null) muzzle = weaponModel.Muzzle;
            weapon = weaponModel != null ? weaponModel.Weapon : null;
            CacheAnimatorParams();
            BuildDelivery();
            BuildEffects();
        }

        private void Start()
        {
            PushBases();
            Rounds = MagazineSize;
        }

        private void OnDisable() => Disengage();

        public void OnSpawn()
        {
            Engaged = false;
            CurrentPhase = Phase.Lowered;
            Rounds = MagazineSize;
            settle = 0f;
            lastSettled = float.NegativeInfinity;
            wasVisible = targetHid = looseBurst = false;
            nextHidCheck = 0f;
            lastVisibleTime = float.NegativeInfinity;
            targetDelayUntil = cooldownUntil = holdFireUntil = staggeredUntil = reloadUntil = nextShotAt = 0f;
            jolt = 0f;
            blockedSince = -1f;
            turnDenied = float.NegativeInfinity;
            shotsLeft = 0;
            SetAiming(false);
        }

        public void OnDespawn() => Disengage();

        // Behaviour tuning (aim growth, jitter, lowering) comes from the profile.
        public void ApplyProfile(EnemyBehaviourProfileSO p) => profile = p;

        // ---- API for actions ----

        // Allowed to raise the weapon and fire at the target until Disengage.
        public void Engage() => Engaged = true;

        public void Disengage()
        {
            Engaged = false;
            if (CurrentPhase == Phase.Bursting) EndBurst();
        }

        public bool StartReload()
        {
            if (IsReloading || Crossing || MagazineSize <= 0) return false;
            if (CurrentPhase == Phase.Bursting) EndBurst();
            CurrentPhase = Phase.Reloading;
            reloadUntil = Time.time + ReloadTime;
            if (animator != null)
            {
                if (hasReloadSpeed) animator.SetFloat(reloadSpeedHash, reloadClipLength / ReloadTime);
                if (hasReload) animator.SetTrigger(reloadHash);
            }
            return true;
        }

        // Shaken: stops mid-burst and the aim starts over
        public void BreakOff()
        {
            if (CurrentPhase == Phase.Bursting) EndBurst();
            ResetAim();
        }

        // Dodged or staggered: accuracy starts over
        public void ResetAim() => settle = 0f;

        // ---- frame ----

        // Climbing, dropping or walking a link: the gun is down or on the back
        private bool Crossing => mover != null && mover.Traversing;

        private void Update()
        {
            if (combatantStats != null && combatantStats.IsDying) { Disengage(); SetAiming(false); return; }

            if (Crossing) { LowerForCrossing(); return; }

            float now = Time.time;
            bool visible = perception != null && perception.HasTarget && perception.TargetVisible;
            UpdateSight(visible, now);
            UpdateCone(visible, now);

            if (CurrentPhase == Phase.Reloading)
            {
                if (now >= reloadUntil) { Rounds = MagazineSize; CurrentPhase = aiming ? Phase.Ready : Phase.Lowered; }
                return;
            }

            float lowerAfter = (profile != null ? profile.lowerAfter : 2.5f) * SuppressScale;
            bool wantAim = Engaged && perception != null && perception.HasTarget && (now - lastVisibleTime <= lowerAfter || perception.Watching);
            SetAiming(wantAim);
            if (!aiming) { if (CurrentPhase == Phase.Bursting) EndBurst(); CurrentPhase = Phase.Lowered; return; }

            if (CurrentPhase == Phase.Bursting) { TickBurst(now, visible); return; }

            CurrentPhase = now - raisedAt < Windup ? Phase.Raising : Phase.Ready;
            if (CurrentPhase == Phase.Ready && CanStartBurst(now, visible)) StartBurst(now);
        }

        // No shooting or reloading on the way; a cut-short reload starts again afterwards, and so does the aim
        private void LowerForCrossing()
        {
            SetAiming(false);
            if (CurrentPhase == Phase.Bursting) EndBurst();
            CurrentPhase = Phase.Lowered;
            settle = 0f;
            wasVisible = false;
        }

        private void UpdateSight(bool visible, float now)
        {
            if (visible)
            {
                // Fresh sight after a gap: reaction delay before the first shot
                if (!wasVisible && now - lastVisibleTime > settleLossTime) targetDelayUntil = now + TargetDelay;
                lastVisibleTime = now;
                looseBurst |= targetHid;
                targetHid = false;
            }
            // Settles on the target; ducking back between peeks only loses a little, a target that hides resets it
            if (visible && Engaged)
            {
                settle = Mathf.Min(settle + Time.deltaTime, AimSettleTime);
                lastSettled = now;
            }
            else if (now - lastSettled > settleLossTime)
            {
                if (!visible && !targetHid && now >= nextHidCheck)
                {
                    nextHidCheck = now + HidCheckInterval;
                    targetHid = brain == null || !(brain.Approaching || brain.CoverSeesTarget);
                }
                settle = Mathf.Max(0f, settle - (targetHid ? hiddenSettleLossRate : settleLossRate) * Time.deltaTime);
            }
            wasVisible = visible;
        }

        // Settled cone plus growth from target speed
        private void UpdateCone(bool visible, float now)
        {
            float t = SettleProgress;
            jolt *= Mathf.Exp(-Time.deltaTime / Mathf.Max(0.01f, joltSettle));
            float cone = Mathf.Lerp(AimError, AimErrorMin, t) * (profile != null ? Mathf.Lerp(1f, profile.farAimScale, FarShare) : 1f) + jolt;
            if (visible && profile != null) cone += perception.TargetVelocity.magnitude * profile.aimErrorPerTargetSpeed;
            else if (CanSuppress(now)) cone += profile.suppressSpread;
            AimCone = cone;
        }

        // Out of sight but lost only moments ago: bursts at the last known position are allowed
        private bool CanSuppress(float now)
        {
            if (profile == null || !profile.suppress || perception == null || !perception.HasTarget) return false;
            return now - lastVisibleTime <= Mathf.Min(profile.suppressTime, profile.lowerAfter) * SuppressScale;
        }

        // 0 up close, 1 far away
        private float FarShare => profile == null || perception == null ? 0f
            : Mathf.InverseLerp(profile.closeFireRange, Mathf.Max(profile.closeFireRange + 1f, profile.farFireRange), Flat(perception.BelievedPosition - transform.position).magnitude);

        // An ally in front of the gun: hold fire a moment, long enough for one of the two to move
        private bool WaitForLine(float now)
        {
            blockedCheck = now;
            bool blocked;
            using (AIProfiling.LineOfFire.Auto())
                blocked = PositionScorer.AllyInLine(MuzzlePosition, perception.AimSpot + Vector3.up * AITargets.OnBody(targetAimHeight), transform);
            if (!blocked)
            {
                blockedSince = -1f;
                return false;
            }
            if (blockedSince < 0f) blockedSince = now;
            return now - blockedSince < AllyWait;
        }

        private float SuppressScale => brain != null ? brain.SuppressScale : 1f;

        private bool CanStartBurst(float now, bool visible)
        {
            if ((!visible && !CanSuppress(now)) || NeedsReload) return false;
            if (brain != null && brain.StaysDown) return false;
            if (now < targetDelayUntil || now < cooldownUntil || now < holdFireUntil) return false;
            // Far shots are aimed first, except the first burst at a target it just saw
            if (visible && profile != null && !looseBurst && (brain == null || !brain.Opening) && SettleProgress < profile.farSettle * FarShare) return false;

            Vector3 to = perception.AimSpot - transform.position;
            to.y = 0f;
            if (to.magnitude > (brain != null ? brain.GunReach : MaxRange)) return false;
            if (Vector3.Angle(Flat(transform.forward), to) > maxStartAngle) return false;
            if (WaitForLine(now)) return false;
            if (brain == null || brain.HasRangedToken || brain.AcquireRangedToken()) return true;
            turnDenied = now;
            return false;
        }

        private void StartBurst(float now)
        {
            CurrentPhase = Phase.Bursting;
            looseBurst = false;
            burstCount = profile == null ? BurstSize
                : Mathf.Max(1, Mathf.RoundToInt(BurstSize * Mathf.Lerp(profile.closeBurstScale, profile.farBurstScale, FarShare)));
            if (MagazineSize > 0) burstCount = Mathf.Min(burstCount, Rounds);
            shotsLeft = burstCount;
            burstIndex = 0;
            burstAim = PredictAimPoint();
            nextShotAt = now;
            suppressingBurst = !perception.TargetVisible;
            if (suppressingBurst && brain != null) brain.Raise(EnemyDecision.Suppressing);
        }

        private void TickBurst(float now, bool visible)
        {
            if (!visible && !CanSuppress(now)) { EndBurst(); return; }
            while (shotsLeft > 0 && now >= nextShotAt)
            {
                Fire();
                shotsLeft--;
                burstIndex++;
                nextShotAt += 60f / FireRate;
                if (MagazineSize > 0 && Rounds <= 0) shotsLeft = 0;
            }
            if (shotsLeft <= 0) EndBurst();
        }

        private void EndBurst()
        {
            shotsLeft = 0;
            CurrentPhase = aiming ? Phase.Ready : Phase.Lowered;
            // The turn is over with the burst, so others get to shoot during the pause
            if (brain != null) brain.ReleaseRangedToken();
            float jitter = profile != null ? profile.burstSeparationJitter : 0f;
            float pause = profile != null ? Mathf.Lerp(profile.closePauseScale, 1f, FarShare) : 1f;
            if (brain != null) pause *= brain.BurstPauseScale;
            float sep = BurstSeparation * pause * (1f + (jitter > 0f ? UnityEngine.Random.Range(-jitter, jitter) : 0f));
            cooldownUntil = Mathf.Max(cooldownUntil, Time.time + sep);
        }

        // ---- shooting ----

        // Believed position at chest height, led by the target's speed for projectiles
        private Vector3 PredictAimPoint()
        {
            Vector3 p = perception.AimSpot + Vector3.up * AITargets.OnBody(targetAimHeight);
            float speed = ProjectileSpeed();
            if (speed > 0f && perception.TargetVisible)
            {
                float t = Vector3.Distance(MuzzlePosition, p) / speed;
                p += perception.TargetVelocity * t * Leading;
            }
            return p;
        }

        private void Fire()
        {
            // Follow the target through the burst by the tracking fraction
            burstAim = Vector3.Lerp(burstAim, PredictAimPoint(), Tracking);
            LastAimPoint = burstAim;

            Vector3 origin = MuzzlePosition;
            Vector3 dir = burstAim - origin;
            if (dir.sqrMagnitude < 0.0001f) dir = transform.forward;
            dir = Scatter(dir.normalized, AimCone);
            if (burstIndex > 0) dir = Scatter(dir, BurstSpread);

            var shot = new ShotInfo(++shotId, burstIndex, burstCount).WithOrigin(origin, 1f);
            if (projectileDelivery != null) FireProjectile(origin, dir, shot);
            else if (hitscanDelivery != null) hitscanDelivery.Fire(origin, dir, this, shot);

            if (MagazineSize > 0) Rounds--;
            if (animator != null && hasFire) animator.SetTrigger(fireHash);
            Fired?.Invoke();
            if (logShots) Debug.Log($"[EnemyRangedAttack] {name} shot {burstIndex + 1}/{burstCount} cone {AimCone:F1}", this);
        }

        public float FalloffMultiplier(float distance, float aimBlend)
        {
            float best = MaxRange;
            float far = Mathf.Max(best + 1f, perception != null ? perception.SightRange : best);
            return Mathf.Lerp(1f, farDamage, Mathf.InverseLerp(best, far, distance));
        }

        private void FireProjectile(Vector3 origin, Vector3 dir, in ShotInfo shot)
        {
            var so = projectileDelivery.projectile;
            var projectile = ProjectilePool.Instance.Get(so.prefab, origin, Quaternion.LookRotation(dir));
            if (projectile == null) return;
            var config = so.config.Clone();
            config.speed *= ProjectileSpeedScale;
            projectile.Init(resolver, this, combatantStats, effects, Faction, BaseDamageType, 0, 1f, 1f,
                            HitDedupMode.PerShot, config, dir, shot);
        }

        // Uniform direction within a cone of this many degrees (full angle)
        private static Vector3 Scatter(Vector3 dir, float coneDegrees)
        {
            if (coneDegrees <= 0f) return dir;
            float half = coneDegrees * 0.5f * Mathf.Deg2Rad;
            Vector2 r = UnityEngine.Random.insideUnitCircle * Mathf.Tan(half);
            Vector3 right = Vector3.Cross(Vector3.up, dir);
            if (right.sqrMagnitude < 0.0001f) right = Vector3.right;
            right.Normalize();
            Vector3 up = Vector3.Cross(dir, right);
            return (dir + right * r.x + up * r.y).normalized;
        }

        private float ProjectileSpeed()
        {
            if (projectileDelivery == null || projectileDelivery.projectile == null) return 0f;
            return projectileDelivery.projectile.config.speed * ProjectileSpeedScale;
        }

        private Vector3 MuzzlePosition => muzzle != null ? muzzle.position : transform.position + Vector3.up * 1.4f;

        // ---- hit reactions ----

        // Hit: aim cone grows by degrees (up to max), settling back over settle seconds
        public void Jolt(float degrees, float max, float settle)
        {
            jolt = Mathf.Min(jolt + degrees, Mathf.Max(jolt, max));
            joltSettle = settle;
        }

        // Stagger: cut the burst, hold fire, start the aim over; optionally drop a reload
        public void Interrupt(float staggerTime, float holdFire, bool cancelReload)
        {
            float now = Time.time;
            if (CurrentPhase == Phase.Bursting) EndBurst();
            if (cancelReload && IsReloading) CurrentPhase = aiming ? Phase.Ready : Phase.Lowered;
            staggeredUntil = Mathf.Max(staggeredUntil, now + staggerTime);
            holdFireUntil = Mathf.Max(holdFireUntil, now + holdFire);
            ResetAim();
            Flinched?.Invoke();
        }

        // ---- setup ----

        private void SetAiming(bool on)
        {
            if (on && !aiming) raisedAt = Time.time;
            aiming = on;
            if (animator != null && hasAiming && animator.isActiveAndEnabled) animator.SetBool(aimingHash, on);
        }

        private void BuildDelivery()
        {
            projectileDelivery = delivery as ProjectileDeliverySO;
            if (projectileDelivery != null && (projectileDelivery.projectile == null || projectileDelivery.projectile.prefab == null))
                projectileDelivery = null;
            if (projectileDelivery == null && delivery != null)
                hitscanDelivery = delivery.CreateDelivery(new DeliveryBuildContext(resolver, muzzle));
        }

        private void BuildEffects()
        {
            effects.Clear();
            var stat = statKeys != null ? statKeys.damage : null;
            effects.Add(stat != null
                ? new DamageHitEffect(new DamageSpec(stat, StatScope.Source, 1f, BaseDamageType, false))
                : new DamageHitEffect(new DamageSpec(baseDamage, BaseDamageType, false)));
        }

        private void CacheAnimatorParams()
        {
            aimingHash = Animator.StringToHash(aimingBool);
            fireHash = Animator.StringToHash(fireTrigger);
            reloadHash = Animator.StringToHash(reloadTrigger);
            reloadSpeedHash = Animator.StringToHash(reloadSpeedFloat);
            if (animator == null || animator.runtimeAnimatorController == null) return;
            foreach (var p in animator.parameters)
            {
                if (p.nameHash == aimingHash) hasAiming = true;
                else if (p.nameHash == fireHash) hasFire = true;
                else if (p.nameHash == reloadHash) hasReload = true;
                else if (p.nameHash == reloadSpeedHash) hasReloadSpeed = true;
            }
        }

        // Problems the debug markers list
        public void CollectIssues(List<string> issues)
        {
            if (delivery == null) issues.Add("Ranged: no delivery");
            else if (delivery is ProjectileDeliverySO pd && (pd.projectile == null || pd.projectile.prefab == null))
                issues.Add("Ranged: projectile delivery has no projectile prefab");
            var weaponModel = GetComponentInChildren<EnemyWeaponModel>();
            if (weaponModel != null) weaponModel.CollectIssues(issues);
            if (muzzle == null && (weaponModel == null || !weaponModel.HasMuzzle)) issues.Add("Ranged: no muzzle");
            if (statKeys == null) issues.Add("Ranged: no stat keys (using base values)");
            if (GetComponentInChildren<WeaponHitResolver>() == null) issues.Add("Ranged: no WeaponHitResolver");
            var anim = animator != null ? animator : GetComponentInChildren<Animator>();
            if (anim == null || anim.runtimeAnimatorController == null) { issues.Add("Ranged: no animator controller"); return; }
            if (!Application.isPlaying) return;
            if (HasParam(anim, "AimBlend")) return;   // procedural upper body (TP body controller): no fire/reload clips
            if (!hasAiming) issues.Add($"Animator: no '{aimingBool}' bool");
            if (!hasFire) issues.Add($"Animator: no '{fireTrigger}' trigger");
            if (!hasReload) issues.Add($"Animator: no '{reloadTrigger}' trigger");
        }

        private static bool HasParam(Animator anim, string name)
        {
            foreach (var p in anim.parameters) if (p.name == name) return true;
            return false;
        }

        private void PushBases()
        {
            var c = combatantStats != null ? combatantStats.Container : null;
            if (c == null || statKeys == null) return;
            PushBase(c, statKeys.damage, baseDamage);
            PushBase(c, statKeys.fireRate, baseFireRate);
            PushBase(c, statKeys.burstSize, baseBurstSize);
            PushBase(c, statKeys.burstSeparation, baseBurstSeparation);
            PushBase(c, statKeys.aimError, baseAimError);
            PushBase(c, statKeys.aimErrorMin, baseAimErrorMin);
            PushBase(c, statKeys.aimSettleTime, baseAimSettleTime);
            PushBase(c, statKeys.burstSpread, baseBurstSpread);
            PushBase(c, statKeys.targetDelay, baseTargetDelay);
            PushBase(c, statKeys.tracking, baseTracking);
            PushBase(c, statKeys.leading, baseLeading);
            PushBase(c, statKeys.projectileSpeed, baseProjectileSpeed);
            PushBase(c, statKeys.maxRange, baseMaxRange);
            PushBase(c, statKeys.magazine, baseMagazine);
            PushBase(c, statKeys.reloadTime, baseReloadTime);
            PushBase(c, statKeys.windup, baseWindup);
        }

        // Skips stats the enemy definition owns.
        private void PushBase(StatContainer c, StatDefinitionSO def, float value)
        {
            if (def == null) return;
            if (definition != null && definition.DefinesBase(def)) return;
            c.SetBase(def, value);
        }

        private float Stat(StatDefinitionSO def, float fallback)
        {
            var c = combatantStats != null ? combatantStats.Container : null;
            if (c == null || def == null) return fallback;
            return c.Resolve(def);
        }

        private static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }

#if UNITY_EDITOR
        private void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(1f, 0.6f, 0.1f, 0.4f);
            Gizmos.DrawWireSphere(transform.position, Application.isPlaying ? MaxRange : baseMaxRange);
            if (muzzle != null) { Gizmos.color = Color.yellow; Gizmos.DrawSphere(muzzle.position, 0.04f); }
        }
#endif
    }
}
