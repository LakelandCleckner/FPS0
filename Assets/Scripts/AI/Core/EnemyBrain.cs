using System;
using System.Collections.Generic;
using CrashKonijn.Agent.Runtime;
using CrashKonijn.Goap.Runtime;
using UnityEngine;
using UnityEngine.AI;
using Combat.AI.Goap;
using Combat.Enemies;
using Combat.Loading;
using Combat.Spawning;

namespace Combat.AI
{
    public enum DefensiveBand { Aggressive, Normal, Defensive }

    // Decisions an enemy announces (barks, debug, later squads listen to these).
    public enum EnemyDecision { Spotted, LostTarget, Engaging, Repositioning, Advancing, Reloading, Flinched, Outranged, TakingCover, Peeking, Suppressing, Dodging, LeaderLost, Pushing, Shaken }

    // Binds the GOAP agent type for this enemy's behaviour profile and asks for every goal at once;
    // the planner picks the cheapest one it can reach. Re-plans the moment perception, the shield,
    // the range band or the defensiveness band flips. Owns tokens, defensiveness and the firing point.
    [DefaultExecutionOrder(-50)]
    [RequireComponent(typeof(AgentBehaviour))]
    [RequireComponent(typeof(GoapActionProvider))]
    [RequireComponent(typeof(EnemyPerception))]
    [RequireComponent(typeof(EnemyMover))]
    public class EnemyBrain : MonoBehaviour, IPoolable
    {
        public struct DecisionRecord
        {
            public EnemyDecision Decision;
            public float Time;
        }

        [Tooltip("Used when the enemy definition sets no profile. Empty = plain melee.")]
        [SerializeField] private EnemyBehaviourProfileSO defaultProfile;

        [Header("Debug")]
        [SerializeField] private bool logState = false;

        private const float CoverRecheck = 1f;
        private const int RecentSize = 4;

        // Every enabled brain, for spacing and the debug overlay.
        public static readonly List<EnemyBrain> Active = new List<EnemyBrain>();

        // Any brain's decision, for listeners that don't hold a reference (overlay, barks).
        public static event Action<EnemyBrain, EnemyDecision> AnyDecided;
        // Any enemy died (encounters count their waves down with it)
        public static event Action<EnemyBrain> Killed;

        // The debug overlay turns this on to keep scored candidates.
        public static bool RecordPoints;

        private GoapActionProvider provider;
        private AgentBehaviour agent;
        private EnemyPerception perception;
        private EnemyDefinitionApplier definition;
        private CombatantHealth health;
        private EnemyRangedAttack ranged;
        private EnemyMeleeAttack melee;
        private bool bound;
        private bool started;

        private bool hasCover;
        private Vector3 coverPoint;
        private float nextCoverCheck;

        private EnemyMover mover;
        private float nextDodge;
        private const float DodgeMaxTime = 0.8f;
        private static readonly float[] DodgeScales = { 1f, 0.6f };

        private bool hadTarget;
        private float lastHealth = -1f;
        private bool insideMinRange;
        private DefensiveBand bandAtEval;

        private bool hasFiringPoint;
        private bool firingPointValid;
        private Vector3 firingPoint;
        private float nextFiringCheck;
        private float holdUntil = -1f;   // < 0: not yet settled at the current point
        private const float BandSlack = 0.05f;

        // Combat cover (ranged): where to hide and where to peek from
        public const float CoverTolerance = 0.6f;
        public const float CoverArea = 2.5f;
        private const float NoCoverRetry = 2f;
        private bool hasCombatCover;
        private CoverSpot combatCover;
        private float nextCombatCoverCheck;
        private float coverHoldUntil = -1f;   // < 0: not yet settled at the current cover

        // Stopping for the first clear shot, and backing up from a close target
        private const float ClearShotTime = 0.15f;
        private const float ClearShotReset = 1.5f;   // out of sight this long: stop again at the next clear shot
        private const float OpeningTime = 3f;        // longest it stands in the open for its first burst (s)
        private const float MaxCloseIn = 3f;         // with a clear shot, a new spot is at most this much closer (m)
        private const float MaxCloseInCover = 6f;    // same, for cover
        private const float ShortWalk = 3f;          // a spot this near is worth walking to with a clear shot (m)
        private const float NewPointReach = 0.9f;    // of the gun's range, so a fresh point isn't lost at the next step
        private const float FallBack = 3f;           // a new spot is never farther from the target than this beyond where we are (m)
        private const float BackUpStep = 2.5f;
        private const float BackUpInterval = 1.2f;
        private const int MaxBackUps = 2;
        private const float BackUpReset = 2f;        // target this far outside the min range: may back up again (m)
        private static readonly float[] BackUpAngles = { 0f, 35f, -35f, 70f, -70f };
        private float clearSince = -1f;
        private float lastClear = float.NegativeInfinity;
        private bool stoppedForShot;
        private bool hasOpened;                      // has had its chance to shoot at this target
        private bool openingBurst;
        private float openingUntil = -1f;
        private int backUps;
        private float nextBackUp;

        // Past the gun's best range: comes in out of sight, from one hidden spot to the next. Without a hidden way it
        // fights from where it is, and looks for a way in again later.
        private const float RangeSlack = 5f;         // the target may be this far past its best range before it leaves its spot (m)
        private const float FarFightMin = 5f;        // fights from afar this long before it looks for a way in again (s)
        private const float FarFightMax = 10f;
        private const float ApproachRecheck = 0.75f;
        private const float RegroupMin = 0.3f;       // catches its breath at a hidden spot this long (s)
        private const float RegroupMax = 1f;
        private const float NoWayMin = 2f;           // hidden, but no hidden way on: waits this long before it fights from afar (s)
        private const float NoWayMax = 5f;
        private const float ApproachMinDistance = 8f;
        private bool approaching;
        private bool approachHidden;                 // the spot it's heading for is out of the target's sight
        private int approachSide;
        private float approachWait = -1f;            // waiting at a hidden spot until then
        private float farFightAfter = -1f;           // < 0: hasn't run out of hidden ways
        private bool farFight;
        private float farFightUntil;
        private int dashSide;
        private float nextApproach;
        private int seekingAt = -10;                 // the frame it last waited for a hidden way search
        private bool wayInPending;                   // no spot to shoot from: waiting to hear if there's a hidden way closer

        // Target out of sight: some keep their gun on where it should come out, the rest go for another angle
        private const float WatchInterval = 1f;
        private const float LostSightTime = 1f;      // lost this recently counts as just now
        private const float LoneHoldChance = 0.6f;
        private const float LookAheadTime = 1.5f;
        private const float LookAheadMax = 6f;
        private bool anglePicked;
        private bool holdsAngle;
        private bool watchTried;
        private float holdAngleUntil;
        private float nextWatch;

        // Squad teamwork: this one pushes to a new spot, or keeps the target pinned while others do
        private const float PushStep = 5f;           // how much closer one push goes (m)
        private const float PushFloor = 0.6f;        // never closer than this share of the preferred range
        private const float PushMinMove = 3f;        // a spot nearer than this isn't worth a push (m)
        private const float PinMemory = 2f;          // lost sight this recently: still good for pinning (s)
        private const float PinHeadStart = 2f;       // pinning gunners get their shooting turn this much sooner (s)
        private float pushUntil, pinUntil;
        private int pushSide;
        private bool pushPicked;

        // Leader dead or badly hurt: a few seconds of what its rank does then
        private const float ShakenDelayMin = 0.1f;   // a squad doesn't react to its leader's death in the same frame (s)
        private const float ShakenDelayMax = 0.5f;
        private const float ShakenPatience = 3f;     // still busy after this long (reloading, climbing): forget it (s)
        private const float ShakenCheck = 0.5f;
        private const float NearestCoverWeight = 4f;
        private ShakenReaction shaken;
        private float shakenAt = -1f;                // < 0: no reaction waiting
        private float shakenUntil;
        private float nextShakenCheck;
        private bool shakenCoverPicked;
        private bool hurtReacted;                    // being hurt shakes it once per life

        private readonly DecisionRecord[] recent = new DecisionRecord[RecentSize];
        private int recentCount;
        private int recentHead;

        public event Action<EnemyDecision> Decided;

        public EnemyBehaviourProfileSO Profile { get; private set; }

        // The profile's tactics for this enemy's rank, adjusted for its squad role
        public RankTactics Tactics { get; private set; } = RankTactics.Neutral;

        public EnemySquad Squad { get; private set; }
        public SquadRole Role { get; private set; }
        public int FlankSide { get; private set; }
        // Suppressors keep firing at the last known position longer
        public float SuppressScale => Role == SquadRole.Suppressor || Pinning ? 2f : 1f;
        public bool Pushing => Time.time < pushUntil;
        public bool Pinning => Time.time < pinUntil;
        // Shaken: running for the nearest cover, holding fire
        public bool RunningForCover => shaken == ShakenReaction.RunForCover;
        // Shaken: holds fire and doesn't show itself
        public bool StaysDown => RunningForCover || shaken == ShakenReaction.DuckAndHold;
        // Shaken, but goes at the target instead
        public bool FiredUp => shaken == ShakenReaction.Push;
        // Pinning: shorter breaks between bursts, less time hidden and one more burst per peek
        public float BurstPauseScale => Pinning || FiredUp ? 0.7f : 1f;
        public float HideScale => Tactics.hideScale * (Pinning ? 0.5f : 1f);
        public int ExtraPeekBursts => Tactics.extraPeekBursts + (Pinning ? 1 : 0);
        private const float LeaderRangeShift = -2f;
        private const float SuppressorRangeShift = 2f;
        private const float SuppressorCoverBias = 2f;
        // How far members may pick points from the squad's anchor
        private const float SuppressorLeash = 8f;
        private const float FlankerLeash = 14f;
        private const float LeaderlessLeash = 10f;
        public EnemyRank Rank => definition != null ? definition.Rank : EnemyRank.Minor;
        public float SizeScale => definition != null ? definition.SizeScale : 1f;

        // Cost added to open-ground shooting while there's cover, and to cover actions for ranks that prefer the open
        public float OpenShootingExtraCost => hasCombatCover ? Mathf.Max(0f, Tactics.coverPreference) : 0f;
        public float CoverExtraCost => Mathf.Max(0f, -Tactics.coverPreference);
        public GoapActionProvider Provider => provider;
        public AgentBehaviour Agent => agent;
        public EnemyPerception Perception => perception;
        public EnemyRangedAttack Ranged => ranged;

        // Set when a wander starts so the wander target sensor rolls a fresh point instead of resuming the old one.
        public bool WanderReroll { get; set; } = true;

        public bool HasRangedToken => AttackTokens.Holds(perception.Target, this, AttackKind.Ranged);

        // Shield broke and hasn't fully recharged yet.
        public bool ShieldDown { get; private set; }

        // Shield broke: hide until it recharges (shield-cover profiles, and every ranged profile)
        public bool WantsCover => ShieldDown && Profile != null && (Profile.shieldCover || Profile.ranged);

        // 0 calm .. 1 threatened, and its band
        public float Defensiveness { get; private set; }
        public DefensiveBand Band { get; private set; } = DefensiveBand.Normal;

        // Optional volume firing points must stay inside (set by encounter logic later).
        public Collider FiringArea { get; set; }

        // Encounter room: every spot an enemy picks (firing points, cover, dodges, strafes, wander) stays inside it
        public bool HasCombatZone { get; private set; }
        public Bounds CombatZone { get; private set; }

        public void SetCombatZone(Bounds zone)
        {
            CombatZone = zone;
            HasCombatZone = true;
            // Spots still inside it stay good
            if (hasFiringPoint && !InZone(firingPoint)) ClearFiringPoint();
            if (hasCombatCover && !InZone(combatCover.Point)) ClearCombatCover();
        }

        public void ClearCombatZone() => HasCombatZone = false;

        public bool InZone(Vector3 p) => !HasCombatZone || PositionScorer.InZone(CombatZone, p);

        private const float ZoneInset = 1f;

        // Pull a point back inside the encounter room (ZoneInset in from its edge), on the NavMesh
        private Vector3 IntoZone(Vector3 p)
        {
            if (InZone(p)) return p;
            var z = CombatZone;
            z.Expand(new Vector3(-ZoneInset * 2f, 0f, -ZoneInset * 2f));
            Vector3 c = z.ClosestPoint(new Vector3(p.x, z.center.y, p.z));
            Vector3 q = new Vector3(c.x, p.y, c.z);
            return NavMesh.SamplePosition(q, out var hit, 3f, NavMesh.AllAreas) && InZone(hit.position) ? hit.position : q;
        }

        public bool IsRangedProfile => Profile != null && Profile.ranged && ranged != null;
        public bool InsideMinRange => insideMinRange;

        // Melee only when the profile has no gun or the target is inside the min range
        public bool MeleeAllowed => !IsRangedProfile || insideMinRange;
        // No shooting while hiding for a broken shield
        public bool RangedAllowed => IsRangedProfile && !WantsCover && !(insideMinRange && Profile.melee && melee != null);

        public bool NeedsReload => ranged != null && ranged.NeedsReload;
        // The target is in sight and in the gun's reach
        public bool HasClearShot => ranged != null && perception.HasTarget && perception.TargetVisible && TargetDistance <= GunReach;
        // How far it shoots: a bit past its best range, or as far as it sees when there is no hidden way closer
        public float GunReach => ranged == null ? 0f
            : farFight ? Mathf.Max(ranged.MaxRange, perception.SightRange)
            : ranged.MaxRange + (approaching ? 0f : RangeSlack);
        // Past its best range and on its way in: always at a run
        public bool Approaching => approaching || (farFight && hasFiringPoint && !firingPointValid);
        // Behind something on the way in, waiting for the right moment
        public bool WaitingHidden => approaching && approachWait >= 0f && (Time.time < approachWait || SeekingWayIn);
        // Stays put for the few frames a search for the way on takes
        public bool SeekingWayIn => Time.frameCount - seekingAt <= 1;
        // Firing its first burst from where it saw the target
        public bool Opening => openingUntil >= 0f;
        // Keeping its gun on where the target should come out
        public bool HoldsAngle => holdsAngle && !Pushing && !perception.TargetVisible && Time.time < holdAngleUntil;
        public float TimeSinceClearShot => HasClearShot ? 0f : Time.time - lastClear;
        public bool HasFiringPoint => hasFiringPoint;
        public bool FiringPointValid => firingPointValid;
        public Vector3 FiringPoint => firingPoint;
        public bool LastPointSearchFailed { get; private set; }
        public List<ScoredPoint> DebugCandidates { get; private set; }

        public bool UsesCover => IsRangedProfile && Profile.useCover;
        public bool HasCombatCover => hasCombatCover;
        public CoverSpot CombatCover => combatCover;
        // The target is still in view from its cover's peek spot, so it was the enemy that ducked away
        public bool CoverSeesTarget => hasCombatCover && perception.Target != null
                                       && PositionScorer.HasLineOfSight(combatCover.Peek, AITargets.FeetOf(perception.Target), SizeScale);

        // Within reach of the cover spot (hiding there, at its peek spot or between them)
        public bool InCover => hasCombatCover && Flat(transform.position - combatCover.Point).magnitude <= CoverArea;

        public bool InFiringPosition
            => hasFiringPoint && firingPointValid && Profile != null
               && Flat(transform.position - firingPoint).magnitude <= Profile.firingPointTolerance;

        // At the firing point or strafing beside it
        public bool InFiringArea
            => hasFiringPoint && firingPointValid && Profile != null
               && Flat(transform.position - firingPoint).magnitude <= Profile.firingPointTolerance + (Profile.strafe ? Profile.strafeDistance : 0f);

        public float TargetDistance => perception.HasTarget || perception.HasLastKnown
            ? Flat(perception.BelievedPosition - transform.position).magnitude : float.MaxValue;

        public int RecentDecisionCount => recentCount;

        // Newest first
        public DecisionRecord RecentDecision(int i) => recent[(recentHead - 1 - i + RecentSize * 2) % RecentSize];

        private void Awake()
        {
            provider = GetComponent<GoapActionProvider>();
            agent = GetComponent<AgentBehaviour>();
            perception = GetComponent<EnemyPerception>();
            definition = GetComponent<EnemyDefinitionApplier>();
            health = GetComponent<CombatantHealth>();
            ranged = GetComponent<EnemyRangedAttack>();
            melee = GetComponent<EnemyMeleeAttack>();
            mover = GetComponent<EnemyMover>();
            // The provider needs its agent type before its own Start
            Bind(ResolveProfile());
        }

        private void OnEnable()
        {
            Active.Add(this);
            PoolStats.SetEnemies(Active.Count);
            perception.Changed += HandlePerceptionChanged;
            perception.Contact += HandleContact;
            if (definition != null) definition.Applied += HandleDefinitionApplied;
            if (health != null) { health.OnDeath += HandleDeath; health.HealthChanged += HandleHealthChanged; }
            if (ranged != null) ranged.Flinched += HandleFlinched;
        }

        private void OnDisable()
        {
            int i = Active.IndexOf(this);
            if (i >= 0) { Active[i] = Active[Active.Count - 1]; Active.RemoveAt(Active.Count - 1); }
            PoolStats.SetEnemies(Active.Count);
            perception.Changed -= HandlePerceptionChanged;
            perception.Contact -= HandleContact;
            if (definition != null) definition.Applied -= HandleDefinitionApplied;
            if (health != null) { health.OnDeath -= HandleDeath; health.HealthChanged -= HandleHealthChanged; }
            if (ranged != null) ranged.Flinched -= HandleFlinched;
            ReleaseToken();
            CoverFinder.Release(this);
            PositionScorer.Release(this);
            ApproachFinder.Release(this);
            LeaveSquad();
        }

        private void Start()
        {
            started = true;
            RequestGoals();
        }

        // ---- IPoolable ----

        public void OnSpawn()
        {
            WanderReroll = true;
            ShieldDown = false;
            hasCover = false;
            hadTarget = false;
            lastHealth = -1f;
            insideMinRange = false;
            Defensiveness = 0f;
            Band = DefensiveBand.Normal;
            ClearFiringPoint();
            ClearCombatCover();
            HasCombatZone = false;
            nextDodge = 0f;
            clearSince = -1f;
            lastClear = float.NegativeInfinity;
            stoppedForShot = hasOpened = openingBurst = false;
            openingUntil = -1f;
            EndApproach();
            backUps = 0;
            nextBackUp = 0f;
            anglePicked = holdsAngle = watchTried = false;
            holdAngleUntil = nextWatch = 0f;
            EndTeamOrder();
            EndShaken();
            hurtReacted = false;
            recentCount = 0;
            recentHead = 0;
            ReleaseToken();
            Bind(ResolveProfile());
            RequestGoals();
        }

        public void OnDespawn() { }

        // ---- binding ----

        private EnemyBehaviourProfileSO ResolveProfile()
        {
            var p = definition != null ? definition.BehaviourProfile : null;
            return p != null ? p : defaultProfile;
        }

        private void HandleDefinitionApplied() => Bind(ResolveProfile());

        private void Bind(EnemyBehaviourProfileSO profile)
        {
            var type = EnemyAgentTypes.Get(profile);
            if (type == null) return;
            Profile = profile;
            RefreshTactics();
            if (ranged != null) ranged.ApplyProfile(profile);
            if (bound && provider.AgentType == type) return;

            if (bound && agent.ActionState.Action != null) agent.StopAction(false);
            provider.AgentType = type;
            bound = true;
            RequestGoals();
        }

        private void RequestGoals()
        {
            if (!bound || !started) return;
            provider.RequestGoal<KillTargetGoal, StayAliveGoal, SearchGoal, IdleGoal>(true);
        }

        private void Replan()
        {
            if (bound && started && isActiveAndEnabled) provider.ResolveAction();
        }

        // ---- decisions ----

        public void Raise(EnemyDecision d)
        {
            recent[recentHead] = new DecisionRecord { Decision = d, Time = Time.time };
            recentHead = (recentHead + 1) % RecentSize;
            if (recentCount < RecentSize) recentCount++;
            Decided?.Invoke(d);
            AnyDecided?.Invoke(this, d);
            if (logState) Debug.Log($"[EnemyBrain] {name}: {d}", this);
        }

        // ---- state ----

        private void Update()
        {
            using var marker = AIProfiling.Brain.Auto();
            UpdateShield();
            if (Profile == null) return;
            UpdateDefensiveness(Time.deltaTime);
            if (IsRangedProfile) UpdateRanged();
        }

        private void UpdateShield()
        {
            // The definition knows this life's shield; most enemies have none
            var shield = definition != null ? definition.Shield : null;
            bool down = ShieldDown;
            if (shield == null || shield.MaxShield <= 0f) down = false;
            else if (shield.CurrentShield <= 0f) down = true;
            else if (shield.CurrentShield >= shield.MaxShield - 0.01f) down = false;

            if (down == ShieldDown) return;
            ShieldDown = down;
            if (!down) { hasCover = false; CoverFinder.Release(this); }
            if (logState) Debug.Log($"[EnemyBrain] {name}: shieldDown={down}", this);
            Replan();
        }

        // Rises with damage, being aimed at, allies dying and a close target; decays back to calm
        private void UpdateDefensiveness(float dt)
        {
            var p = Profile;
            float d = Defensiveness;
            if (perception.HasTarget)
            {
                if (perception.AimedAt) d += p.defAimedAt * dt;
                if (TargetDistance < p.rangedMinRange) d += p.defProximity * dt;
            }
            d -= p.defDecay * dt;
            Defensiveness = Mathf.Clamp01(d);

            // Slack around each threshold so hovering near one doesn't flip the band back and forth
            float aggressiveAt = Band == DefensiveBand.Aggressive ? p.aggressiveBelow + BandSlack : p.aggressiveBelow - BandSlack;
            float defensiveAt = Band == DefensiveBand.Defensive ? p.defensiveAbove - BandSlack : p.defensiveAbove + BandSlack;
            var band = Defensiveness < aggressiveAt ? DefensiveBand.Aggressive
                     : Defensiveness > defensiveAt ? DefensiveBand.Defensive : DefensiveBand.Normal;
            if (band == Band) return;
            Band = band;
            // Shooters re-pick their firing point when the hold allows; no plan reset mid-burst
            if (!IsRangedProfile) Replan();
        }

        // ---- dodge ----

        // Danger at a point (explosives, grenades): enemies in range may dodge away from it
        public static void Danger(Vector3 point, float radius)
        {
            float r2 = radius * radius;
            for (int i = 0; i < Active.Count; i++)
            {
                var b = Active[i];
                if (b == null || b.Profile == null || !b.Profile.dodge) continue;
                Vector3 away = Flat(b.transform.position - point);
                if (away.sqrMagnitude > r2) continue;
                b.TryDodge(b.Profile.dodgeChanceDanger * b.Tactics.dodgeChanceScale, away.sqrMagnitude > 0.01f ? away.normalized : b.transform.right);
            }
        }

        // Sidestep across the target's line (or along away when given); off cooldown, not mid-swing, not hidden in cover
        private bool TryDodge(float chance, Vector3 away)
        {
            var p = Profile;
            float now = Time.time;
            if (p == null || !p.dodge || now < nextDodge || mover == null || mover.Dodging || mover.Stunned) return false;
            if (melee != null && melee.IsSwinging) return false;
            if (away == Vector3.zero && hasCombatCover && Flat(transform.position - combatCover.Point).magnitude <= CoverTolerance) return false;
            if (UnityEngine.Random.value > chance) return false;

            Vector3 dir = away;
            if (dir == Vector3.zero)
            {
                Vector3 toTarget = Flat(perception.BelievedPosition - transform.position);
                Vector3 side = toTarget.sqrMagnitude > 0.01f ? Vector3.Cross(Vector3.up, toTarget.normalized) : transform.right;
                dir = UnityEngine.Random.value < 0.5f ? side : -side;
            }

            // Try the chosen side, then the other, full length then shorter
            for (int s = 0; s < 2; s++)
            {
                Vector3 d = s == 0 ? dir : (away == Vector3.zero ? -dir : dir);
                for (int i = 0; i < DodgeScales.Length; i++)
                {
                    Vector3 to = transform.position + d * p.dodgeDistance * DodgeScales[i];
                    if (!NavMesh.SamplePosition(to, out var hit, 0.6f, NavMesh.AllAreas)) continue;
                    if (!InZone(hit.position)) continue;
                    if (NavMesh.Raycast(transform.position, hit.position, out _, NavMesh.AllAreas)) continue;
                    mover.Dodge(hit.position, p.dodgeSpeed, DodgeMaxTime);
                    nextDodge = now + p.dodgeCooldown;
                    if (ranged != null) ranged.ResetAim();
                    Raise(EnemyDecision.Dodging);
                    return true;
                }
            }
            nextDodge = now + 0.5f;   // boxed in: try again shortly
            return false;
        }

        private void AddDefensiveness(float amount)
        {
            Defensiveness = Mathf.Clamp01(Defensiveness + amount);
        }

        private void UpdateRanged()
        {
            if (!perception.HasTarget)
            {
                if (hasFiringPoint) ClearFiringPoint();
                if (hasCombatCover) ClearCombatCover();
                anglePicked = holdsAngle = hasOpened = wayInPending = false;
                openingUntil = -1f;
                EndApproach();
                EndShaken();
                if (perception.Watching) perception.StopWatching();
                return;
            }

            bool inside = TargetDistance < Profile.rangedMinRange;
            if (inside != insideMinRange)
            {
                insideMinRange = inside;
                Replan();
            }

            float now = Time.time;
            if (TargetDistance > Profile.rangedMinRange + BackUpReset) backUps = 0;
            if (Squad != null) Squad.UpdateTeamwork(now);
            if (UpdateShaken(now)) return;
            StopForClearShot(now);
            UpdateWatch(now);

            // Target right here and in sight, no cover to use: stand and shoot, backing up a few steps
            if (inside && perception.TargetVisible && !hasCombatCover && !mover.Traversing)
            {
                pushUntil = 0f;
                if (!InFiringArea) HoldHere(now);
                BackUp(now);
                return;
            }

            if (UpdateOpening(now)) return;

            if (Pushing)
            {
                UpdatePush(now);
                return;
            }

            if (farFight) UpdateFarFight(now);
            // Too far: come in out of sight
            if (!farFight && TargetDistance > GunReach)
            {
                if (UpdateApproach(now)) return;
                StartFarFight(now);
            }
            else if (approaching)
            {
                EndApproach();
                nextFiringCheck = 0f;
                nextCombatCoverCheck = 0f;
            }

            // Keep the gun on the corner instead of leaving the moment the target ducks away
            if (HoldsAngle && !hasCombatCover && InFiringArea && (perception.Watching || !watchTried)) return;

            // Fighting from cover: no firing point needed
            if (UsesCover && UpdateCombatCover()) return;

            if (wayInPending)
            {
                MoveCloser(now);
                return;
            }

            // Reached an advance point: look again straight away
            if (hasFiringPoint && !firingPointValid && Flat(transform.position - firingPoint).magnitude <= Profile.firingPointTolerance)
                nextFiringCheck = 0f;

            // Settled at the point: hold it a while before looking for a better one
            if (holdUntil < 0f && InFiringPosition)
                holdUntil = now + UnityEngine.Random.Range(Profile.pointHoldMin, Mathf.Max(Profile.pointHoldMin, Profile.pointHoldMax));

            if (now < nextFiringCheck) return;

            bool valid = hasFiringPoint && firingPointValid && ValidPoint(firingPoint);
            bool holding = Pinning || (holdUntil >= 0f && now < holdUntil);
            bool reconsider = holdUntil >= 0f && now >= holdUntil;
            if (valid && (holding || (bandAtEval == Band && !reconsider)))
            {
                nextFiringCheck = now + Profile.firingPointRecheck;
                return;
            }
            if (!PositionScorer.TryBeginEvaluation()) return;   // over this frame's budget: try next frame
            nextFiringCheck = now + Profile.firingPointRecheck;
            holdUntil = -1f;
            EvaluateFiringPoint();
        }

        // From one hidden spot to the next until the target is in its best range. With no hidden way on it waits out of
        // sight for a squadmate to start shooting or the target to move. False: it has to fight from here.
        private bool UpdateApproach(float now)
        {
            if (hasCombatCover) ClearCombatCover();
            if (!approaching)
            {
                approaching = true;
                approachSide = FlankSide != 0 ? FlankSide : (GetInstanceID() & 2) == 0 ? 1 : -1;
                approachWait = farFightAfter = -1f;
                nextApproach = 0f;
                ClearFiringPoint();
            }
            if (mover.Traversing || now < nextApproach) return true;

            bool there = !hasFiringPoint || Flat(transform.position - firingPoint).magnitude <= Profile.firingPointTolerance;
            Vector3 threat = perception.BelievedPosition;
            Vector3 eye = CoverFinder.EyeOf(threat);
            if (!there)
            {
                // Still a good place to run to
                if (!approachHidden || CoverFinder.Hidden(firingPoint, eye, SizeScale)) { nextApproach = now + ApproachRecheck; return true; }
            }
            else if (hasFiringPoint && approachHidden && approachWait < 0f && CoverFinder.Hidden(transform.position, eye, SizeScale))
            {
                approachWait = now + UnityEngine.Random.Range(RegroupMin, RegroupMax);
                nextApproach = approachWait;
                return true;
            }

            bool exposed = !CoverFinder.Hidden(transform.position, eye, SizeScale);
            var way = FindWayIn(exposed, approachSide, out var spot);
            if (way == HiddenWay.Searching)
            {
                seekingAt = Time.frameCount;
                return true;
            }
            nextApproach = now + ApproachRecheck;
            if (way == HiddenWay.Found)
            {
                farFightAfter = -1f;
                GoOn(spot);
                return true;
            }
            if (exposed) return false;

            if (farFightAfter < 0f) farFightAfter = now + UnityEngine.Random.Range(NoWayMin, NoWayMax);
            if (now >= farFightAfter || SquadShooting()) return false;
            GoOn(transform.position);
            approachWait = nextApproach + 0.1f;
            return true;
        }

        // Takes a few frames: ask again every frame while it's searching
        private HiddenWay FindWayIn(bool exposed, int side, out Vector3 spot)
        {
            var q = new HiddenWayQuery
            {
                Owner = this,
                From = transform.position,
                Threat = perception.BelievedPosition,
                Exposed = exposed,
                Side = side,
                MinDistance = Mathf.Max(ApproachMinDistance, Profile.rangedMinRange),
                Size = SizeScale,
                Leash = SquadLeash,
                HasZone = HasCombatZone && InZone(transform.position),
                Zone = CombatZone
            };
            return ApproachFinder.FindHidden(q, out spot);
        }

        private void GoOn(Vector3 spot)
        {
            approachWait = -1f;
            approachHidden = true;
            SetFiringPoint(spot, false);
        }

        private void EndApproach()
        {
            approaching = farFight = false;
            approachWait = farFightAfter = -1f;
            ApproachFinder.Release(this);
        }

        // No way closer without being seen: shoots from out here, cover first where there is some
        private void StartFarFight(float now)
        {
            dashSide = approachSide;
            EndApproach();
            farFight = true;
            farFightUntil = now + UnityEngine.Random.Range(FarFightMin, FarFightMax);
            ClearFiringPoint();
            nextFiringCheck = 0f;
            nextCombatCoverCheck = 0f;
        }

        // Back in its best range: fights as usual. Otherwise looks for a hidden way in now and then, between bursts
        private void UpdateFarFight(float now)
        {
            if (TargetDistance <= ranged.MaxRange) { farFight = false; return; }
            if (now < farFightUntil || Pinning || mover.Traversing) return;
            if (ranged.CurrentPhase == EnemyRangedAttack.Phase.Bursting)
            {
                ApproachFinder.KeepSearch(this);
                return;
            }
            bool exposed = !CoverFinder.Hidden(transform.position, CoverFinder.EyeOf(perception.BelievedPosition), SizeScale);
            var way = FindWayIn(exposed, dashSide, out var spot);
            if (way == HiddenWay.Searching) return;
            farFightUntil = now + UnityEngine.Random.Range(FarFightMin, FarFightMax);
            if (way == HiddenWay.None) return;
            farFight = false;
            approaching = true;
            approachSide = dashSide;
            nextApproach = now + ApproachRecheck;
            if (hasCombatCover) ClearCombatCover();
            GoOn(spot);
        }

        // Somebody else keeps the target busy
        private bool SquadShooting()
        {
            if (Squad == null) return false;
            var members = Squad.Members;
            for (int i = 0; i < members.Count; i++)
                if (members[i] != this && members[i].ranged != null && members[i].ranged.CurrentPhase == EnemyRangedAttack.Phase.Bursting) return true;
            return false;
        }

        // ---- shaken ----

        private void Shake(float delay)
        {
            if (!IsRangedProfile || Tactics.shakenReaction == ShakenReaction.None || shaken != ShakenReaction.None || shakenAt >= 0f) return;
            shakenAt = Time.time + delay;
        }

        // True while it stays down: nothing else moves it then
        private bool UpdateShaken(float now)
        {
            if (shaken == ShakenReaction.None)
            {
                if (shakenAt < 0f || now < shakenAt) return false;
                if (now > shakenAt + ShakenPatience) { shakenAt = -1f; return false; }
                if (NeedsReload || ranged.IsReloading || mover.Traversing || mover.Stunned || mover.Dodging) return false;
                // On its way in and out of sight: nothing to run from
                if (approaching && !perception.TargetVisible) { shakenAt = -1f; return false; }
                StartShaken(now);
            }
            if (now >= shakenUntil) { EndShaken(); return false; }
            if (!StaysDown) return false;

            if (!shakenCoverPicked)
            {
                if (!PositionScorer.TryBeginEvaluation()) return true;
                shakenCoverPicked = true;
                EvaluateCombatCover(now);
                if (!hasCombatCover) HoldHere(now);
            }

            if (now < nextShakenCheck) return true;
            nextShakenCheck = now + ShakenCheck;
            // Flanked behind its cover, or the target walked right up to it: fight back
            bool caught = hasCombatCover
                ? InCover && !CoverFinder.Hides(combatCover, perception.BelievedPosition, SizeScale)
                : insideMinRange && perception.TargetVisible;
            if (!caught) return true;
            EndShaken();
            return false;
        }

        private void StartShaken(float now)
        {
            bool canPush = CanPush;
            shaken = Tactics.shakenReaction;
            shakenAt = -1f;
            shakenUntil = now + Tactics.shakenTime;
            nextShakenCheck = now + ShakenCheck;
            Raise(EnemyDecision.Shaken);
            if (FiredUp)
            {
                if (canPush) OrderPush(Tactics.shakenTime);
                return;
            }

            EndTeamOrder();
            if (approaching)
            {
                EndApproach();
                ClearFiringPoint();
            }
            stoppedForShot = hasOpened = true;
            openingUntil = -1f;
            ranged.BreakOff();
            // Ducking: on to its cover if it has some, else down right here
            shakenCoverPicked = !RunningForCover || InCover;
            if (!RunningForCover && !hasCombatCover) HoldHere(now);
            Replan();
        }

        private void EndShaken()
        {
            // Got down in the open: look for cover straight away
            if (StaysDown && !hasCombatCover) nextCombatCoverCheck = 0f;
            shaken = ShakenReaction.None;
            shakenAt = -1f;
        }

        // Out of sight: works out where the target should come out, and who waits for it there
        private void UpdateWatch(float now)
        {
            if (perception.TargetVisible)
            {
                anglePicked = holdsAngle = watchTried = false;
                nextWatch = 0f;
                if (perception.Watching) perception.StopWatching();
                return;
            }
            if (!anglePicked)
            {
                anglePicked = true;
                holdsAngle = now - lastClear <= LostSightTime && TakesTheAngle();
                holdAngleUntil = now + UnityEngine.Random.Range(Profile.holdAngleMin, Mathf.Max(Profile.holdAngleMin, Profile.holdAngleMax));
            }

            bool inCover = InCover;
            if (!inCover && !InFiringArea)
            {
                if (perception.Watching) perception.StopWatching();
                return;
            }
            if (now < nextWatch || !PositionScorer.TryBeginEvaluation()) return;
            nextWatch = now + WatchInterval;
            watchTried = true;
            Vector3 from = inCover ? combatCover.Peek : transform.position;
            if (PositionScorer.FindExit(from, perception.BelievedPosition, perception.LastSeenVelocity, SizeScale, out var exit)) perception.Watch(exit);
            else perception.StopWatching();
        }

        // Flankers never wait; at most half of a squad does
        private bool TakesTheAngle()
        {
            if (Pinning) return true;
            if (Squad == null || Squad.Members.Count < 2) return UnityEngine.Random.value < LoneHoldChance;
            if (Role == SquadRole.Flanker) return false;
            int waiting = 0;
            var members = Squad.Members;
            for (int i = 0; i < members.Count; i++)
                if (members[i] != this && members[i].HoldsAngle) waiting++;
            return (waiting + 1) * 2 <= members.Count;
        }

        // Where the target will be shortly if it keeps going, stopping at walls and ledges
        private Vector3 ThreatNext(Vector3 threat)
        {
            Vector3 ahead = Vector3.ClampMagnitude(perception.TargetVelocity * LookAheadTime, LookAheadMax);
            if (ahead.sqrMagnitude < 1f || !NavMesh.SamplePosition(threat, out var on, 2f, NavMesh.AllAreas)) return threat;
            NavMesh.Raycast(on.position, on.position + ahead, out var stop, NavMesh.AllAreas);
            return stop.position;
        }

        // Sees the target in gun range: stops right there and opens fire, wherever it was going
        private void StopForClearShot(float now)
        {
            if (!HasClearShot)
            {
                clearSince = -1f;
                if (now - lastClear > ClearShotReset) stoppedForShot = false;
                return;
            }
            lastClear = now;
            if (clearSince < 0f) clearSince = now;
            if (Pushing || stoppedForShot || now - clearSince < ClearShotTime || mover.Traversing) return;

            stoppedForShot = true;
            // A step or two from its spot: walk there, firing
            bool nearCover = hasCombatCover && Flat(transform.position - combatCover.Point).magnitude <= ShortWalk;
            bool nearPoint = !hasCombatCover && hasFiringPoint && firingPointValid
                             && Flat(transform.position - firingPoint).magnitude <= ShortWalk;
            if (nearCover || nearPoint) { hasOpened = true; return; }
            HoldHere(now);
            openingUntil = now + OpeningTime;
            openingBurst = false;
        }

        // Stands and fires its first burst, then goes for cover. Without a shooting turn it goes straight away.
        private bool UpdateOpening(float now)
        {
            if (openingUntil < 0f) return false;
            bool bursting = ranged.CurrentPhase == EnemyRangedAttack.Phase.Bursting;
            openingBurst |= bursting;
            bool done = (openingBurst && !bursting) || ranged.WaitingForTurn || now >= openingUntil || !InFiringArea;
            if (!done) return true;
            openingUntil = -1f;
            hasOpened = true;
            nextCombatCoverCheck = 0f;
            return false;
        }

        // Fight from where it stands for a while before looking for cover or a better point
        private void HoldHere(float now)
        {
            bool hadCover = hasCombatCover;
            if (hadCover) ClearCombatCover();
            nextCombatCoverCheck = now + UnityEngine.Random.Range(Profile.pointHoldMin, Mathf.Max(Profile.pointHoldMin, Profile.pointHoldMax));
            Vector3 here = NavMesh.SamplePosition(transform.position, out var hit, 1f, NavMesh.AllAreas) ? hit.position : transform.position;
            SetFiringPoint(here, true);
            holdUntil = -1f;
            nextFiringCheck = now + Profile.firingPointRecheck;
            if (hadCover) Replan();
        }

        // A few steps straight back, still facing the target and shooting; then it stands its ground
        private void BackUp(float now)
        {
            if (now < nextBackUp || backUps >= MaxBackUps || mover.Stunned || mover.Dodging) return;
            nextBackUp = now + BackUpInterval;
            Vector3 threat = perception.BelievedPosition;
            Vector3 away = Flat(transform.position - threat);
            if (away.sqrMagnitude < 0.01f) away = -transform.forward;
            away.Normalize();
            for (int i = 0; i < BackUpAngles.Length; i++)
            {
                Vector3 to = transform.position + Quaternion.AngleAxis(BackUpAngles[i], Vector3.up) * away * BackUpStep;
                if (!NavMesh.SamplePosition(to, out var hit, 0.6f, NavMesh.AllAreas) || !InZone(hit.position)) continue;
                if (NavMesh.Raycast(transform.position, hit.position, out _, NavMesh.AllAreas)) continue;
                if (!PositionScorer.HasLineOfSight(hit.position, threat, SizeScale)) continue;
                backUps++;
                SetFiringPoint(hit.position, true);
                return;
            }
        }

        // Keeps the cover while it hides and its hold lasts; true while there is cover to fight from
        private bool UpdateCombatCover()
        {
            float now = Time.time;
            if (coverHoldUntil < 0f && hasCombatCover && Flat(transform.position - combatCover.Point).magnitude <= CoverTolerance)
                coverHoldUntil = now + UnityEngine.Random.Range(Profile.coverHoldMin, Mathf.Max(Profile.coverHoldMin, Profile.coverHoldMax)) * Tactics.coverHoldScale;

            if (now < nextCombatCoverCheck) return hasCombatCover;

            bool valid = hasCombatCover
                         && SquadLeash.Holds(combatCover.Point) && InZone(combatCover.Point)
                         && CoverFinder.StillCovers(combatCover, perception.BelievedPosition, GunReach, SizeScale);
            bool holding = Pinning || coverHoldUntil < 0f || now < coverHoldUntil;
            if (valid && holding)
            {
                nextCombatCoverCheck = now + CoverRecheck;
                return true;
            }
            // Outflanked, but there's a shot: fight from here before moving to new cover
            if (hasCombatCover && !valid && HasClearShot && InZone(transform.position) && !mover.Traversing)
            {
                HoldHere(now);
                return false;
            }
            // The target left the cover's view: step out and wait for it with the gun up
            if (hasCombatCover && !valid && HoldsAngle && InCover && perception.Watching)
            {
                Vector3 peek = combatCover.Peek;
                ClearCombatCover();
                nextCombatCoverCheck = holdAngleUntil;
                SetFiringPoint(peek, true);
                holdUntil = -1f;
                Replan();
                return false;
            }
            // Cover near us can't be in reach yet
            if (!hasCombatCover && TargetDistance > GunReach + Profile.firingPointSearchRadius) return false;
            if (!PositionScorer.TryBeginEvaluation()) return hasCombatCover;   // over budget: keep what we have, retry next frame
            EvaluateCombatCover(now);
            return hasCombatCover;
        }

        private void EvaluateCombatCover(float now)
        {
            var p = Profile;
            var cam = Camera.main;
            Vector3 threat = perception.BelievedPosition;
            float min = NewPointMin(RunningForCover ? MaxCloseIn : MaxCloseInCover);
            float max = NewPointRange(min);
            // Running for its life: the nearest cover will do
            var weights = p.coverWeights;
            if (RunningForCover) { weights.travel = NearestCoverWeight; weights.range = 0f; }

            var q = new CoverQuery
            {
                Owner = this,
                Self = transform,
                From = transform.position,
                Threat = threat,
                ThreatNext = ThreatNext(threat),
                ThreatViewForward = cam != null ? cam.transform.forward : transform.position - threat,
                MinRange = min,
                MaxRange = max,
                PreferredRange = PreferredRange(min, max),
                SearchRadius = RunningForCover ? p.shakenCoverRadius : p.firingPointSearchRadius,
                AllySpacing = p.allySpacing,
                Weights = weights,
                HasCurrent = hasCombatCover && !Pushing && !RunningForCover,
                Current = combatCover.Point,
                FlankDir = RunningForCover ? Vector3.zero : FlankDirection(threat),
                Leash = RunningForCover ? default : SquadLeash,
                HasZone = HasCombatZone,
                Zone = CombatZone,
                Size = SizeScale
            };

            bool had = hasCombatCover;
            if (!CoverFinder.FindCombat(q, out var spot))
            {
                ClearCombatCover();
                nextCombatCoverCheck = now + NoCoverRetry;
                if (had) Replan();
                return;
            }

            bool moved = !had || Flat(spot.Point - combatCover.Point).magnitude > CoverTolerance;
            combatCover = spot;
            hasCombatCover = true;
            coverHoldUntil = -1f;
            nextCombatCoverCheck = now + CoverRecheck;
            if (!moved) return;

            Raise(EnemyDecision.TakingCover);
            if (hasFiringPoint) ClearFiringPoint();
            // A burst pins the plan; the request waits for it to end
            Replan();
        }

        private void ClearCombatCover()
        {
            hasCombatCover = false;
            coverHoldUntil = -1f;
            nextCombatCoverCheck = 0f;
            CoverFinder.Release(this);
        }

        // The cover spot for the CombatCoverTarget sensor
        public bool TryGetCombatCover(out Vector3 point)
        {
            point = combatCover.Point;
            return hasCombatCover && perception.HasTarget;
        }

        private bool ValidPoint(Vector3 p)
        {
            Vector3 threat = perception.BelievedPosition;
            // Too close is no reason to leave: BackUp deals with that
            if (Flat(p - threat).magnitude > GunReach) return false;
            if (!SquadLeash.Holds(p) || !InZone(p)) return false;
            return PositionScorer.HasLineOfSight(p, threat, SizeScale);
        }

        private void EvaluateFiringPoint()
        {
            var p = Profile;
            Vector3 threat = perception.BelievedPosition;
            var cam = Camera.main;
            float min = NewPointMin(MaxCloseIn);
            float max = NewPointRange(min);

            var q = new PointQuery
            {
                Purpose = PointPurpose.Fire,
                Owner = this,
                Self = transform,
                From = transform.position,
                Threat = threat,
                ThreatNext = ThreatNext(threat),
                ThreatViewForward = cam != null ? cam.transform.forward : transform.position - threat,
                MinRange = min,
                MaxRange = max,
                PreferredRange = PreferredRange(min, max),
                SearchRadius = p.firingPointSearchRadius,
                AllySpacing = p.allySpacing,
                Weights = p.fireWeights,
                HasCurrent = hasFiringPoint && firingPointValid && !Pushing,
                Current = firingPoint,
                Area = FiringArea,
                FlankDir = FlankDirection(threat),
                Leash = SquadLeash,
                HasZone = HasCombatZone,
                Zone = CombatZone,
                Size = SizeScale
            };

            if (RecordPoints && DebugCandidates == null) DebugCandidates = new List<ScoredPoint>(64);
            bandAtEval = Band;

            if (PositionScorer.Find(q, out var point, RecordPoints ? DebugCandidates : null))
            {
                LastPointSearchFailed = false;
                SetFiringPoint(point, true);
                return;
            }

            // It can already shoot from here: stay
            if (HasClearShot)
            {
                HoldHere(Time.time);
                return;
            }

            LastPointSearchFailed = true;
            MoveCloser(Time.time);
        }

        // Nowhere near has sight of the target: closer without being seen, if there's a way
        private void MoveCloser(float now)
        {
            // It can shoot from here by now
            if (HasClearShot)
            {
                HoldHere(now);
                return;
            }

            int side = FlankSide != 0 ? FlankSide : (GetInstanceID() & 2) == 0 ? 1 : -1;
            var way = FindWayIn(false, side, out var hidden);
            wayInPending = way == HiddenWay.Searching;
            if (wayInPending)
            {
                seekingAt = Time.frameCount;
                return;
            }
            nextFiringCheck = now + Profile.firingPointRecheck;
            if (way == HiddenWay.Found)
            {
                SetFiringPoint(hidden, false);
                return;
            }
            // Still a long way off: a short run to one side, then to the other, never straight at it
            var leash = SquadLeash;
            Vector3 threat = perception.BelievedPosition;
            if (farFight && !leash.Active && ApproachFinder.FindDash(transform.position, threat, dashSide, ApproachMinDistance, this, out var dash))
            {
                dashSide = -dashSide;
                SetFiringPoint(dash, false);
                return;
            }

            // Head for it, and stop at the first clear shot
            if (!leash.Active && NavMesh.SamplePosition(threat, out var at, 3f, NavMesh.AllAreas) && InZone(at.position))
            {
                SetFiringPoint(at.position, false);
                return;
            }
            // Leashed, or the target is off the NavMesh: a step along the line toward it
            Vector3 dir = Flat(threat - transform.position);
            float step = Mathf.Min(Profile.firingPointSearchRadius * 0.5f, Mathf.Max(1f, dir.magnitude - NewPointMin(MaxCloseIn)));
            Vector3 ahead = transform.position + (dir.sqrMagnitude > 0.01f ? dir.normalized : transform.forward) * step;
            // Leashed: don't wander off; pull the step back inside the squad's reach
            if (!leash.Holds(ahead))
            {
                Vector3 off = Flat(ahead - leash.Anchor);
                ahead = leash.Anchor + (off.sqrMagnitude > 0.01f ? off.normalized : Vector3.zero) * leash.Radius * 0.8f;
            }
            // And inside the encounter room
            ahead = IntoZone(ahead);
            if (NavMesh.SamplePosition(ahead, out var hit, 3f, NavMesh.AllAreas) && InZone(hit.position)) SetFiringPoint(hit.position, false);
            else ClearFiringPoint();
        }

        // Nearest a new spot may be to the target: with a clear shot or shaken it doesn't walk in, unless its squad covers a push
        private float NewPointMin(float closeIn)
            => (HasClearShot || RunningForCover) && !Pushing ? Mathf.Max(Profile.rangedMinRange, Mathf.Min(TargetDistance, NewPointLimit) - closeIn) : Profile.rangedMinRange;

        // Farthest a new spot may be from the target: in the gun's reach, and never a long way back from where we are
        private float NewPointRange(float min)
            => Mathf.Clamp(TargetDistance + FallBack, min + 1f, Mathf.Max(min + 1f, NewPointLimit));

        // Running for its life, it takes cover at any range
        private float NewPointLimit => RunningForCover ? float.MaxValue : (farFight ? GunReach : ranged.MaxRange) * NewPointReach;

        // Aggressive leans toward the min range, Defensive toward the max. Already closer: content with where it is
        private float PreferredRange(float min, float max)
        {
            float shift = Profile.rangedBandShift * (max - min);
            float pref = Profile.rangedPreferredRange + Tactics.rangeShift;
            if (Band == DefensiveBand.Aggressive) pref -= shift;
            else if (Band == DefensiveBand.Defensive) pref += shift;
            pref = Mathf.Min(Mathf.Clamp(pref, min, max), Mathf.Max(min, TargetDistance));
            // It can shoot from here, so there's no reason to walk in
            if (HasClearShot && !Pushing) pref = Mathf.Clamp(TargetDistance, pref, max);
            // Pushing: a step closer, down to a floor
            if (Pushing) pref = Mathf.Min(pref, Mathf.Max(pref - PushStep, Profile.rangedPreferredRange * PushFloor));
            return pref;
        }

        private void SetFiringPoint(Vector3 point, bool valid)
        {
            bool moved = !hasFiringPoint || Flat(point - firingPoint).magnitude > Profile.firingPointTolerance;
            bool hadPoint = hasFiringPoint;
            firingPoint = point;
            hasFiringPoint = true;
            firingPointValid = valid;
            wayInPending = false;
            if (!moved) return;
            if (!valid) Raise(EnemyDecision.Advancing);
            else if (hadPoint) Raise(EnemyDecision.Repositioning);
            Replan();
        }

        private void ClearFiringPoint()
        {
            hasFiringPoint = false;
            firingPointValid = false;
            LastPointSearchFailed = false;
            wayInPending = false;
            nextFiringCheck = 0f;
            holdUntil = -1f;
            PositionScorer.Release(this);
            ApproachFinder.Release(this);
        }

        // The firing point for the FiringTarget sensor (valid or an advance point)
        public bool TryGetFiringPoint(out Vector3 point)
        {
            point = firingPoint;
            return hasFiringPoint && perception.HasTarget;
        }

        public bool AcquireRangedToken() => AttackTokens.TryAcquire(perception.Target, this, AttackKind.Ranged, HasClearShot, Pinning ? PinHeadStart : 0f);

        // ---- squad ----

        internal void JoinSquad(EnemySquad squad) => Squad = squad;

        public void LeaveSquad()
        {
            var s = Squad;
            ClearSquad();
            if (s != null) s.Remove(this);
        }

        internal void ClearSquad()
        {
            Squad = null;
            EndTeamOrder();
            SetRole(SquadRole.None, 0);
        }

        internal void SetRole(SquadRole role, int side)
        {
            Role = role;
            FlankSide = side;
            RefreshTactics();
        }

        // Shooting at the target or on the way to do so
        public bool InGunfight => isActiveAndEnabled && RangedAllowed && perception.HasTarget && !insideMinRange;

        // Free to run: has shot at the target, settled, loaded and on its feet
        public bool CanPush => shaken == ShakenReaction.None && hasOpened && UsesCover && (InCover || InFiringArea) && !ranged.NeedsReload && !ranged.IsReloading && !mover.Traversing && !mover.Stunned && !mover.Dodging;

        // Can keep the target's head down while others run
        public bool CanPin => shaken == ShakenReaction.None && !ranged.NeedsReload && !ranged.IsReloading && !mover.Traversing && TargetDistance <= GunReach
                              && (TimeSinceClearShot < PinMemory || HoldsAngle);

        // Run to a closer spot, off to the side it's already on
        internal void OrderPush(float seconds)
        {
            Vector3 threat = perception.BelievedPosition;
            Vector3 center = Squad != null ? Squad.Center : transform.position;
            Vector3 line = Flat(center - threat);
            float off = Vector3.Dot(Flat(transform.position - center), Vector3.Cross(Vector3.up, line.normalized));
            pushSide = Mathf.Abs(off) > 1f ? (off > 0f ? 1 : -1) : FlankSide != 0 ? FlankSide : (GetInstanceID() & 2) == 0 ? 1 : -1;
            pinUntil = 0f;
            pushUntil = Time.time + seconds;
            pushPicked = false;
        }

        internal void OrderPin(float seconds)
        {
            if (shaken != ShakenReaction.None) return;
            pushUntil = 0f;
            pinUntil = Time.time + seconds;
        }

        internal void EndTeamOrder() => pushUntil = pinUntil = 0f;

        // Picks the spot once, then runs there; the push is over on arrival
        private void UpdatePush(float now)
        {
            if (!pushPicked)
            {
                if (!PositionScorer.TryBeginEvaluation()) return;
                pushPicked = true;
                // From cover to cover only, never into the open
                EvaluateCombatCover(now);
                if (!hasCombatCover || Flat(combatCover.Point - transform.position).magnitude < PushMinMove)
                {
                    pushUntil = 0f;
                    return;
                }
                holdUntil = -1f;
                Raise(EnemyDecision.Pushing);
                return;
            }
            if (!hasCombatCover || Flat(transform.position - combatCover.Point).magnitude <= CoverTolerance) pushUntil = 0f;
        }

        // Rank tactics, then the role: leaders push in, suppressors hang back in cover
        private void RefreshTactics()
        {
            var t = Profile != null ? Profile.TacticsFor(Rank) : RankTactics.Neutral;
            if (Role == SquadRole.Leader) t.rangeShift += LeaderRangeShift;
            else if (Role == SquadRole.Suppressor)
            {
                t.rangeShift += SuppressorRangeShift;
                if (t.coverPreference >= 0f) t.coverPreference += SuppressorCoverBias;
            }
            Tactics = t;
        }

        // Members stay within reach of the leader (or the squad's middle without one); the leader is free
        public Leash SquadLeash
        {
            get
            {
                // In an encounter the room keeps the squad together, so members spread across it
                if (Squad == null || Role == SquadRole.None || Role == SquadRole.Leader || HasCombatZone) return default;
                float radius = Squad.Leader == null ? LeaderlessLeash : Role == SquadRole.Flanker ? FlankerLeash : SuppressorLeash;
                return new Leash { Active = true, Anchor = Squad.Anchor, Radius = radius };
            }
        }

        // Flankers favour points off to one side of the target, away from the squad's line
        public Vector3 FlankDirection(Vector3 threat)
        {
            // Whoever isn't waiting for a hidden target goes for another angle too
            bool newAngle = anglePicked && !holdsAngle;
            if (Role != SquadRole.Flanker && !newAngle && !Pushing) return Vector3.zero;
            int side = Pushing ? pushSide : FlankSide != 0 ? FlankSide : (GetInstanceID() & 2) == 0 ? 1 : -1;
            Vector3 d = Flat((Squad != null ? Squad.Center : transform.position) - threat);
            if (d.sqrMagnitude < 0.01f) d = Flat(transform.position - threat);
            if (d.sqrMagnitude < 0.01f) return Vector3.zero;
            return Vector3.Cross(Vector3.up, d.normalized) * side;
        }

        // Leader down: gunners react the way their rank does
        public void OnLeaderLost()
        {
            AddDefensiveness(Rank == EnemyRank.Minor ? 1f : 0.5f);
            Raise(EnemyDecision.LeaderLost);
            Shake(UnityEngine.Random.Range(ShakenDelayMin, ShakenDelayMax));
        }

        private void HandleContact(Vector3 position)
        {
            if (Squad != null) Squad.ShareContact(this, position);
        }

        public void ReleaseRangedToken() => AttackTokens.Release(perception.Target, this, AttackKind.Ranged);

        // ---- events ----

        private void HandlePerceptionChanged()
        {
            bool has = perception.HasTarget;
            if (has && !hadTarget) Raise(EnemyDecision.Spotted);
            else if (!has && hadTarget) Raise(EnemyDecision.LostTarget);
            hadTarget = has;

            if (!has) ReleaseToken();
            if (logState)
                Debug.Log($"[EnemyBrain] {name}: target={perception.HasTarget} lastKnown={perception.HasLastKnown}", this);
            Replan();
        }

        private void HandleHealthChanged(float current, float max)
        {
            bool damaged = lastHealth >= 0f && current < lastHealth - 0.001f && current > 0f;
            float lost = damaged && max > 0f ? (lastHealth - current) / max : 0f;
            lastHealth = current;
            if (!damaged || Profile == null) return;

            AddDefensiveness(Profile.defDamage * lost);
            if (!hurtReacted && max > 0f && current / max < Profile.hurtReactionBelow)
            {
                hurtReacted = true;
                Shake(0f);
            }
            if (perception.HasTarget) TryDodge(Profile.dodgeChanceHit * Tactics.dodgeChanceScale, Vector3.zero);

            // Hit from beyond our reach: don't stand there, close in or move
            if (IsRangedProfile && perception.HasTarget && TargetDistance > ranged.MaxRange)
            {
                AddDefensiveness(Profile.defOutranged);
                nextFiringCheck = 0f;
                Raise(EnemyDecision.Outranged);
            }
        }

        private void HandleFlinched() => Raise(EnemyDecision.Flinched);

        private void HandleDeath()
        {
            ReleaseToken();
            // Straight over the list: an event with every enemy subscribed copies its subscribers on each death and spawn
            for (int i = 0; i < Active.Count; i++) Active[i].HandleAllyDied(this);
            Killed?.Invoke(this);
            if (Squad != null) Squad.MemberDied(this);
            LeaveSquad();
        }

        private void HandleAllyDied(EnemyBrain other)
        {
            if (other == this || Profile == null) return;
            float r = Profile.defAllyDeathRadius;
            if (Flat(other.transform.position - transform.position).sqrMagnitude <= r * r) AddDefensiveness(Profile.defAllyDeath);
        }

        public void ReleaseToken() => AttackTokens.ReleaseAll(this);

        // Cover from the current target, kept until the target can see it again.
        public bool TryGetCover(out Vector3 point)
        {
            point = coverPoint;
            if (!WantsCover || perception.Target == null) return false;

            Vector3 threat = perception.BelievedPosition;
            bool recheck = !hasCover || (Time.time >= nextCoverCheck && !CoverFinder.Hidden(coverPoint, CoverFinder.EyeOf(threat), SizeScale));
            if (recheck)
            {
                nextCoverCheck = Time.time + CoverRecheck;
                var p = Profile;
                // Already fighting from cover that hides us: stay behind it
                if (hasCombatCover && CoverFinder.Hidden(combatCover.Point, CoverFinder.EyeOf(threat), SizeScale))
                    coverPoint = combatCover.Point;
                else if (!CoverFinder.Find(transform.position, threat, p.coverSearchRadius, p.coverMinTargetDistance, this, HasCombatZone, CombatZone, SizeScale, out coverPoint))
                    coverPoint = IntoZone(CoverFinder.AwayFrom(transform.position, threat, p.retreatDistance));
                hasCover = true;
            }
            point = coverPoint;
            return true;
        }

        // ---- setup checks (debug markers) ----

        public static void CollectIssues(GameObject go, EnemyBehaviourProfileSO profile, List<string> issues)
        {
            var nav = go.GetComponent<NavMeshAgent>();
            if (nav == null) issues.Add("No NavMeshAgent");
            else if (Application.isPlaying && nav.isActiveAndEnabled && !nav.isOnNavMesh) issues.Add("Not on the NavMesh");

            if (profile == null) return;
            if (!profile.melee && !profile.kamikaze && !profile.ranged) issues.Add("Profile has no way to attack");
            if (profile.melee && go.GetComponent<EnemyMeleeAttack>() == null) issues.Add("Melee profile, no EnemyMeleeAttack");
            if (profile.ranged)
            {
                var r = go.GetComponent<EnemyRangedAttack>();
                if (r == null) issues.Add("Ranged profile, no EnemyRangedAttack");
                else r.CollectIssues(issues);
                if (go.GetComponentInChildren<EnemyShooterAnimator>() == null) issues.Add("Ranged profile, no EnemyShooterAnimator");
            }
        }

        public void CollectIssues(List<string> issues)
        {
            CollectIssues(gameObject, Profile != null ? Profile : ResolveProfile(), issues);
            if (LastPointSearchFailed) issues.Add("No firing point with sight of the target");
        }

        private static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }

#if UNITY_EDITOR
        private static readonly List<string> gizmoIssues = new List<string>();

        // Edit-time marker: red sphere and the list of setup problems above the enemy
        private void OnDrawGizmos()
        {
            if (Application.isPlaying) return;
            gizmoIssues.Clear();
            var def = GetComponent<EnemyDefinitionApplier>();
            var prof = def != null && def.BehaviourProfile != null ? def.BehaviourProfile : defaultProfile;
            CollectIssues(gameObject, prof, gizmoIssues);
            if (gizmoIssues.Count == 0) return;

            Vector3 top = transform.position + Vector3.up * 2.3f;
            Gizmos.color = new Color(1f, 0.15f, 0.1f, 0.9f);
            Gizmos.DrawSphere(top, 0.15f);
            UnityEditor.Handles.color = Color.red;
            UnityEditor.Handles.Label(top + Vector3.up * 0.2f, string.Join("\n", gizmoIssues));
        }
#endif
    }
}
