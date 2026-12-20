using System.Collections;
using UnityEngine;
using UnityEngine.AI;
using Combat.Runs;
using Combat.Spawning;

namespace Combat.AI
{
    // Crosses NavMesh links and plays map entries with the Traverse animator states.
    // Drop: step off the edge (root motion), fly an arc to the bottom in the fall pose, land, hand back to the agent.
    // Tall drops hang from the lip and let go instead of stepping off. Up-links: jump up, grab the edge, pull up
    // (a quick braced pull-up for low ledges, a free-hang climb for taller ones). Climb entry: pull up over a lip into view.
    // Without the Traverse states the enemy still crosses, sliding along the arc with no clips.
    // Runs late so its facing wins over anything that turns the enemy toward its target during a crossing.
    [DefaultExecutionOrder(1000)]
    [RequireComponent(typeof(NavMeshAgent))]
    public class EnemyTraversal : MonoBehaviour, IPoolable
    {
        [Header("Heights")]
        [Tooltip("Drops this tall or more land with Hard Land instead of Land (m).")]
        [SerializeField, Min(0f)] private float hardLandHeight = 4f;
        [Tooltip("Drops this tall or more hang from the lip and let go instead of stepping off (m). Off by default (100):\n" +
                 "Jumping To Hanging hangs facing out from the wall, which reads as floating. Needs a turn-to-wall clip.")]
        [SerializeField, Min(0f)] private float hangDropHeight = 100f;
        [Tooltip("Links that drop less than this (or go up) are walked across in a straight line (m).")]
        [SerializeField, Min(0f)] private float minDrop = 0.5f;

        [Header("Step off")]
        [Tooltip("Point in Step Off (0-1) where the feet leave the edge and the fall starts.")]
        [SerializeField, Range(0.05f, 1f)] private float leaveAt = 0.42f;
        [Tooltip("Point in Hang Drop (0-1) where the hands let go of the lip.")]
        [SerializeField, Range(0.05f, 1f)] private float letGoAt = 0.9f;

        [Header("Fall")]
        [SerializeField, Min(1f)] private float gravity = 9.81f;
        [Tooltip("Upward speed when the fall starts, for a small hop off the edge (m/s).")]
        [SerializeField, Min(0f)] private float hopSpeed = 1f;

        [Header("Land")]
        [Tooltip("Point in Land and Hard Land (0-1) where control goes back to the agent.")]
        [SerializeField, Range(0.1f, 1f)] private float landExitAt = 0.8f;

        [Header("Climb up")]
        [Tooltip("Up-links this tall or less use Climb Low (quick braced pull-up); taller use Climb Up (m).")]
        [SerializeField, Min(0f)] private float lowClimbMax = 1.6f;
        [Tooltip("Point in Jump Up (0-1) where the hands reach the edge and the pull-up starts.")]
        [SerializeField, Range(0.05f, 1f)] private float grabAt = 0.7f;

        [Header("Climb entry")]
        [Tooltip("Height of the hands above the root at the start of Climb Up: the lip sits this far above the root (m).")]
        [SerializeField] private float climbLipHeight = 2.3f;
        [Tooltip("Gap between the root and the wall at the start of Climb Up (m).")]
        [SerializeField] private float climbWallGap = 0.35f;
        [Tooltip("Window in Climb Up and Climb Low (0-1) over which the root is pulled onto the top point.")]
        [SerializeField] private Vector2 climbMatch = new Vector2(0.15f, 0.9f);

        [Header("Edges")]
        [Tooltip("How far back from the edge it stands to step off, and how far onto the top it pulls up (m).")]
        [SerializeField, Min(0f)] private float edgeInset = 0.3f;

        [Header("Debug")]
        [Tooltip("Log each link crossing and whether the Traverse states were found.")]
        [SerializeField] private bool logCrossings = true;

        [Header("Blends")]
        [SerializeField, Min(0f)] private float blendIn = 0.15f;
        [SerializeField, Min(0f)] private float blendOut = 0.25f;
        [Tooltip("Longest any single clip phase may run before giving up on it (s).")]
        [SerializeField, Min(0.5f)] private float phaseTimeout = 6f;
        [Tooltip("Longest a whole crossing may take; past this the enemy is put at the link end and carries on (s).")]
        [SerializeField, Min(1f)] private float crossingTimeout = 15f;

        private static readonly int StepOffHash = Animator.StringToHash("Base Layer.Traverse.Step Off");
        private static readonly int FallHash = Animator.StringToHash("Base Layer.Traverse.Fall");
        private static readonly int LandHash = Animator.StringToHash("Base Layer.Traverse.Land");
        private static readonly int HardLandHash = Animator.StringToHash("Base Layer.Traverse.Hard Land");
        private static readonly int HangDropHash = Animator.StringToHash("Base Layer.Traverse.Hang Drop");
        private static readonly int ClimbUpHash = Animator.StringToHash("Base Layer.Traverse.Climb Up");
        private static readonly int ClimbLowHash = Animator.StringToHash("Base Layer.Traverse.Climb Low");
        private static readonly int JumpUpHash = Animator.StringToHash("Base Layer.Traverse.Jump Up");

        private NavMeshAgent nav;
        private EnemyMover mover;
        private Animator animator;
        private bool hasStates;
        private bool rootMotion;
        private Coroutine running;
        private int resumeHash;
        private float[] layerWeights;
        private bool holdFacing;
        private Quaternion facing;
        private float startedAt;
        private Vector3 linkEnd;
        private bool onLink;
        private bool heldAgent;

        public bool Busy => running != null;

        private void Awake()
        {
            nav = GetComponent<NavMeshAgent>();
            mover = GetComponent<EnemyMover>();
            animator = GetComponentInChildren<Animator>();
            nav.autoTraverseOffMeshLink = false;
            if (animator != null)
            {
                var relay = animator.GetComponent<TraversalRootMotion>();
                if (relay == null) relay = animator.gameObject.AddComponent<TraversalRootMotion>();
                relay.Owner = this;
            }
        }

        private void OnDisable() => Stop();

        public void OnSpawn() => Stop();
        public void OnDespawn() => Stop();

        private void Update()
        {
            if (running == null && nav.isActiveAndEnabled && nav.isOnOffMeshLink)
                running = StartCoroutine(CrossLink());
            else if (running != null && Time.time - startedAt > crossingTimeout) GiveUp();

            // Melee arms and hit reactions set their layer weights every frame; keep them off over the clips
            // (this runs after them: late execution order)
            if (running != null && hasStates && animator != null)
                for (int i = 1; i < animator.layerCount; i++) animator.SetLayerWeight(i, 0f);
        }

        // Other systems turn the enemy toward its target every frame; hold the traversal's facing over them
        private void LateUpdate()
        {
            if (running != null && holdFacing) transform.rotation = facing;
        }

        // A crossing that never finished: drop it at the link end so it can't stay stuck
        private void GiveUp()
        {
            Debug.LogWarning($"[EnemyTraversal] {name} crossing took over {crossingTimeout:F0} s; putting it at the link end.", this);
            bool link = onLink;
            Vector3 end = linkEnd;
            Stop();
            if (link && nav.isActiveAndEnabled)
            {
                transform.position = end;
                if (nav.isOnOffMeshLink) nav.CompleteOffMeshLink();
                nav.Warp(end);
            }
        }

        // ---- entries ----

        // Plays an entry for a freshly spawned enemy: climb up over the lip, or step off the top and drop.
        // False when the entry has no start point (the enemy just stays where it spawned).
        public bool PlayEntry(EntryMarker entry)
        {
            if (entry == null || entry.Start == null || !isActiveAndEnabled) return false;
            Stop();
            running = StartCoroutine(entry.Kind == EntryKind.Climb
                ? ClimbEntry(entry.Start.position, entry.transform.position)
                : DropEntry(entry.Start.position, entry.transform.position));
            return true;
        }

        // ---- sequences ----

        private IEnumerator CrossLink()
        {
            Vector3 start = transform.position;
            Vector3 end = nav.currentOffMeshLinkData.endPos;
            linkEnd = end;
            onLink = true;
            Begin();
            float drop = start.y - end.y;
            if (logCrossings)
                Debug.Log($"[EnemyTraversal] {name} crossing a link, {(drop >= 0f ? "drop" : "rise")} {Mathf.Abs(drop):F1} m, " +
                          (hasStates ? "with clips" : animator == null ? "no Animator found" : "no Traverse states on " +
                          (animator.runtimeAnimatorController != null ? animator.runtimeAnimatorController.name : "no controller")), this);
            if (drop <= -minDrop)
            {
                yield return ClimbLink(end, -drop);
                if (nav.isActiveAndEnabled && nav.isOnOffMeshLink) nav.CompleteOffMeshLink();
                Finish();
                yield break;
            }
            if (drop < minDrop) yield return Walk(start, end);
            else yield return Drop(end);
            if (nav.isActiveAndEnabled && nav.isOnOffMeshLink) nav.CompleteOffMeshLink();
            yield return LandAndRecover(drop);
            Finish();
        }

        private IEnumerator DropEntry(Vector3 top, Vector3 end)
        {
            nav.enabled = false;
            transform.SetPositionAndRotation(top, Flat(end - top, transform.rotation));
            Begin();
            yield return Drop(end);
            nav.enabled = true;
            nav.Warp(end);
            yield return LandAndRecover(top.y - end.y);
            Finish();
        }

        private IEnumerator ClimbEntry(Vector3 lip, Vector3 end)
        {
            nav.enabled = false;
            Quaternion face = Flat(end - lip, transform.rotation);
            Vector3 root = lip - Vector3.up * climbLipHeight - face * Vector3.forward * climbWallGap;
            transform.SetPositionAndRotation(root, face);
            Begin();
            facing = face;
            holdFacing = true;
            if (hasStates) yield return PullUp(ClimbUpHash, end, face, 0f);
            else yield return Walk(root, end);
            transform.position = end;
            nav.enabled = true;
            nav.Warp(end);
            Finish();
        }

        // Up-link: face the wall, jump to grab the edge, pull up onto the top point
        private IEnumerator ClimbLink(Vector3 end, float rise)
        {
            Quaternion face = Flat(end - transform.position, transform.rotation);
            yield return Turn(face);
            Vector3 dir = face * Vector3.forward;
            // Link ends sit back from the wall (the NavMesh stops short of it): walk up to the wall first,
            // climb onto the lip, then walk the rest of the way to the link end
            Vector3 lipTop = end;
            if (FindStep(transform.position, end, out var wall))
            {
                yield return Walk(transform.position, wall - dir * climbWallGap);
                lipTop = new Vector3(wall.x, end.y, wall.z) + dir * edgeInset;
            }
            if (hasStates)
            {
                Play(JumpUpHash, blendIn);
                yield return Until(JumpUpHash, grabAt);
                yield return PullUp(rise <= lowClimbMax ? ClimbLowHash : ClimbUpHash, lipTop, face, 0.1f);
                transform.position = lipTop;
            }
            yield return Walk(transform.position, end);
        }

        // Plays a pull-up with root motion, bending it so the root finishes on the top point
        private IEnumerator PullUp(int stateHash, Vector3 end, Quaternion face, float blend)
        {
            Play(stateHash, blend);
            SetRootMotion(true);
            yield return null;
            bool matched = false;
            for (float t = 0f; t < phaseTimeout; t += Time.deltaTime)
            {
                var s = animator.GetCurrentAnimatorStateInfo(0);
                if (s.fullPathHash == stateHash)
                {
                    if (!matched && !animator.IsInTransition(0) && s.normalizedTime < climbMatch.y)
                    {
                        animator.MatchTarget(end, face, AvatarTarget.Root, new MatchTargetWeightMask(Vector3.one, 0f),
                            Mathf.Max(climbMatch.x, s.normalizedTime), climbMatch.y);
                        matched = true;
                    }
                    if (s.normalizedTime >= 0.97f) break;
                }
                yield return null;
            }
            SetRootMotion(false);
        }

        // Step off (or hang and let go), then the airborne arc down to the end point
        private IEnumerator Drop(Vector3 end)
        {
            Quaternion face = Flat(end - transform.position, transform.rotation);
            yield return Turn(face);
            float drop = transform.position.y - end.y;
            // Walk up to the edge first: the link starts back from it, where the NavMesh stops
            if (FindStep(transform.position, end, out var edge))
                yield return Walk(transform.position, edge - face * Vector3.forward * edgeInset);

            if (hasStates)
            {
                SetRootMotion(true);
                if (drop >= hangDropHeight)
                {
                    Play(HangDropHash, blendIn);
                    yield return Until(HangDropHash, letGoAt);
                }
                else
                {
                    Play(StepOffHash, blendIn);
                    yield return Until(StepOffHash, leaveAt);
                }
                SetRootMotion(false);
                Play(FallHash, blendIn);
            }

            // Ballistic arc: small hop up, gravity down, constant speed across
            Vector3 from = transform.position;
            float h = from.y - end.y;
            float v = hopSpeed;
            float time = (v + Mathf.Sqrt(v * v + 2f * gravity * Mathf.Max(0f, h))) / gravity;
            time = Mathf.Max(0.1f, time);
            Vector3 across = end - from;
            across.y = 0f;
            for (float t = 0f; t < time; t += Time.deltaTime)
            {
                Vector3 p = from + across * (t / time);
                p.y = from.y + v * t - 0.5f * gravity * t * t;
                transform.position = p;
                yield return null;
            }
            transform.position = end;
        }

        private IEnumerator LandAndRecover(float drop)
        {
            if (!hasStates) yield break;
            int land = drop >= hardLandHeight ? HardLandHash : LandHash;
            Play(land, 0.05f);
            yield return Until(land, landExitAt);
        }

        // No clips: move straight across
        private IEnumerator Walk(Vector3 from, Vector3 to)
        {
            float speed = Mathf.Max(1f, nav.speed);
            float time = Mathf.Max(0.1f, Vector3.Distance(from, to) / speed);
            for (float t = 0f; t < time; t += Time.deltaTime)
            {
                transform.position = Vector3.Lerp(from, to, t / time);
                yield return null;
            }
            transform.position = to;
        }

        // Turns to face down the link, then holds that facing (LateUpdate) for the rest of the crossing
        private IEnumerator Turn(Quaternion face)
        {
            float speed = Mathf.Max(180f, nav.angularSpeed);
            Quaternion from = transform.rotation;
            float time = Mathf.Min(0.5f, Quaternion.Angle(from, face) / speed);
            holdFacing = true;
            for (float t = 0f; t < time; t += Time.deltaTime)
            {
                facing = Quaternion.Slerp(from, face, t / time);
                yield return null;
            }
            facing = face;
        }

        // Waits until the state is playing and past this point
        private IEnumerator Until(int stateHash, float normalized)
        {
            yield return null;
            for (float t = 0f; t < phaseTimeout; t += Time.deltaTime)
            {
                var s = animator.GetCurrentAnimatorStateInfo(0);
                if (s.fullPathHash == stateHash && s.normalizedTime >= normalized) yield break;
                yield return null;
            }
        }

        // ---- start / finish ----

        private void Begin()
        {
            if (mover != null) mover.Traversing = true;
            startedAt = Time.time;
            holdFacing = false;
            // The agent writes its own position onto the body every frame, which would undo the root motion and
            // the arc: take position away from it for the crossing (given back, at the link end, when done)
            if (nav.enabled && nav.updatePosition)
            {
                nav.updatePosition = false;
                heldAgent = true;
            }
            // Checked each time: the controller can be swapped at runtime (weapon override controllers)
            hasStates = animator != null && animator.isActiveAndEnabled && animator.runtimeAnimatorController != null
                        && animator.HasState(0, StepOffHash);
            if (!hasStates) return;
            resumeHash = animator.GetCurrentAnimatorStateInfo(0).fullPathHash;
            if (IsTraverseState(resumeHash)) resumeHash = 0;
            // Upper-body and other layers off: they'd hold a weapon pose through the climb
            int n = animator.layerCount;
            if (layerWeights == null || layerWeights.Length != n) layerWeights = new float[n];
            for (int i = 1; i < n; i++)
            {
                layerWeights[i] = animator.GetLayerWeight(i);
                animator.SetLayerWeight(i, 0f);
            }
        }

        private void Finish()
        {
            running = null;
            holdFacing = false;
            onLink = false;
            ReleaseAgent();
            RestoreAnimator(true);
            if (mover != null) mover.Traversing = false;
        }

        private void Stop()
        {
            if (running != null) StopCoroutine(running);
            bool was = running != null;
            running = null;
            holdFacing = false;
            onLink = false;
            ReleaseAgent();
            SetRootMotion(false);
            if (was) RestoreAnimator(false);
            if (mover != null) mover.Traversing = false;
            // An entry cut short (death, despawn) leaves the agent off; the spawner warps it back on
            if (was && nav != null && !nav.enabled) nav.enabled = true;
        }

        // Gives position back to the agent; it moves the body to its own position, the link end by now
        private void ReleaseAgent()
        {
            if (!heldAgent || nav == null) return;
            heldAgent = false;
            if (nav.enabled && nav.isOnNavMesh && !nav.isOnOffMeshLink) nav.nextPosition = transform.position;
            nav.updatePosition = true;
        }

        private void RestoreAnimator(bool blend)
        {
            SetRootMotion(false);
            if (!hasStates || animator == null || !animator.isActiveAndEnabled) return;
            for (int i = 1; i < animator.layerCount && layerWeights != null && i < layerWeights.Length; i++)
                animator.SetLayerWeight(i, layerWeights[i]);
            if (resumeHash != 0 && animator.HasState(0, resumeHash))
            {
                if (blend) animator.CrossFadeInFixedTime(resumeHash, blendOut, 0);
                else animator.Play(resumeHash, 0, 0f);
            }
        }

        private void Play(int hash, float blend)
        {
            if (blend <= 0f) animator.Play(hash, 0, 0f);
            else animator.CrossFadeInFixedTime(hash, blend, 0, 0f);
        }

        private void SetRootMotion(bool on)
        {
            rootMotion = on;
            if (animator != null) animator.applyRootMotion = on;
        }

        // Called by the relay on the Animator object
        internal void ApplyRootMotion(Vector3 delta, Quaternion turn)
        {
            if (!rootMotion || running == null) return;
            transform.position += delta;
            transform.rotation = turn * transform.rotation;
            if (holdFacing) facing = turn * facing;
        }

        private static readonly RaycastHit[] stepHits = new RaycastHit[8];

        // Walks the ground under the line from a to b (rays down) and finds where its height changes by more
        // than 0.3 m from a's: a ledge's edge going down, a wall's foot going up. Returned at a's height.
        private bool FindStep(Vector3 a, Vector3 b, out Vector3 step)
        {
            step = a;
            Vector3 flat = b - a;
            flat.y = 0f;
            float len = flat.magnitude;
            if (len < 0.05f) return false;
            Vector3 dir = flat / len;
            float top = Mathf.Max(a.y, b.y) + 1f, reach = top - Mathf.Min(a.y, b.y) + 1f;
            for (float d = 0f; d <= len; d += 0.1f)
            {
                Vector3 p = a + dir * d;
                p.y = top;
                int n = Physics.RaycastNonAlloc(p, Vector3.down, stepHits, reach, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                float best = float.PositiveInfinity, groundY = float.NaN;
                for (int i = 0; i < n; i++)
                {
                    var h = stepHits[i];
                    if (h.collider.transform.IsChildOf(transform) || h.collider.attachedRigidbody != null) continue;
                    if (h.distance < best) { best = h.distance; groundY = h.point.y; }
                }
                if (float.IsNaN(groundY) || Mathf.Abs(groundY - a.y) > 0.3f)
                {
                    step = a + dir * d;
                    step.y = a.y;
                    return true;
                }
            }
            return false;
        }

        private static bool IsTraverseState(int h)
            => h == StepOffHash || h == FallHash || h == LandHash || h == HardLandHash || h == HangDropHash || h == ClimbUpHash
               || h == ClimbLowHash || h == JumpUpHash;

        private static Quaternion Flat(Vector3 dir, Quaternion fallback)
        {
            dir.y = 0f;
            return dir.sqrMagnitude > 0.0001f ? Quaternion.LookRotation(dir) : fallback;
        }
    }
}
