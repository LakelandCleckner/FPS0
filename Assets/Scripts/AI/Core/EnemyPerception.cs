using System;
using UnityEngine;
using UnityEngine.AI;
using Combat.Enemies;
using Combat.Spawning;

namespace Combat.AI
{
    // Awareness ladder, lowest to highest.
    public enum CombatStatus { Idle, Searching, LostSight, Visible, Exposed, Danger }

    // What the enemy knows about its target: noticed by sight (cone, or close by in any facing), damage or gunfire.
    // Once engaged, line of sight alone keeps contact. Relentless enemies never lose an engaged target;
    // others lose it after LoseSightGrace out of sight and keep a last known position to search.
    public class EnemyPerception : MonoBehaviour, IPoolable
    {
        [Header("Sight")]
        public float DetectionRange = 25f;
        public float FieldOfViewAngle = 120f;
        [Tooltip("Within this distance the target is noticed whatever way the enemy faces (line of sight still needed).")]
        public float SenseRadius = 10f;
        [Tooltip("Height of the enemy's eyes above its root.")]
        public float EyeHeight = 1.5f;
        [Tooltip("Height on the target the sight ray aims at.")]
        public float TargetAimHeight = 1.2f;
        [Tooltip("Seconds between sight checks.")]
        public float PerceptionInterval = 0.1f;

        [Header("Awareness")]
        [Tooltip("Seconds out of sight before an engaged enemy loses the target and searches (ignored when Relentless).")]
        public float LoseSightGrace = 5f;
        [Tooltip("Engaged enemies chase until the target is dead and never fall back to searching.")]
        public bool Relentless = true;
        [Tooltip("Gunfire within this distance alerts the enemy (m).")]
        public float HearingRadius = 80f;

        [Header("Status")]
        [Tooltip("Exposed: the target's view is within this many degrees of the enemy.")]
        public float ExposedAngle = 35f;
        [Tooltip("Exposed: a visible target this close always counts as seeing the enemy (m).")]
        public float ExposedDistance = 12f;
        [Tooltip("Danger: target within this distance (m).")]
        public float DangerDistance = 2.5f;
        [Tooltip("Danger: seconds after taking damage.")]
        public float DangerTime = 1f;

        // Notices nothing while set (a boss waiting for its fight); cleared when reused
        public bool Asleep { get; set; }

        // Target state
        public Transform Target { get; private set; }
        public bool HasTarget { get; private set; }
        public bool TargetVisible { get; private set; }

        // Search state: where the target was last seen and which way it was heading.
        public bool HasLastKnown { get; private set; }
        public Vector3 LastKnownPosition { get; private set; }
        public Vector3 LastKnownHeading { get; private set; }

        // Awareness, worked out every frame
        public CombatStatus Status { get; private set; }
        public bool TargetSeesMe { get; private set; }
        public bool AimedAt { get; private set; }
        public float LastDamagedTime { get; private set; } = float.NegativeInfinity;

        // Where the enemy thinks the target is: its real position only while visible
        public Vector3 BelievedPosition => TargetVisible && Target != null ? TargetFeet : lastSeenPosition;
        // Where to look and aim: the target while visible, then where it should come out, else where it was last
        public Vector3 AimSpot => !TargetVisible && Watching ? watchPoint : BelievedPosition;
        // Out of sight, but the spot it should come out at is known
        public bool Watching { get; private set; }
        public Vector3 LastSeenVelocity => lastSeenVelocity;
        public Vector3 TargetVelocity => TargetVisible ? currentVelocity : Vector3.zero;
        public float TimeSinceContact => Time.time - lastContactTime;
        public Vector3 EyePosition => transform.position + Vector3.up * EyeHeight;

        // Target's ground point: the player root sits at its controller's centre
        private Vector3 TargetFeet => AITargets.FeetOf(Target);

        // Fired when HasTarget or HasLastKnown flips, so the brain can re-plan straight away.
        public event Action Changed;
        public event Action<CombatStatus> StatusChanged;
        // Our own sight or a hit put the target here (not shared contact)
        public event Action<Vector3> Contact;

        // Shooters see at least as far as their gun reaches
        public float SightRange => ranged != null ? Mathf.Max(DetectionRange, ranged.MaxRange + GunSightMargin) : DetectionRange;
        private const float GunSightMargin = 2f;

        private CombatantHealth health;
        private EnemyRangedAttack ranged;
        private int sightMask;
        private float nextPerception;
        private float lastContactTime = float.NegativeInfinity;

        // Second-hand news only gives a guess: off by a share of the distance, taken now and then, and never over
        // what it saw itself a moment ago. A guess that is still about right is kept, so its plans don't shift.
        private const float SightMemory = 4f;        // seconds it trusts its own eyes over the hunt and noises
        private const float CallMemory = 1.5f;       // the same, over a squadmate that sees the target
        private const float CallInterval = 2f;       // seconds between guesses
        private const float HearInterval = 3f;
        private const float HuntInterval = 4f;
        private const float CallError = 0.1f;        // share of the distance a guess may be off
        private const float HearError = 0.35f;
        private const float HuntError = 0.3f;
        private const float MinError = 2f;           // (m)
        private const float MaxCallError = 6f;
        private const float MaxError = 15f;
        private const float HearAngle = 12f;         // a noise gives the direction within this many degrees
        private const float GuessReached = 3f;       // at its guess and nobody there: takes the next one at once (m)
        private float lastSeenTime = float.NegativeInfinity;
        private float nextGuess;
        private Vector3 lastSeenPosition;
        private Vector3 watchPoint;
        private Vector3 lastSeenVelocity;
        private Vector3 currentVelocity;
        private Transform view;
        private Vector3 previousTargetPosition;
        private float previousSampleTime;
        private float lastHealth = -1f;

        private void Awake()
        {
            health = GetComponent<CombatantHealth>();
            ranged = GetComponent<EnemyRangedAttack>();
            sightMask = LayerMask.GetMask("Default", "Ground", "Player");
        }

        private void OnEnable()
        {
            if (health != null) health.HealthChanged += HandleHealthChanged;
            AINoise.Listen(this);
        }

        private void OnDisable()
        {
            if (health != null) health.HealthChanged -= HandleHealthChanged;
            AINoise.StopListening(this);
        }

        // ---- IPoolable ----

        public void OnSpawn()
        {
            Asleep = false;
            lastContactTime = float.NegativeInfinity;
            lastSeenTime = float.NegativeInfinity;
            nextGuess = 0f;
            lastHealth = -1f;
            LastDamagedTime = float.NegativeInfinity;
            TargetVisible = false;
            TargetSeesMe = false;
            AimedAt = false;
            currentVelocity = lastSeenVelocity = Vector3.zero;
            Watching = false;
            Set(false, false);
            SetStatus(CombatStatus.Idle);
        }

        public void OnDespawn() { }

        // ---- frame ----

        private void Update()
        {
            using var marker = AIProfiling.Perception.Auto();
            var t = AITargets.Player;
            if (t == null) return;

            if (!AITargets.PlayerAlive)
            {
                TargetVisible = false;
                TargetSeesMe = false;
                AimedAt = false;
                Set(false, false);
                SetStatus(CombatStatus.Idle);
                return;
            }

            if (Target != t) { Target = t; previousTargetPosition = AITargets.FeetOf(t); previousSampleTime = Time.time; }

            if (Asleep) return;

            if (Time.time >= nextPerception)
            {
                nextPerception = Time.time + PerceptionInterval;
                Perceive();
                SenseExposure();
            }

            if (HasTarget && !Relentless && Time.time - lastContactTime > LoseSightGrace) LoseTarget();
            SetStatus(WorkOutStatus());
        }

        // Highest rung that applies
        private CombatStatus WorkOutStatus()
        {
            if (HasTarget)
            {
                float d = Target != null ? Flat(TargetFeet - transform.position).magnitude : float.MaxValue;
                if (Time.time - LastDamagedTime <= DangerTime || d <= DangerDistance) return CombatStatus.Danger;
                if (!TargetVisible) return CombatStatus.LostSight;
                return TargetSeesMe ? CombatStatus.Exposed : CombatStatus.Visible;
            }
            return HasLastKnown ? CombatStatus.Searching : CombatStatus.Idle;
        }

        // Whether the target's view covers this enemy; sight is symmetric, so it needs our line of sight too
        private void SenseExposure()
        {
            TargetSeesMe = false;
            AimedAt = false;
            if (!TargetVisible) return;

            if (view == null) view = Camera.main != null ? Camera.main.transform : null;
            Vector3 chest = transform.position + Vector3.up * TargetAimHeight;
            float d = Flat(TargetFeet - transform.position).magnitude;
            if (view == null) { TargetSeesMe = d <= ExposedDistance; return; }

            float angle = Vector3.Angle(view.forward, chest - view.position);
            AimedAt = UnderCrosshair(view, Target) == this;
            TargetSeesMe = angle <= ExposedAngle || d <= ExposedDistance;
        }

        private const float AimRange = 200f;
        private static readonly RaycastHit[] aimHits = new RaycastHit[16];
        private static int aimFrame = -1;
        private static EnemyPerception underCrosshair;

        // One camera ray per frame, shared by every enemy: only the enemy under the crosshair is aimed at
        private static EnemyPerception UnderCrosshair(Transform view, Transform player)
        {
            if (aimFrame == Time.frameCount) return underCrosshair;
            aimFrame = Time.frameCount;
            underCrosshair = null;

            int n = Physics.RaycastNonAlloc(view.position, view.forward, aimHits, AimRange,
                                            Combat.Core.PhysicsLayers.ShotMask(Physics.DefaultRaycastLayers));
            Collider nearest = null;
            float best = float.MaxValue;
            for (int i = 0; i < n; i++)
            {
                var c = aimHits[i].collider;
                if (player != null && c.transform.IsChildOf(player)) continue;
                if (aimHits[i].distance < best) { best = aimHits[i].distance; nearest = c; }
            }
            if (nearest != null) underCrosshair = nearest.GetComponentInParent<EnemyPerception>();
            return underCrosshair;
        }

        private void SetStatus(CombatStatus s)
        {
            if (s == Status) return;
            Status = s;
            StatusChanged?.Invoke(s);
        }

        private static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }

        // One sight check; contact refreshes the last seen data, and noticing engages.
        private void Perceive()
        {
            Vector3 eye = transform.position + Vector3.up * EyeHeight;
            Vector3 aim = TargetFeet + Vector3.up * AITargets.OnBody(TargetAimHeight);
            Vector3 to = aim - eye;
            float distance = to.magnitude;

            SampleTargetVelocity();

            TargetVisible = distance <= SightRange && HasLineOfSight(eye, to, distance);
            if (!TargetVisible) return;

            Vector3 flatTo = to; flatTo.y = 0f;
            Vector3 flatFwd = transform.forward; flatFwd.y = 0f;
            bool inCone = Vector3.Angle(flatFwd, flatTo) <= FieldOfViewAngle * 0.5f;
            bool sensed = distance <= SenseRadius;

            // Once engaged, line of sight alone keeps contact
            if (!inCone && !sensed && !HasTarget) return;

            lastSeenTime = Time.time;
            if (currentVelocity.sqrMagnitude > 0.04f) lastSeenVelocity = currentVelocity;
            MarkContact(TargetFeet);
        }

        // Anything on the target (controller, body, hitboxes) counts; triggers ignored
        private bool HasLineOfSight(Vector3 eye, Vector3 to, float distance)
        {
            if (!Physics.Raycast(eye, to / distance, out var hit, distance, sightMask, QueryTriggerInteraction.Ignore))
                return true;
            return hit.transform == Target || hit.transform.IsChildOf(Target);
        }

        private void SampleTargetVelocity()
        {
            float dt = Time.time - previousSampleTime;
            if (dt <= 0f) return;
            Vector3 v = (TargetFeet - previousTargetPosition) / dt;
            v.y = 0f;
            currentVelocity = v;
            previousTargetPosition = TargetFeet;
            previousSampleTime = Time.time;
        }

        private void MarkContact(Vector3 position)
        {
            lastContactTime = Time.time;
            lastSeenPosition = position;
            Set(true, false);
            Contact?.Invoke(position);
        }

        // A squadmate knows where the target is: engage toward about there
        public void ShareContact(Vector3 position) => TakeHint(position, CallError, MaxCallError, CallMemory, CallInterval);

        // The hunt: roughly where the player is, for an enemy that has nothing better to go on
        public void HintHunt(Vector3 position) => TakeHint(position, HuntError, MaxError, SightMemory, HuntInterval);

        private void TakeHint(Vector3 position, float error, float maxError, float memory, float interval)
        {
            if (!NeedsHint(position, error, maxError, memory, interval, out float off)) return;
            Vector2 r = UnityEngine.Random.insideUnitCircle * off;
            Guess(position + new Vector3(r.x, 0f, r.y), position.y);
        }

        private bool NeedsHint(Vector3 position, float error, float maxError, float memory, float interval, out float off)
        {
            off = 0f;
            if (Asleep || Target == null || !AITargets.PlayerAlive || TargetVisible) return false;
            float now = Time.time;
            off = Mathf.Clamp(Flat(position - transform.position).magnitude * error, MinError, maxError);
            if (HasTarget)
            {
                if (now - lastSeenTime < memory) return false;
                bool reached = Flat(lastSeenPosition - transform.position).magnitude <= GuessReached;
                if (now < nextGuess && !reached) return false;
                if (Flat(position - lastSeenPosition).magnitude <= off)
                {
                    lastContactTime = now;
                    return false;
                }
            }
            nextGuess = now + interval * UnityEngine.Random.Range(0.8f, 1.2f);
            return true;
        }

        private void Guess(Vector3 point, float height)
        {
            point.y = height;
            if (NavMesh.SamplePosition(point, out var hit, 6f, NavMesh.AllAreas)) point = hit.position;
            lastContactTime = Time.time;
            lastSeenPosition = point;
            Set(true, false);
        }

        // About how far and in which direction a noise or a shot came from
        private void GuessFrom(Vector3 position)
        {
            Vector3 to = Flat(position - transform.position);
            to = Quaternion.AngleAxis(UnityEngine.Random.Range(-HearAngle, HearAngle), Vector3.up) * to;
            Guess(transform.position + to * UnityEngine.Random.Range(1f - HearError, 1f + HearError), position.y);
        }

        // Any drop in health means the target hit us: engage and turn toward where it came from, even from behind
        private void HandleHealthChanged(float current, float max)
        {
            bool damaged = lastHealth >= 0f && current < lastHealth - 0.001f && current > 0f;
            lastHealth = current;
            if (damaged) LastDamagedTime = Time.time;
            if (!damaged || Asleep || Target == null || !AITargets.PlayerAlive || TargetVisible) return;
            if (NeedsHint(TargetFeet, HearError, MaxError, CallMemory, CallInterval, out _)) GuessFrom(TargetFeet);
            Contact?.Invoke(lastSeenPosition);
        }

        // Gunfire within hearing range: a rough direction, for one that hasn't seen the target lately
        public void HearNoise(Vector3 position, Transform source)
        {
            if (Asleep || Target == null || !AITargets.PlayerAlive) return;
            Vector3 d = position - transform.position;
            if (d.sqrMagnitude > HearingRadius * HearingRadius) return;
            if (NeedsHint(position, HearError, MaxError, SightMemory, HearInterval, out _)) GuessFrom(position);
        }

        // Out of contact too long: remember where they were, then search there.
        private void LoseTarget()
        {
            Vector3 pos = lastSeenPosition;
            if (NavMesh.SamplePosition(pos, out var hit, 5f, NavMesh.AllAreas)) pos = hit.position;
            else pos.y = transform.position.y;

            LastKnownPosition = pos;
            Vector3 toPos = pos - transform.position; toPos.y = 0f;
            LastKnownHeading = lastSeenVelocity.sqrMagnitude > 0.01f ? lastSeenVelocity.normalized : toPos.normalized;
            Set(false, true);
        }

        // Keep looking and aiming at this spot while the target is hidden
        public void Watch(Vector3 point)
        {
            watchPoint = point;
            Watching = true;
        }

        public void StopWatching() => Watching = false;

        // The search reached the last known position and looked around.
        public void ClearLastKnown() => Set(HasTarget, false);

        private void Set(bool hasTarget, bool hasLastKnown)
        {
            if (hasTarget == HasTarget && hasLastKnown == HasLastKnown) return;
            HasTarget = hasTarget;
            HasLastKnown = hasLastKnown;
            Changed?.Invoke();
        }
    }
}
