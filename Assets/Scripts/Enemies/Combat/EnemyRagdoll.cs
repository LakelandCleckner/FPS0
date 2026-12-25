using System.Collections;
using System.Collections.Generic;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.AI;
using CrashKonijn.Agent.Runtime;
using CrashKonijn.Goap.Runtime;
using Combat.AI;
using Combat.Core;
using Combat.Spawning;
using Enemies.Animation;

namespace Combat.Enemies
{
    // Ragdoll death: AI and animation switch off, hit hulls swap for the bone colliders, the bones fall.
    // Corpses stay until the lifetime or the cap recycles them (sink, then back to the pool).
    [RequireComponent(typeof(CombatantHealth))]
    public class EnemyRagdoll : MonoBehaviour, IPoolable, IPoolParked
    {
        [Header("Corpses")]
        [Tooltip("Seconds a corpse stays before sinking (0 = until the cap recycles it).")]
        [SerializeField] private float lifetime = 0f;
        [Tooltip("Seconds to sink through the floor.")]
        [SerializeField] private float sinkTime = 1f;
        [Tooltip("How far the body sinks (m).")]
        [SerializeField] private float sinkDepth = 1.5f;
        [Tooltip("Most sunk corpses returned to the pool per frame; the rest wait out of sight. 0 = no limit.")]
        [Min(0)] [SerializeField] private int maxReleasesPerFrame = 2;
        [Tooltip("Most corpses that start sinking per frame; the rest stay on the floor until their turn, so the cap can be passed for a moment. 0 = no limit.")]
        [Min(0)] [SerializeField] private int maxSinksPerFrame = 2;

        [Header("Pushes (velocity change, m/s)")]
        [Tooltip("Killing shot.")]
        [SerializeField] private float killPush = 6f;
        [Tooltip("Shot into a corpse.")]
        [SerializeField] private float corpseShotPush = 2.5f;
        [Tooltip("On-kill explosion, at its centre.")]
        [SerializeField] private float explosionPush = 9f;
        [Tooltip("Upward bias of an explosion push.")]
        [SerializeField] private float explosionLift = 0.5f;
        [Tooltip("Most push stacked blasts can give one corpse; refills over half a second.")]
        [Min(0f)] [SerializeField] private float maxBlastPush = 9f;
        [Tooltip("Share of a shot push the rest of the body gets (the struck bone gets all of it).")]
        [Range(0f, 1f)] [SerializeField] private float bodyShare = 0.3f;
        [Tooltip("Share of the enemy's movement speed the body keeps on death.")]
        [Range(0f, 1f)] [SerializeField] private float keepVelocity = 1f;

        [Header("Limbs")]
        [Tooltip("Joint angle limits are widened by this on death (1 = as authored).")]
        [Range(1f, 3f)] [SerializeField] private float jointLimitScale = 1.5f;
        [Tooltip("Angular damping on corpse bones; lower = floppier limbs.")]
        [SerializeField] private float limbAngularDamping = 0.05f;

        [Header("Colliders")]
        [Tooltip("Corpses keep the mesh-fit HB_Hull colliders instead of the simple bone colliders (test: may jitter where hulls overlap).")]
        [SerializeField] private bool hullCorpses = false;

        [Header("Physics cost")]
        [Tooltip("Speculative CCD only on bones at or under Small Bone Mass (head, arms); heavier bones go discrete. Off = every bone gets it.")]
        [SerializeField] private bool ccdSmallBonesOnly = false;
        [Tooltip("Heaviest bone (kg) that keeps speculative CCD when Ccd Small Bones Only is on.")]
        [Min(0f)] [SerializeField] private float smallBoneMass = 1.5f;
        [Tooltip("Solver iterations on corpse bones. 0 = each body's own (project default).")]
        [Range(0, 20)] [SerializeField] private int corpseSolverIterations = 0;
        [Tooltip("How still a corpse bone must be to fall asleep; higher sleeps sooner, too high stops limbs mid-settle. 0 = project default.")]
        [Range(0f, 0.2f)] [SerializeField] private float corpseSleepThreshold = 0.03f;

        [Header("Extra components to switch off on death")]
        [SerializeField] private Behaviour[] extraDisable;

        public bool IsDead { get; private set; }
        // Past this the oldest corpse sinks and returns to the pool; the player's choice
        public static int MaxCorpses => Mathf.RoundToInt(GameSettings.BodiesKept.Value);

        // Corpses lying on the floor right now (stress test readout)
        public static int CorpseCount => corpses.Count;

        // Every corpse straight back to its pool (stress suite, between runs)
        public static void ReleaseAllCorpses()
        {
            for (int i = corpses.Count - 1; i >= 0; i--)
            {
                var c = corpses[i];
                corpses.RemoveAt(i);
                if (c == null) continue;
                if (c.adapter != null) c.adapter.Release();
                else Destroy(c.gameObject);
            }
        }

        private const float BlastMemory = 0.2f;
        private const float BlastRefillTime = 0.5f;
        private const float BlastReachScale = 1.2f;

        private static readonly List<EnemyRagdoll> corpses = new List<EnemyRagdoll>();
        private static readonly List<(Vector3 centre, float radius, float time)> blasts
            = new List<(Vector3, float, float)>();

        // Parts of AI.RagdollDeath, and the freeze when a corpse starts sinking
        private static readonly ProfilerMarker DisableMarker = new ProfilerMarker("AI.RagdollDeath.Disable");
        private static readonly ProfilerMarker CollidersMarker = new ProfilerMarker("AI.RagdollDeath.Colliders");
        private static readonly ProfilerMarker BodiesMarker = new ProfilerMarker("AI.RagdollDeath.Bodies");
        private static readonly ProfilerMarker BlastsMarker = new ProfilerMarker("AI.RagdollDeath.Blasts");
        private static readonly ProfilerMarker SinkMarker = new ProfilerMarker("AI.RagdollSink");

        // Turns handed out per frame, shared by every corpse
        private struct FrameSlots
        {
            private int frame, used;

            public bool Take(int limit)
            {
                if (limit <= 0) return true;
                if (Time.frameCount != frame) { frame = Time.frameCount; used = 0; }
                if (used >= limit) return false;
                used++;
                return true;
            }
        }

        private static FrameSlots releaseSlots;
        private static FrameSlots sinkSlots;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            corpses.Clear();
            blasts.Clear();
            releaseSlots = default;
            sinkSlots = default;
            GameSettings.BodiesKept.Changed -= SinkPastCap;
            GameSettings.BodiesKept.Changed += SinkPastCap;
        }

        private struct ColliderState { public Collider col; public bool enabled; public bool trigger; public int layer; }
        private struct BoneState { public Transform t; public Vector3 pos; public Quaternion rot; }

        private CombatantHealth health;
        private EnemyPoolAdapter adapter;
        private NavMeshAgent nav;
        private Animator animator;
        private readonly List<Behaviour> disableOnDeath = new List<Behaviour>();
        private readonly List<bool> wasEnabled = new List<bool>();

        private Rigidbody[] bodies;
        private bool[] bodyKinematic;
        private RigidbodyInterpolation[] bodyInterp;
        private CollisionDetectionMode[] bodyDetection;
        private CollisionDetectionMode[] corpseDetection;
        private ColliderState[] ragdollColliders;
        private ColliderState[] hitColliders;
        private bool usingHulls;
        private BoneState[] bones;
        private struct JointState { public CharacterJoint j; public SoftJointLimit low, high, s1, s2; }
        private JointState[] joints;
        private Transform hips;
        private int corpseLayer;
        private Coroutine lifeRoutine;
        // Waiting for a turn to sink; still an ordinary corpse until then
        private bool sinkQueued;
        private bool sinking;

        // Blast push this corpse can still take (m/s), and when it was last refilled
        private float blastPushLeft;
        private float blastRefillAt;

        private void Awake()
        {
            health = GetComponent<CombatantHealth>();
            adapter = GetComponent<EnemyPoolAdapter>();
            nav = GetComponent<NavMeshAgent>();
            animator = GetComponentInChildren<Animator>(true);

            // Order matters: a link crossing first (it hands the agent back as it stops), AI, then movement,
            // then the agent and animation
            Add(GetComponent<EnemyTraversal>());
            Add(GetComponent<EnemyBrain>());
            Add(GetComponent<EnemyPerception>());
            Add(GetComponent<GoapActionProvider>());
            Add(GetComponent<AgentBehaviour>());
            Add(GetComponent<EnemyMover>());
            Add(GetComponent<EnemyMeleeAttack>());
            Add(GetComponent<EnemyRangedAttack>());
            Add(GetComponentInChildren<EnemyShooterAnimator>(true));
            Add(GetComponent<AlienZombieBaseLocomotionAnimator>());
            Add(GetComponent<EnemyHitReaction>());
            if (extraDisable != null) foreach (var b in extraDisable) Add(b);
            Add(nav);
            Add(animator);

            corpseLayer = LayerMask.NameToLayer(PhysicsLayers.Corpse);
            CacheRig();
            PrepareBones();
        }

#if UNITY_EDITOR
        // Limb and CCD values edited in Play mode reach the bones straight away
        private void OnValidate()
        {
            if (Application.isPlaying && bodies != null && joints != null) PrepareBones();
        }
#endif

        private void Add(Behaviour b)
        {
            if (b != null && b != this && !disableOnDeath.Contains(b)) disableOnDeath.Add(b);
        }

        // Bone bodies (not the root's), their own colliders, and every other collider (hulls, blocker)
        private void CacheRig()
        {
            var rbList = new List<Rigidbody>();
            foreach (var rb in GetComponentsInChildren<Rigidbody>(true))
                if (rb.gameObject != gameObject) rbList.Add(rb);
            bodies = rbList.ToArray();
            bodyKinematic = new bool[bodies.Length];
            bodyInterp = new RigidbodyInterpolation[bodies.Length];
            bodyDetection = new CollisionDetectionMode[bodies.Length];
            corpseDetection = new CollisionDetectionMode[bodies.Length];
            for (int i = 0; i < bodies.Length; i++)
            {
                bodyKinematic[i] = bodies[i].isKinematic;
                bodyInterp[i] = bodies[i].interpolation;
                bodyDetection[i] = bodies[i].collisionDetectionMode;
            }

            var ragdoll = new List<ColliderState>();
            var others = new List<ColliderState>();
            var boneList = new List<BoneState>();
            foreach (var rb in bodies)
            {
                boneList.Add(new BoneState { t = rb.transform, pos = rb.transform.localPosition, rot = rb.transform.localRotation });
                if (hips == null && rb.GetComponent<Joint>() == null) hips = rb.transform;
            }
            bones = boneList.ToArray();

            var jointList = new List<JointState>();
            foreach (var j in GetComponentsInChildren<CharacterJoint>(true))
                jointList.Add(new JointState { j = j, low = j.lowTwistLimit, high = j.highTwistLimit, s1 = j.swing1Limit, s2 = j.swing2Limit });
            joints = jointList.ToArray();

            foreach (var c in GetComponentsInChildren<Collider>(true))
            {
                var s = new ColliderState { col = c, enabled = c.enabled, trigger = c.isTrigger, layer = c.gameObject.layer };
                // Any collider under a bone body except the hit hulls (attachedRigidbody is null while disabled)
                var body = c.GetComponentInParent<Rigidbody>(true);
                bool isRagdoll = body != null && System.Array.IndexOf(bodies, body) >= 0 && !IsHull(c.transform);
                if (isRagdoll) ragdoll.Add(s); else others.Add(s);
            }
            ragdollColliders = ragdoll.ToArray();
            hitColliders = others.ToArray();

            if (bodies.Length == 0)
                Debug.LogWarning($"[EnemyRagdoll] {name}: no bone Rigidbodies found; corpse will just stand.", this);

            foreach (var rb in bodies)
            {
                bool has = false;
                foreach (var s in ragdollColliders)
                    if (s.col.GetComponentInParent<Rigidbody>(true) == rb) { has = true; break; }
                if (!has)
                    Debug.LogWarning($"[EnemyRagdoll] {name}: bone '{rb.name}' has no ragdoll collider; shots pass through it.", rb);
            }
        }

        // Corpse values that do nothing while the bones are kinematic, so they are set once and kept through pooling
        private void PrepareBones()
        {
            for (int i = 0; i < bodies.Length; i++)
            {
                var rb = bodies[i];
                rb.angularDamping = limbAngularDamping;
                // Stops small fast parts (the head) tunnelling into the floor
                bool ccd = !ccdSmallBonesOnly || rb.mass <= smallBoneMass;
                corpseDetection[i] = ccd ? CollisionDetectionMode.ContinuousSpeculative : CollisionDetectionMode.Discrete;
            }

            // Looser joints so limbs swing further
            foreach (var js in joints)
            {
                js.j.lowTwistLimit = Scaled(js.low);
                js.j.highTwistLimit = Scaled(js.high);
                js.j.swing1Limit = Scaled(js.s1);
                js.j.swing2Limit = Scaled(js.s2);
            }
        }

        private bool IsHull(Transform t)
        {
            for (; t != null && t != transform; t = t.parent)
                if (t.name.StartsWith("HB_Hull")) return true;
            return false;
        }

        private void OnEnable()
        {
            if (health != null) health.OnDeath += HandleDeath;
        }

        private void OnDisable()
        {
            if (health != null) health.OnDeath -= HandleDeath;
            corpses.Remove(this);
        }

        // ===== Death =====

        // Warm-up only: the ragdoll swap without a death, so nothing is awarded. Releasing it to the pool undoes it.
        public void Rehearse() => HandleDeath();

        private void HandleDeath()
        {
            if (IsDead) return;
            using var marker = AIProfiling.Ragdoll.Auto();
            IsDead = true;

            Vector3 inherited = nav != null && nav.enabled ? nav.velocity * keepVelocity : Vector3.zero;

            using (DisableMarker.Auto()) SwitchOffLiving();
            using (CollidersMarker.Auto()) SwapColliders();
            using (BodiesMarker.Auto()) FreeBones(inherited);
            using (BlastsMarker.Auto()) TakeRecentBlasts();

            corpses.Add(this);
            SinkPastCap();

            if (lifetime > 0f) lifeRoutine = StartCoroutine(Lifetime());
        }

        private void SwitchOffLiving()
        {
            wasEnabled.Clear();
            foreach (var b in disableOnDeath)
            {
                wasEnabled.Add(b.enabled);
                b.enabled = false;
            }
        }

        // Hit hulls off, bone colliders on
        private void SwapColliders()
        {
            // Read at death so it can be flipped in Play mode
            usingHulls = hullCorpses;
            foreach (var s in hitColliders)
            {
                bool keep = usingHulls && s.enabled && IsHull(s.col.transform);
                if (keep && corpseLayer >= 0) s.col.gameObject.layer = corpseLayer;
                s.col.enabled = keep;
            }
            if (usingHulls) return;
            foreach (var s in ragdollColliders)
            {
                if (corpseLayer >= 0) s.col.gameObject.layer = corpseLayer;
                if (s.trigger) s.col.isTrigger = false;
                s.col.enabled = true;
            }
        }

        private void FreeBones(Vector3 inherited)
        {
            for (int i = 0; i < bodies.Length; i++)
            {
                var rb = bodies[i];
                rb.isKinematic = false;
                rb.interpolation = RigidbodyInterpolation.Interpolate;
                if (corpseDetection[i] != bodyDetection[i]) rb.collisionDetectionMode = corpseDetection[i];
                // Set on every death: not saved with the body, so pooling may reset them
                if (corpseSolverIterations > 0) rb.solverIterations = corpseSolverIterations;
                if (corpseSleepThreshold > 0f) rb.sleepThreshold = corpseSleepThreshold;
                rb.linearVelocity = inherited;
                rb.angularVelocity = Vector3.zero;
            }
        }

        // Thrown by any on-kill blast that just went off (the blast's own kills resolve after it)
        private void TakeRecentBlasts()
        {
            ResetBlastPush();
            float now = Time.time;
            // Oldest first, so the expired ones are at the front
            int expired = 0;
            while (expired < blasts.Count && now - blasts[expired].time > BlastMemory) expired++;
            if (expired > 0) blasts.RemoveRange(0, expired);
            foreach (var b in blasts)
                if ((transform.position - b.centre).sqrMagnitude <= b.radius * b.radius) ApplyBlast(b.centre, b.radius);
        }

        // Queues the oldest corpses past the cap; one that gets its turn at once leaves the list here
        private static void SinkPastCap()
        {
            int i = 0;
            for (int over = corpses.Count - MaxCorpses; over > 0; over--)
            {
                var c = corpses[i];
                c.BeginSink();
                if (i < corpses.Count && corpses[i] == c) i++;
            }
        }

        private IEnumerator Lifetime()
        {
            yield return new WaitForSeconds(lifetime);
            lifeRoutine = null;
            BeginSink();
        }

        private void BeginSink()
        {
            if (sinkQueued || sinking) return;
            if (!isActiveAndEnabled) { corpses.Remove(this); return; }
            sinkQueued = true;
            if (lifeRoutine != null) { StopCoroutine(lifeRoutine); lifeRoutine = null; }
            StartCoroutine(Sink());
        }

        // Wait for a turn, freeze the body, slide it down through the floor, then go home
        private IEnumerator Sink()
        {
            // Many deaths at once push as many old corpses out; freezing them all would land in the same frame
            while (!sinkSlots.Take(maxSinksPerFrame)) yield return null;
            sinking = true;
            corpses.Remove(this);
            using (SinkMarker.Auto()) Freeze();

            if (hips != null && sinkTime > 0f)
            {
                Vector3 start = hips.position;
                for (float t = 0f; t < sinkTime; t += Time.deltaTime)
                {
                    hips.position = start + Vector3.down * (sinkDepth * t / sinkTime);
                    yield return null;
                }
            }

            // A chain's corpses sink together; spread their pool returns so the resets don't land in one frame
            while (!releaseSlots.Take(maxReleasesPerFrame)) yield return null;
            if (adapter != null) adapter.Release();
            else Destroy(gameObject);
        }

        private void Freeze()
        {
            foreach (var rb in bodies)
            {
                // Moved by script from here, so smoothing its physics motion is wasted
                rb.interpolation = RigidbodyInterpolation.None;
                rb.isKinematic = true;
            }
            foreach (var s in ragdollColliders) s.col.enabled = false;
            if (usingHulls) foreach (var s in hitColliders) s.col.enabled = false;
        }

        // ===== Pushes =====

        // Called by the resolver for a direct hit on a dead enemy: the killing shot, or a shot into a corpse
        public static void PushFromHit(HitContext ctx, bool killingShot)
        {
            if (ctx == null || ctx.Source != HitSource.Direct) return;
            var target = ctx.Target as Component;
            if (target == null) return;
            var ragdoll = target.GetComponent<EnemyRagdoll>();
            if (ragdoll == null || !ragdoll.IsDead || ragdoll.sinking) return;

            Vector3 from;
            if (ctx.Shot.HasOrigin) from = ctx.Shot.Origin;
            else if (ctx.Attacker is Component a) from = a.transform.position;
            else return;

            Vector3 dir = ctx.HitPoint - from;
            if (dir.sqrMagnitude < 0.0001f) return;

            float amount = (killingShot ? ragdoll.killPush : ragdoll.corpseShotPush) * ctx.Shot.DamageScale;
            ragdoll.Push(ctx.HitPoint, dir.normalized * amount);
        }

        // Pushes every corpse in the radius, and remembers the blast for enemies it kills a moment later
        public static void Blast(Vector3 centre, float radius)
        {
            if (radius <= 0f) return;
            blasts.Add((centre, radius, Time.time));

            float r2 = radius * radius;
            for (int i = corpses.Count - 1; i >= 0; i--)
            {
                var c = corpses[i];
                if (c == null || c.sinking) continue;
                if ((c.transform.position - centre).sqrMagnitude <= r2) c.ApplyBlast(centre, radius);
            }
        }

        private void Push(Vector3 point, Vector3 velocityChange)
        {
            Rigidbody struck = null;
            float best = float.MaxValue;
            foreach (var rb in bodies)
            {
                float d = (rb.worldCenterOfMass - point).sqrMagnitude;
                if (d < best) { best = d; struck = rb; }
            }

            // Struck bone is pushed at the hit point, so the limb spins about its joint
            foreach (var rb in bodies)
            {
                if (rb == struck) rb.AddForceAtPosition(velocityChange, point, ForceMode.VelocityChange);
                else rb.AddForce(velocityChange * bodyShare, ForceMode.VelocityChange);
            }
        }

        private SoftJointLimit Scaled(SoftJointLimit l)
        {
            l.limit = Mathf.Clamp(l.limit * jointLimitScale, -177f, 177f);
            return l;
        }

        // The one place blasts push a corpse: scaled to what is left of its allowance
        private void ApplyBlast(Vector3 centre, float radius)
        {
            float now = Time.time;
            blastPushLeft = Mathf.Min(maxBlastPush, blastPushLeft + maxBlastPush * (now - blastRefillAt) / BlastRefillTime);
            blastRefillAt = now;
            if (blastPushLeft <= 0f) return;

            float reach = radius * BlastReachScale;
            float push = StrongestPush(centre, reach);
            if (push <= 0f) return;

            float scale = Mathf.Min(1f, blastPushLeft / push);
            blastPushLeft -= push * scale;
            foreach (var rb in bodies)
                rb.AddExplosionForce(explosionPush * scale, centre, reach, explosionLift, ForceMode.VelocityChange);
        }

        // Push the nearest bone gets from a blast, falling off to nothing at its reach
        private float StrongestPush(Vector3 centre, float reach)
        {
            float best = float.MaxValue;
            foreach (var rb in bodies)
                best = Mathf.Min(best, (rb.worldCenterOfMass - centre).sqrMagnitude);
            return explosionPush * Mathf.Clamp01(1f - Mathf.Sqrt(best) / reach);
        }

        private void ResetBlastPush()
        {
            blastPushLeft = maxBlastPush;
            blastRefillAt = Time.time;
        }

        // ===== Pool =====

        // Bodies and colliders restored before the pool deactivates; AI and animation wait for OnParked
        public void OnDespawn()
        {
            if (!IsDead) return;
            StopAllCoroutines();
            lifeRoutine = null;
            corpses.Remove(this);

            for (int i = 0; i < bodies.Length; i++)
            {
                var rb = bodies[i];
                if (!rb.isKinematic)
                {
                    rb.linearVelocity = Vector3.zero;
                    rb.angularVelocity = Vector3.zero;
                }
                rb.isKinematic = bodyKinematic[i];
                rb.interpolation = bodyInterp[i];
                rb.collisionDetectionMode = bodyDetection[i];
            }

            foreach (var b in bones) b.t.SetLocalPositionAndRotation(b.pos, b.rot);
            foreach (var s in ragdollColliders) { s.col.enabled = s.enabled; s.col.isTrigger = s.trigger; s.col.gameObject.layer = s.layer; }
            foreach (var s in hitColliders) { s.col.enabled = s.enabled; s.col.gameObject.layer = s.layer; }

            IsDead = false;
            sinkQueued = false;
            sinking = false;
        }

        // Switched back on while inactive, so AI and animation start once, at the next spawn
        public void OnParked()
        {
            for (int i = 0; i < wasEnabled.Count; i++)
                disableOnDeath[i].enabled = wasEnabled[i];
            wasEnabled.Clear();
        }

        public void OnSpawn()
        {
            IsDead = false;
            sinkQueued = false;
            sinking = false;
            ResetBlastPush();
        }
    }
}
