using System.Collections;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;
using UnityEngine.AI;
using Unity.AI.Navigation;
using Combat.Core;
using Combat.Enemies;
using Combat.Runs;
using Combat.Spawning;

namespace Combat.AI
{
    // Crosses NavMesh links and plays map entries with the Traverse animator states.
    // Drop: step off the edge (root motion), fly an arc to the bottom in the fall pose, land, hand back to the agent.
    // Tall drops hang from the lip and let go instead of stepping off. Up-links: jump up, grab the edge, pull up
    // (a quick braced pull-up for low ledges, a free-hang climb for taller ones). Tall up-links climb the wall in
    // repeating cycles, then go over the top; with Jump Onto Wall on, they run at the wall and jump onto it first.
    // A TraversalLink set to Climb Down does the same in reverse.
    // On the wall part of a two-way link it turns back when its target is better reached from the end it came from:
    // it climbs back, or (going back down) may let go and fall.
    // Climb entry: pull up over a lip into view, then drop off the far side when that is lower (a fence).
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

        [Header("Speed")]
        [Tooltip("Speed of every climb clip: wall climbs up and down, pull-ups, climb entries (1 = as authored).")]
        [SerializeField, Range(0.25f, 6f)] private float climbSpeed = 3f;
        [Tooltip("Speed of the step off, jump up and landing clips (1 = as authored).")]
        [SerializeField, Range(0.25f, 6f)] private float jumpSpeed = 2f;
        [Tooltip("Slowest it turns on the spot during a crossing (degrees per second).")]
        [SerializeField, Min(90f)] private float turnSpeed = 720f;

        [Header("Sharing a link")]
        [Tooltip("Width each enemy needs on a link: a 2 m wide link with 0.65 fits 3 side by side (m).")]
        [SerializeField, Min(0.3f)] private float laneWidth = 0.65f;
        [Tooltip("Wait before the next enemy may follow in the same lane (s).")]
        [SerializeField, Min(0f)] private float laneGap = 0.6f;
        [Tooltip("Longest wait for a lane nobody is climbing the other way in; after this it sets off anyway (s).")]
        [SerializeField, Min(0f)] private float laneWait = 4f;

        [Header("Step off")]
        [Tooltip("Point in Step Off (0-1) where the feet leave the edge and the fall starts.")]
        [SerializeField, Range(0.05f, 1f)] private float leaveAt = 0.42f;
        [Tooltip("Point in Hang Drop (0-1) where the hands let go of the lip.")]
        [SerializeField, Range(0.05f, 1f)] private float letGoAt = 0.9f;

        [Header("Fall")]
        [Tooltip("Downward pull while falling (m/s2). Above real gravity (9.8) so drops are quick.")]
        [SerializeField, Min(1f)] private float fallGravity = 20f;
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

        [Header("Wall climb")]
        [Tooltip("Up-links taller than this climb the wall instead of jumping to grab the edge (m).")]
        [SerializeField, Min(0f)] private float wallClimbHeight = 3f;
        [Tooltip("Gap between the root and the wall while climbing it (m).")]
        [SerializeField, Min(0f)] private float wallClimbGap = 0.3f;
        [Tooltip("How far past the lip it stands after going over the top, and before backing over the edge (m).")]
        [SerializeField, Min(0f)] private float wallTopInset = 1f;
        [Tooltip("Runs at the wall and jumps onto it instead of starting the climb from the ground.")]
        [SerializeField] private bool jumpOntoWall = false;

        [Header("Turning back on a wall climb (two-way links only)")]
        [Tooltip("Shortest time between two changes of direction, so the target can't make it jitter (s).")]
        [SerializeField, Min(0f)] private float turnDelay = 1f;
        [Tooltip("How often it lets go of the wall and falls when it turns back down, instead of climbing down:\n" +
                 "0 = always climbs down, 1 = always lets go, between = picks at random each time.")]
        [SerializeField, Range(0f, 1f)] private float letGoChance = 0.5f;
        [Tooltip("Below this height it always climbs down (m).")]
        [SerializeField, Min(0f)] private float letGoMinHeight = 1f;

        [Header("Climb entry")]
        [Tooltip("Height of the hands above the root at the start of Climb Up: the lip sits this far above the root (m).")]
        [SerializeField] private float climbLipHeight = 2.3f;
        [Tooltip("Gap between the root and the wall at the start of Climb Up (m).")]
        [SerializeField] private float climbWallGap = 0.35f;

        [Header("Edges")]
        [Tooltip("How far back from the edge it stands to step off, and how far onto the top it pulls up (m).")]
        [SerializeField, Min(0f)] private float edgeInset = 0.3f;

        [Header("Debug")]
        [Tooltip("Log each link crossing and whether the Traverse states were found.")]
        [SerializeField] private bool logCrossings = false;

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
        private static readonly int WallUpHash = Animator.StringToHash("Base Layer.Traverse.Wall Climb Up");
        private static readonly int WallDownHash = Animator.StringToHash("Base Layer.Traverse.Wall Climb Down");
        private static readonly int OntoWallHash = Animator.StringToHash("Base Layer.Traverse.Jump Onto Wall");
        private static readonly int OverTopHash = Animator.StringToHash("Base Layer.Traverse.Climb Over Top");
        private static readonly int OverEdgeHash = Animator.StringToHash("Base Layer.Traverse.Climb Over Edge");
        private static readonly int JumpSpeedHash = Animator.StringToHash("TraverseJumpSpeed");
        // Where the climb clips are in their motion (0-1): this script plays them, so pose and position can't drift apart.
        // Two, so the wall climb's pose holds still while the next clip blends in over it.
        private static readonly int EdgeTimeHash = Animator.StringToHash("TraverseEdgeTime");
        private static readonly int WallTimeHash = Animator.StringToHash("TraverseWallTime");

        private enum ClimbPart
        {
            Approach, // not on the wall yet, can still walk back
            OverEdge, // backing over the edge onto the wall, has to finish
            Wall,     // can turn at any point
            Leaving,  // going over the top, falling, or walking off
        }

        // Turning back: how often it looks (s), how long reversing takes (s), how far from walkable ground the goal may be (m),
        // and how much longer the way ahead must be, as a share of the link
        private const float TurnCheckEvery = 0.25f, TurnTime = 0.15f, GoalReach = 2f, TurnMargin = 0.5f;

        // A climb over a ledge, measured from its clip: how far the body has moved forward and up at even steps
        // through it, each as a share of the whole move
        private class LedgeClimb
        {
            public float Length;     // at normal speed (s)
            public float Done = 1f;  // it stands still after this point (0-1)
            public float Rise;       // for a body of human scale 1 (m)
            public float[] Forward, Up;
        }

        private static readonly LedgeClimb ClimbingToTop = new LedgeClimb
        {
            Length = 4f, Done = 0.8f, Rise = 1.52f,
            Forward = new[] { 0f, 0f, 0.02f, 0.03f, 0.05f, 0.04f, 0.04f, 0.11f, 0.20f, 0.25f, 0.31f, 0.43f, 0.55f, 0.71f, 0.85f, 0.95f, 1f },
            Up = new[] { 0f, 0.05f, 0.05f, 0.18f, 0.28f, 0.39f, 0.45f, 0.50f, 0.61f, 0.67f, 0.68f, 0.81f, 0.96f, 1.04f, 0.98f, 0.99f, 1f },
        };

        private static readonly LedgeClimb FreehangClimb = new LedgeClimb
        {
            Length = 3.87f, Rise = 2f,
            Forward = new[] { 0f, 0.01f, -0.07f, -0.18f, -0.03f, -0.05f, -0.07f, -0.04f, -0.07f, -0.10f, -0.07f, -0.06f, -0.14f, -0.15f,
                              0.09f, 0.33f, 0.51f, 0.71f, 0.87f, 0.99f, 1f },
            Up = new[] { 0f, 0.01f, 0.07f, 0.21f, 0.38f, 0.48f, 0.52f, 0.51f, 0.51f, 0.52f, 0.58f, 0.64f, 0.66f, 0.65f,
                         0.78f, 0.85f, 0.83f, 0.86f, 0.92f, 0.98f, 1f },
        };

        private static readonly LedgeClimb BracedHangToCrouch = new LedgeClimb
        {
            Length = 1.13f, Rise = 1.33f,
            Forward = new[] { 0f, -0.05f, -0.06f, 0.01f, 0.10f, 0.21f, 0.28f, 0.31f, 0.34f, 0.37f, 0.41f, 0.45f, 0.49f, 0.57f,
                              0.66f, 0.75f, 0.83f, 0.91f, 0.96f, 0.99f, 1f },
            Up = new[] { 0f, 0.02f, 0.09f, 0.20f, 0.32f, 0.43f, 0.54f, 0.63f, 0.71f, 0.77f, 0.82f, 0.86f, 0.90f, 0.94f,
                         0.97f, 0.99f, 1.01f, 1.02f, 1.02f, 1.01f, 1f },
        };

        // The run-up jump of Climbing(1), from its last running step to both hands and feet on the wall. At even steps:
        // how far the body is from where it ends, toward the wall and to its left (m), and its height as a share of the rise
        private const float OntoWallLength = 1.15f; // s
        private static readonly float[] OntoWallIn =
            { -1.05f, -0.90f, -0.72f, -0.58f, -0.48f, -0.38f, -0.27f, -0.18f, -0.12f, -0.07f, -0.04f, 0f, 0f, -0.02f, -0.06f, -0.07f,
              -0.05f, -0.03f, -0.02f, -0.02f, -0.02f, -0.02f, -0.01f, 0f };
        private static readonly float[] OntoWallLeft =
            { 0.25f, 0.25f, 0.23f, 0.24f, 0.27f, 0.28f, 0.29f, 0.31f, 0.30f, 0.28f, 0.25f, 0.22f, 0.18f, 0.13f, 0.08f, 0.04f,
              0.01f, -0.02f, -0.03f, -0.03f, -0.03f, -0.03f, -0.01f, 0f };
        private static readonly float[] OntoWallUp =
            { 0f, 0f, 0f, -0.05f, -0.06f, 0.03f, 0.19f, 0.31f, 0.39f, 0.46f, 0.53f, 0.57f, 0.61f, 0.67f, 0.73f, 0.79f,
              0.85f, 0.88f, 0.91f, 0.93f, 0.95f, 0.97f, 0.99f, 1f };
        // Where the climb cycle's pose is closest to the end of that jump, and how the body sits in the jump clip compared
        // to there: closer to the wall, and lower above the root (m)
        private const float OntoWallMeets = 0.75f, OntoWallCloser = 0.13f, OntoWallLower = 0.13f;
        // Leans toward one more, shorter cycle after the jump, so the jump isn't stretched much past its real height (m)
        private const float OntoWallExtra = 0.25f;

        // One cycle of Climbing Up Wall; Climbing Down Wall is the same motion reversed
        private const float CycleRise = 1.21f;   // m
        private const float CycleLength = 2f;    // s
        // The cycle's pose is closest to the start of Climbing To Top at this point, so climbs up end there and climbs down start there
        private const float CycleMeetsTop = 0.6f;
        // At even steps through the cycle: height as a share of the cycle, and sway to its left and toward the wall (m)
        private static readonly float[] CycleUp =
            { 0f, 0.05f, 0.16f, 0.30f, 0.43f, 0.52f, 0.56f, 0.55f, 0.51f, 0.52f, 0.55f, 0.60f, 0.66f, 0.74f, 0.83f, 0.93f, 1f, 1.04f, 1.02f, 1.01f, 1f };
        private static readonly float[] CycleLeft =
            { 0f, 0.03f, 0.08f, 0.14f, 0.18f, 0.20f, 0.20f, 0.18f, 0.16f, 0.14f, 0.11f, 0.08f, 0.06f, 0.04f, 0.02f, 0.01f, 0f, 0f, -0.01f, 0f, 0f };
        private static readonly float[] CycleIn =
            { 0f, 0.01f, -0.02f, -0.05f, -0.06f, -0.07f, -0.06f, -0.02f, 0.02f, 0.03f, 0.01f, -0.04f, -0.12f, -0.16f, -0.17f, -0.17f, -0.14f, -0.08f, -0.03f, 0f, 0f };

        private NavMeshAgent nav;
        private EnemyMover mover;
        private EnemyMeleeAttack melee;
        private Animator animator;
        private bool hasStates;
        private bool rootMotion;
        private Coroutine running;
        private int resumeHash;
        private float[] layerWeights;
        private bool handsBusy;
        private float layerFade = 1f; // 1 = the other layers at their usual weight, 0 = off for the clips
        private float arrivalPace;    // speed it came to the link with (m/s)
        private bool holdFacing;
        private Quaternion facing;
        private float startedAt;
        private Vector3 linkEnd;
        private bool onLink;
        private bool heldAgent;
        private float timeLimit;
        private float fullRadius;
        private RuntimeAnimatorController checkedController;
        private bool setUp;
        private Lane lane;        // the lane it is climbing in, null when it isn't climbing a link
        private bool goingDown;   // which way it is climbing there
        private ClimbPart part;
        private bool canTurn;     // on a wall climb of a two-way link
        private bool turnAsked;   // someone ahead in the lane turned back toward it
        private bool letGo;
        private float nextTurnCheck;
        private Vector3 climbTop, climbBottom; // the link's ends in its lane

        public bool Busy => running != null;

        private void Awake()
        {
            nav = GetComponent<NavMeshAgent>();
            mover = GetComponent<EnemyMover>();
            melee = GetComponent<EnemyMeleeAttack>();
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
            else if (running != null && Time.time - startedAt > timeLimit) GiveUp();

            FadeLayers();
        }

        // Weapon hold, melee arms and hit reactions fade out for the clips and back in after them. They set their weights
        // every frame, so this does too (it runs after them: late execution order).
        private void FadeLayers()
        {
            if (!handsBusy && layerFade >= 1f) return;
            if (animator == null || !animator.isActiveAndEnabled || layerWeights == null) return;
            float time = Mathf.Max(0.01f, handsBusy ? blendIn : blendOut);
            layerFade = Mathf.MoveTowards(layerFade, handsBusy ? 0f : 1f, Time.deltaTime / time);
            for (int i = 1; i < animator.layerCount && i < layerWeights.Length; i++)
                animator.SetLayerWeight(i, layerWeights[i] * layerFade);
        }

        // From here the clips need both hands: the gun goes on the back and the other layers fade out
        private void TakeHands()
        {
            if (!hasStates || handsBusy) return;
            handsBusy = true;
            if (mover != null) mover.HandsBusy = true;
            // Still fading back in from the last crossing: the weights saved then are the real ones
            if (layerFade < 1f) return;
            int n = animator.layerCount;
            if (layerWeights == null || layerWeights.Length != n) layerWeights = new float[n];
            for (int i = 1; i < n; i++) layerWeights[i] = animator.GetLayerWeight(i);
        }

        private void FreeHands()
        {
            handsBusy = false;
            if (mover != null) mover.HandsBusy = false;
        }

        // Other systems turn the enemy toward its target every frame; hold the traversal's facing over them
        private void LateUpdate()
        {
            if (running != null && holdFacing) transform.rotation = facing;
        }

        // A crossing that never finished: drop it at the link end so it can't stay stuck
        private void GiveUp()
        {
            Debug.LogWarning($"[EnemyTraversal] {name} crossing took over {timeLimit:F0} s; putting it at the link end.", this);
            Vector3 end = linkEnd;
            // On the NavMesh before an entry gets its agent back
            transform.position = end;
            Stop();
            if (nav.isActiveAndEnabled)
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
            // Fresh from the pool the animator has no state yet, and it has to know what to go back to
            if (animator != null && animator.isActiveAndEnabled) animator.Update(0f);
            linkEnd = entry.transform.position;
            running = StartCoroutine(entry.Kind == EntryKind.Climb
                ? ClimbEntry(entry.Start.position, entry.transform.position)
                : DropEntry(entry.Start.position, entry.transform.position));
            return true;
        }

        // ---- sequences ----

        private IEnumerator CrossLink()
        {
            var data = nav.currentOffMeshLinkData;
            var link = data.owner as NavMeshLink;
            Vector3 end = data.endPos;
            linkEnd = end;
            onLink = true;
            part = ClimbPart.Approach;
            canTurn = turnAsked = letGo = false;
            nextTurnCheck = 0f;
            Begin();
            Vector3 start = transform.position;
            if (link != null)
            {
                // Still on the link while it waits for a lane, so the ones behind queue up as usual
                float giveUpAt = Time.time + laneWait, wait;
                while (!TakeLane(link, transform.position, Time.time >= giveUpAt, ref end, out start, out wait)) yield return null;
                for (float t = 0f; t < wait; t += Time.deltaTime) yield return null;
            }
            startedAt = Time.time; // waiting its turn doesn't count toward the time limit
            end.y = GroundHeight(end);
            linkEnd = end;
            LeaveLink();
            float drop = start.y - end.y;
            if (logCrossings)
                Debug.Log($"[EnemyTraversal] {name} crossing a link, {(drop >= 0f ? "drop" : "rise")} {Mathf.Abs(drop):F1} m, " +
                          (hasStates ? "with clips" : animator == null ? "no Animator found" : "no Traverse states on " +
                          (animator.runtimeAnimatorController != null ? animator.runtimeAnimatorController.name : "no controller")), this);
            if (drop <= -minDrop)
            {
                yield return ClimbLink(start, end, -drop, link != null && link.bidirectional);
                Finish();
                yield break;
            }
            if (drop >= minDrop && WantsClimbDown(link, drop) && FindClimbDown(start, end, out var wall, out var into))
            {
                yield return Turn(Flat(end - start, transform.rotation));
                yield return WallClimb(start, end, new Vector3(wall.x, start.y, wall.z), into, true, link.bidirectional);
                Finish();
                yield break;
            }
            if (drop < minDrop) yield return Walk(transform.position, end, false, true);
            else
            {
                yield return Drop(start, end);
                yield return LandAndRecover(drop);
            }
            Finish();
        }

        // Frees the link for the next enemy straight away: Unity lets only one agent be on a link at a time.
        // The agent waits at the far end, shrunk so nobody steers around it, while this moves the body across.
        private void LeaveLink()
        {
            if (!nav.isActiveAndEnabled || !nav.isOnOffMeshLink) return;
            nav.CompleteOffMeshLink();
            nav.isStopped = true;
            nav.velocity = Vector3.zero;
            nav.radius = 0.01f;
        }

        private class Lane
        {
            public float FreeAt;
            public readonly List<EnemyTraversal> Climbers = new List<EnemyTraversal>();

            // Someone is climbing the other way, so setting off now would go through them
            public bool Blocked(bool down)
            {
                foreach (var c in Climbers) if (c.goingDown != down) return true;
                return false;
            }
        }

        // Go away with the link
        private static readonly ConditionalWeakTable<NavMeshLink, Lane[]> linkLanes = new ConditionalWeakTable<NavMeshLink, Lane[]>();

        // Picks the side-by-side lane that is free soonest, nearest first, and moves both ends into it.
        // Climbs skip lanes where someone is climbing the other way: false when that is all of them, unless forced.
        // Drops go out past the climbers, so they take any lane. Wait: how long until it may set off.
        private bool TakeLane(NavMeshLink link, Vector3 at, bool force, ref Vector3 end, out Vector3 start, out float wait)
        {
            Vector3 near = TraversalLink.StartOf(link), far = TraversalLink.EndOf(link);
            if ((at - near).sqrMagnitude > (at - far).sqrMagnitude) (near, far) = (far, near);
            Vector3 across = far - near;
            across.y = 0f;
            Vector3 side = Vector3.Cross(Vector3.up, across.normalized);
            float rise = far.y - near.y;
            bool down = rise < 0f;
            bool climbs = rise >= minDrop || (down && WantsClimbDown(link, -rise));

            int count = Mathf.Max(1, Mathf.FloorToInt(link.width / laneWidth));
            if (!linkLanes.TryGetValue(link, out var lanes) || lanes.Length != count)
            {
                linkLanes.Remove(link);
                lanes = new Lane[count];
                for (int i = 0; i < count; i++) lanes[i] = new Lane();
                linkLanes.Add(link, lanes);
            }

            start = at;
            wait = 0f;
            float now = Time.time, offset = Vector3.Dot(at - near, side);
            Lane best = null;
            float bestWait = float.PositiveInfinity, bestOff = 0f;
            for (int i = 0; i < count; i++)
            {
                if (climbs && !force && lanes[i].Blocked(down)) continue;
                float off = (i - (count - 1) * 0.5f) * link.width / count;
                float laneWaits = Mathf.Max(0f, lanes[i].FreeAt - now);
                // A time far ahead is left over from an earlier play session
                if (laneWaits > laneGap + 0.1f) laneWaits = 0f;
                bool closer = Mathf.Abs(off - offset) < Mathf.Abs(bestOff - offset);
                if (laneWaits < bestWait - 0.001f || (laneWaits < bestWait + 0.001f && closer))
                {
                    best = lanes[i];
                    bestWait = laneWaits;
                    bestOff = off;
                }
            }
            if (best == null) return false;

            wait = bestWait;
            best.FreeAt = now + wait + laneGap;
            if (climbs)
            {
                LeaveLane();
                lane = best;
                goingDown = down;
                lane.Climbers.Add(this);
            }

            start = near + side * bestOff;
            start.y = at.y;
            Vector3 laneEnd = far + side * bestOff;
            if (NavMesh.SamplePosition(laneEnd, out var hit, 0.5f, NavMesh.AllAreas)) end = hit.position;
            return true;
        }

        private void LeaveLane()
        {
            if (lane != null) lane.Climbers.Remove(this);
            lane = null;
        }

        // The real floor under a point; the NavMesh floats a little above it
        private float GroundHeight(Vector3 point)
            => Nearest(point + Vector3.up * 0.5f, Vector3.down, 1.5f, out var hit) ? hit.point.y : point.y;

        private IEnumerator DropEntry(Vector3 top, Vector3 end)
        {
            nav.enabled = false;
            transform.SetPositionAndRotation(top, Flat(end - top, transform.rotation));
            Begin();
            yield return Drop(top, end);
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
            TakeHands();
            float drop = lip.y - end.y;
            bool over = drop >= minDrop;
            Vector3 top = over ? lip : end;
            if (hasStates) yield return OverLedge(ClimbUpHash, FreehangClimb, top, false, 0f);
            else yield return Walk(root, top);
            if (over)
            {
                if (hasStates) Play(FallHash, blendIn);
                yield return Fall(end, face);
            }
            transform.position = end;
            nav.enabled = true;
            nav.Warp(end);
            if (over) yield return LandAndRecover(drop);
            Finish();
        }

        // Up-link: face the wall, jump to grab the edge, pull up onto the top point
        private IEnumerator ClimbLink(Vector3 start, Vector3 end, float rise, bool twoWay)
        {
            Quaternion face = Flat(end - start, transform.rotation);
            yield return Turn(face);
            Vector3 dir = face * Vector3.forward;
            // Link ends sit back from the wall (the NavMesh stops short of it): walk up to the wall first,
            // climb onto the lip, then walk the rest of the way to the link end
            Vector3 lipTop = end;
            Vector3 foot = start;
            bool solid = false;
            if (rise > wallClimbHeight && HasWallStates()
                && ((solid = FindWall(start, dir, FlatDistance(start, end), start.y, end.y, out var hit, out var into))
                    || FindStep(start, end, out foot)))
            {
                if (solid)
                {
                    foot = hit;
                    dir = into;
                }
                else Debug.LogWarning($"[EnemyTraversal] {name}: no solid wall under this link's top end, climbing anyway.", this);
                yield return WallClimb(end, start, new Vector3(foot.x, end.y, foot.z), dir, false, twoWay);
                yield break;
            }
            if (FindStep(start, end, out var wall))
            {
                yield return Walk(transform.position, wall - dir * climbWallGap);
                lipTop = new Vector3(wall.x, end.y, wall.z) + dir * edgeInset;
            }
            if (hasStates)
            {
                TakeHands();
                Play(JumpUpHash, blendIn);
                yield return Until(JumpUpHash, grabAt);
                bool low = rise <= lowClimbMax;
                yield return OverLedge(low ? ClimbLowHash : ClimbUpHash, low ? BracedHangToCrouch : FreehangClimb, lipTop, false, 0.1f);
            }
            Resume(blendOut);
            yield return Walk(transform.position, end, true, true);
        }

        // Plays a climb over a ledge from here to this point, up or backwards down, on its own clock.
        // The body follows the clip's measured path, stretched to end exactly on the point.
        private IEnumerator OverLedge(int stateHash, LedgeClimb climb, Vector3 to, bool backwards, float blend)
        {
            Vector3 from = transform.position;
            Vector3 low = backwards ? to : from, high = backwards ? from : to;
            float time = climb.Length * climb.Done / climbSpeed;
            SetRootMotion(false);
            animator.SetFloat(EdgeTimeHash, backwards ? climb.Done : 0f);
            Play(stateHash, blend);
            for (float t = 0f; t < time; t += Time.deltaTime)
            {
                float at = backwards ? 1f - t / time : t / time;
                animator.SetFloat(EdgeTimeHash, climb.Done * at);
                Vector3 p = Vector3.LerpUnclamped(low, high, Along(climb.Forward, at));
                p.y = Mathf.LerpUnclamped(low.y, high.y, Along(climb.Up, at));
                transform.position = p;
                yield return null;
            }
            animator.SetFloat(EdgeTimeHash, backwards ? 0f : climb.Done);
            transform.position = to;
        }

        private static float Along(float[] path, float t)
        {
            float at = Mathf.Clamp01(t) * (path.Length - 1);
            int i = Mathf.Min((int)at, path.Length - 2);
            return Mathf.Lerp(path[i], path[i + 1], at - i);
        }

        // ---- wall climb ----

        // The whole crossing of a wall link, either way: walk to the wall, climb it in repeating cycles, get off and walk to
        // the link end. Going up starts from the foot and goes over the lip; going down backs over the lip first.
        // It may turn back on the way, so it can come off at either end. Lip: on the wall's face, at the top's height.
        private IEnumerator WallClimb(Vector3 top, Vector3 bottom, Vector3 lip, Vector3 into, bool down, bool twoWay)
        {
            climbTop = top;
            climbBottom = bottom;
            goingDown = down;
            canTurn = twoWay;
            float height = top.y - bottom.y;
            AllowTimeFor(height);
            // What is left for the cycles; too little for one and the move over the edge covers it all
            float climb = height - ClimbingToTop.Rise * BodyScale;
            if (climb <= 0.3f) climb = 0f;
            Vector3 ledge = lip + into * Mathf.Min(wallTopInset, FlatDistance(lip, top));
            Vector3 foot = lip - into * wallClimbGap;
            foot.y = bottom.y;
            int whole = WholeCycles(climb);
            bool jumpOn = !down && climb > 0f && whole > 0 && jumpOntoWall && animator.HasState(0, OntoWallHash);
            Vector3 runUp = foot;
            if (jumpOn)
            {
                whole = WholeCycles(climb + OntoWallExtra * BodyScale);
                runUp = OntoWallEnd(foot, climb, whole, into) + OntoWallOffset(0f, into);
                runUp.y = foot.y;
                // No room to run: starts from the ground
                if (Vector3.Dot(runUp - transform.position, into) < 0f)
                {
                    jumpOn = false;
                    runUp = foot;
                    whole = WholeCycles(climb);
                }
            }

            if (!turnAsked)
            {
                if (jumpOn) yield return Turn(Quaternion.LookRotation(into));
                yield return Walk(transform.position, down ? ledge : runUp, false, jumpOn);
                if (!jumpOn) yield return Turn(Quaternion.LookRotation(into));
            }
            else jumpOn = false;
            if (climb > 0f && WantsTurn()) TurnRound(); // before it even started: just walks back
            else
            {
                TakeHands();
                if (jumpOn) yield return JumpOntoWall(foot, climb, whole, into);
                if (goingDown)
                {
                    part = ClimbPart.OverEdge;
                    Vector3 low = foot + Vector3.up * climb;
                    if (climb > 0f) low += Sway(CycleMeetsTop, into);
                    yield return OverLedge(OverEdgeHash, ClimbingToTop, low, true, blendIn);
                }
                if (climb > 0f) yield return WallCycles(foot, climb, whole, into, jumpOn ? OntoWallMeets : 0f);
                part = ClimbPart.Leaving;
                if (letGo)
                {
                    float drop = transform.position.y - bottom.y;
                    Play(FallHash, blendIn);
                    yield return Fall(bottom, Flat(bottom - transform.position, transform.rotation));
                    yield return LandAndRecover(drop);
                    yield break;
                }
                if (!goingDown) yield return OverLedge(OverTopHash, ClimbingToTop, ledge, false, 0.15f);
            }

            part = ClimbPart.Leaving;
            Resume(blendOut);
            if (goingDown)
            {
                Vector3 floor = transform.position;
                floor.y = bottom.y;
                transform.position = floor;
                yield return Turn(Flat(bottom - floor, transform.rotation));
            }
            yield return Walk(transform.position, goingDown ? bottom : top, true, true);
        }

        // Off the last running step onto the wall, ending in the climb cycle's pose. The body follows the clip's measured path,
        // its height stretched to end where the cycles take over.
        private IEnumerator JumpOntoWall(Vector3 foot, float climb, int whole, Vector3 into)
        {
            Vector3 end = OntoWallEnd(foot, climb, whole, into);
            float time = OntoWallLength / jumpSpeed;
            SetRootMotion(false);
            animator.SetFloat(EdgeTimeHash, 0f);
            Play(OntoWallHash, 0.1f);
            for (float t = 0f; t < time; t += Time.deltaTime)
            {
                float at = t / time;
                animator.SetFloat(EdgeTimeHash, at);
                Vector3 p = end + OntoWallOffset(at, into);
                p.y = Mathf.LerpUnclamped(foot.y, end.y, Along(OntoWallUp, at));
                transform.position = p;
                yield return null;
            }
            animator.SetFloat(EdgeTimeHash, 1f);
            transform.position = end;
            SetWalk(Vector3.zero);
        }

        // Root position at the end of the jump: the cycle's, corrected for how the body sits in the jump clip
        private Vector3 OntoWallEnd(Vector3 foot, float climb, int whole, Vector3 into)
            => OnWall(foot, climb, whole, OntoWallMeets, into) + (into * OntoWallCloser + Vector3.up * OntoWallLower) * BodyScale;

        private Vector3 OntoWallOffset(float at, Vector3 into)
            => (into * Along(OntoWallIn, at) + Vector3.Cross(into, Vector3.up) * Along(OntoWallLeft, at)) * BodyScale;

        private int WholeCycles(float climb)
            => Mathf.Max(0, Mathf.RoundToInt(climb / (CycleRise * BodyScale) - Along(CycleUp, CycleMeetsTop)));

        // Where the body is this many cycles up a climb of this height
        private Vector3 OnWall(Vector3 foot, float climb, int whole, float at, Vector3 into)
        {
            int n = Mathf.Min((int)at, whole);
            float phase = at - n;
            return foot + Sway(phase, into)
                   + Vector3.up * (climb * (n + Along(CycleUp, phase)) / (whole + Along(CycleUp, CycleMeetsTop)));
        }

        // Climbs the wall in the number of cycles that best fits this height, each stretched a little so they cover it
        // exactly. Runs on its own clock like OverLedge, and turning back just runs that clock the other way: down is the
        // same motion as up, from its end to its start. Ends at the top or bottom of the cycles, or where it lets go.
        // From: how many cycles up a climb up starts.
        private IEnumerator WallCycles(Vector3 foot, float climb, int whole, Vector3 into, float from)
        {
            float cycles = whole + CycleMeetsTop;
            float at = goingDown ? cycles : from;
            float pace = goingDown ? -1f : 1f;
            bool downClip = goingDown; // kept when it turns: both clips are the same motion

            part = ClimbPart.Wall;
            nextTurnCheck = Mathf.Max(nextTurnCheck, Time.time + TurnCheckEvery);
            SetRootMotion(false);
            animator.SetFloat(WallTimeHash, downClip ? 1f - CycleMeetsTop : from);
            const float blend = 0.15f;
            Play(downClip ? WallDownHash : WallUpHash, blend);
            // Arriving from the jump, the body sits differently on its root: shift over as the poses blend
            Vector3 shift = from > 0f ? transform.position - OnWall(foot, climb, whole, at, into) : Vector3.zero;
            float shiftLeft = 1f;
            while (true)
            {
                float phase = at - Mathf.Min((int)at, whole);
                animator.SetFloat(WallTimeHash, downClip ? 1f - phase : phase);
                transform.position = OnWall(foot, climb, whole, at, into) + shift * shiftLeft;
                shiftLeft = Mathf.MoveTowards(shiftLeft, 0f, Time.deltaTime / blend);
                if (goingDown ? at <= 0f : at >= cycles) yield break;
                yield return null;

                if (WantsTurn())
                {
                    TurnRound();
                    if (goingDown && transform.position.y - foot.y >= letGoMinHeight && Random.value < letGoChance)
                    {
                        letGo = true;
                        yield break;
                    }
                }
                // Slows to a stop and picks up again when it has just turned
                pace = Mathf.MoveTowards(pace, goingDown ? -1f : 1f, 2f * Time.deltaTime / TurnTime);
                at = Mathf.Clamp(at + pace * climbSpeed / CycleLength * Time.deltaTime, 0f, cycles);
            }
        }

        // ---- turning back ----

        private void TurnRound()
        {
            goingDown = !goingDown;
            linkEnd = goingDown ? climbBottom : climbTop;
            startedAt = Time.time;
            nextTurnCheck = Time.time + turnDelay;
        }

        // Time to turn: someone ahead in the lane is coming back this way, or its target is better reached the other way
        private bool WantsTurn()
        {
            if (turnAsked)
            {
                turnAsked = false;
                return true;
            }
            if (!canTurn || Time.time < nextTurnCheck) return false;
            nextTurnCheck = Time.time + TurnCheckEvery;
            return OtherWayIsBetter() && TurnThoseBehind();
        }

        // Whoever follows in the lane has to turn too, or it would climb through them. False (try again later) while one
        // of them is on its way over the edge and can't.
        private bool TurnThoseBehind()
        {
            if (lane == null) return true;
            foreach (var c in lane.Climbers) if (c.part == ClimbPart.OverEdge && IsBehind(c)) return false;
            foreach (var c in lane.Climbers) if (IsBehind(c)) c.turnAsked = true;
            return true;
        }

        private bool IsBehind(EnemyTraversal other)
        {
            if (other == this || other.goingDown != goingDown || other.part == ClimbPart.Leaving) return false;
            if (other.part == ClimbPart.Approach) return true;
            float above = other.transform.position.y - transform.position.y;
            return goingDown ? above > 0f : above < 0f;
        }

        // Compares the walk to its goal from both ends of the link. Clearly longer from the end ahead means going back:
        // when the goal is right by the end it came from, the way ahead is longer by the whole link.
        private bool OtherWayIsBetter()
        {
            if (mover == null || !mover.TryGetGoal(out var goal)) return false;
            var filter = new NavMeshQueryFilter { agentTypeID = nav.agentTypeID, areaMask = nav.areaMask };
            // Not near walkable ground (a target in mid-air): wait and see where it lands
            if (!NavMesh.SamplePosition(goal, out var hit, GoalReach, filter)) return false;
            if (!PathLength(goingDown ? climbTop : climbBottom, hit.position, filter, out float back)) return false;
            if (!PathLength(goingDown ? climbBottom : climbTop, hit.position, filter, out float ahead)) return true;
            return ahead > back + Vector3.Distance(climbTop, climbBottom) * TurnMargin;
        }

        private static NavMeshPath path;
        private static readonly Vector3[] corners = new Vector3[64];

        // False when there is no way all the way there
        private static bool PathLength(Vector3 from, Vector3 to, NavMeshQueryFilter filter, out float length)
        {
            length = 0f;
            if (path == null) path = new NavMeshPath();
            if (!NavMesh.CalculatePath(from, to, filter, path) || path.status != NavMeshPathStatus.PathComplete) return false;
            int n = path.GetCornersNonAlloc(corners);
            for (int i = 1; i < n; i++) length += Vector3.Distance(corners[i - 1], corners[i]);
            return true;
        }

        // How far the body leans off its line at this point in the climb cycle
        private Vector3 Sway(float phase, Vector3 into)
            => (Vector3.Cross(into, Vector3.up) * Along(CycleLeft, phase) + into * Along(CycleIn, phase)) * BodyScale;

        // Tall walls take longer than the usual limit
        private void AllowTimeFor(float height) => timeLimit = crossingTimeout + 3f * height / climbSpeed;

        // Clip distances grow with the body
        private float BodyScale => animator.humanScale * animator.transform.lossyScale.y;

        private bool HasWallStates() => hasStates && animator.HasState(0, WallUpHash) && animator.HasState(0, WallDownHash)
                                        && animator.HasState(0, OverTopHash) && animator.HasState(0, OverEdgeHash);

        private bool WantsClimbDown(NavMeshLink link, float drop)
        {
            return link != null && link.TryGetComponent<TraversalLink>(out var options)
                   && options.GoingDown == GoingDownMove.ClimbDown
                   && HasWallStates() && drop >= ClimbingToTop.Rise * BodyScale;
        }

        // The wall under the edge between here and the link end. False (and a drop) when there is nothing to climb.
        private bool FindClimbDown(Vector3 start, Vector3 end, out Vector3 wall, out Vector3 into)
        {
            wall = start;
            into = Vector3.zero;
            Vector3 dir = Flat(end - start, transform.rotation) * Vector3.forward;
            if (FindStep(start, end, out var edge) && FindWall(edge + dir, -dir, 2f, end.y, start.y, out wall, out into)) return true;
            Debug.LogWarning($"[EnemyTraversal] {name}: link set to Climb Down has no solid wall under its edge, dropping instead.", this);
            return false;
        }

        // Looks from here for a wall in this direction at three heights; all must hit something steep.
        // Gives the wall's face near the top and the flat direction straight into it.
        private bool FindWall(Vector3 from, Vector3 dir, float reach, float lowY, float highY, out Vector3 point, out Vector3 into)
        {
            point = from;
            into = dir;
            float edge = Mathf.Min(0.5f, (highY - lowY) * 0.25f);
            for (int i = 0; i < 3; i++)
            {
                from.y = Mathf.Lerp(lowY + edge, highY - edge, i * 0.5f);
                if (!Nearest(from, dir, reach, out var hit) || Mathf.Abs(hit.normal.y) > 0.5f) return false;
                point = hit.point;
                Vector3 flat = -hit.normal;
                flat.y = 0f;
                into = flat.normalized;
            }
            return true;
        }

        // Nearest hit that is part of the level
        private bool Nearest(Vector3 from, Vector3 dir, float reach, out RaycastHit nearest)
        {
            nearest = default;
            int n = Physics.RaycastNonAlloc(from, dir, stepHits, reach, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            float best = float.PositiveInfinity;
            for (int i = 0; i < n; i++)
            {
                var h = stepHits[i];
                if (h.distance >= best || !IsLevel(h.collider)) continue;
                best = h.distance;
                nearest = h;
            }
            return !float.IsPositiveInfinity(best);
        }

        private static float FlatDistance(Vector3 a, Vector3 b)
        {
            a.y = b.y;
            return Vector3.Distance(a, b);
        }

        // Step off (or hang and let go), then the airborne arc down to the end point
        private IEnumerator Drop(Vector3 start, Vector3 end)
        {
            Quaternion face = Flat(end - start, transform.rotation);
            yield return Turn(face);
            float drop = transform.position.y - end.y;
            // Walk up to the edge first: the link starts back from it, where the NavMesh stops
            if (FindStep(start, end, out var edge))
                yield return Walk(transform.position, edge - face * Vector3.forward * edgeInset);

            if (hasStates)
            {
                TakeHands();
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

            yield return Fall(end, face);
        }

        // Ballistic arc from here: small hop up, gravity down, constant speed across. Turns to this facing on the way.
        private IEnumerator Fall(Vector3 end, Quaternion face)
        {
            Vector3 from = transform.position;
            Quaternion turnFrom = facing;
            float h = from.y - end.y;
            float v = hopSpeed;
            float time = (v + Mathf.Sqrt(v * v + 2f * fallGravity * Mathf.Max(0f, h))) / fallGravity;
            time = Mathf.Max(0.1f, time);
            Vector3 across = end - from;
            across.y = 0f;
            for (float t = 0f; t < time; t += Time.deltaTime)
            {
                Vector3 p = from + across * (t / time);
                p.y = from.y + v * t - 0.5f * fallGravity * t * t;
                transform.position = p;
                facing = Quaternion.Slerp(turnFrom, face, t / time);
                yield return null;
            }
            transform.position = end;
            facing = face;
        }

        private IEnumerator LandAndRecover(float drop)
        {
            if (!hasStates) yield break;
            int land = drop >= hardLandHeight ? HardLandHash : LandHash;
            Play(land, 0.05f);
            yield return Until(land, landExitAt);
            // Mostly back in its standing pose before the agent runs off with it
            Resume(blendOut);
            for (float t = 0f; t < blendOut * 0.5f; t += Time.deltaTime) yield return null;
        }

        // Walks straight across. From rest: picks up speed as the last clip blends out, so it isn't moving while still
        // getting up. Carry on: ends at speed, for the agent to take over.
        private IEnumerator Walk(Vector3 from, Vector3 to, bool fromRest = false, bool carryOn = false)
        {
            // At least the pace it arrived with: its orders can change to a slow walk half way across
            float speed = Mathf.Max(1f, nav.speed, arrivalPace);
            float distance = Vector3.Distance(from, to);
            Vector3 dir = distance > 0.001f ? (to - from) / distance : Vector3.zero;
            float ramp = fromRest ? Mathf.Max(0.01f, blendOut) : 0f;
            for (float t = 0f; ; t += Time.deltaTime)
            {
                float gone = t < ramp ? speed * t * t / (2f * ramp) : speed * (t - ramp * 0.5f);
                if (gone >= distance) break;
                transform.position = from + dir * gone;
                SetWalk(dir * (t < ramp ? speed * t / ramp : speed));
                yield return null;
            }
            transform.position = to;
            if (!carryOn) SetWalk(Vector3.zero);
        }

        // What the leg animation sees while this moves the body
        private void SetWalk(Vector3 velocity)
        {
            if (mover != null) mover.TraversalVelocity = velocity;
        }

        // Turns to face down the link, then holds that facing (LateUpdate) for the rest of the crossing
        private IEnumerator Turn(Quaternion face)
        {
            float speed = Mathf.Max(turnSpeed, nav.angularSpeed);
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
            SetWalk(Vector3.zero);
            if (melee != null) melee.CancelSwing();
            startedAt = Time.time;
            timeLimit = crossingTimeout;
            holdFacing = false;
            arrivalPace = nav.speed;
            // The agent writes its own position onto the body every frame, which would undo the root motion and
            // the arc: take position away from it for the crossing (given back, at the link end, when done)
            if (nav.enabled && nav.updatePosition)
            {
                fullRadius = nav.radius;
                nav.updatePosition = false;
                heldAgent = true;
            }
            // Checked each time: the controller can be swapped at runtime (weapon override controllers)
            hasStates = animator != null && animator.isActiveAndEnabled && animator.runtimeAnimatorController != null
                        && animator.HasState(0, StepOffHash) && IsSetUp();
            if (!hasStates) return;
            animator.SetFloat(JumpSpeedHash, jumpSpeed);
            // Straight from one crossing into the next, the last clip is still blending out: keep what it was going back to
            int state = animator.GetCurrentAnimatorStateInfo(0).fullPathHash;
            if (!IsTraverseState(state)) resumeHash = state;
        }

        // The controller has the parameters the clips run on. Says so once when it doesn't, instead of on every frame.
        private bool IsSetUp()
        {
            var controller = animator.runtimeAnimatorController;
            if (controller == checkedController) return setUp;
            checkedController = controller;
            int found = 0;
            foreach (var p in animator.parameters)
                if (p.nameHash == JumpSpeedHash || p.nameHash == EdgeTimeHash || p.nameHash == WallTimeHash) found++;
            setUp = found == 3;
            if (!setUp)
                Debug.LogWarning($"[EnemyTraversal] {controller.name} is out of date, so {name} crosses without clips. " +
                                 "Run FPS0 > Enemies > Set Up Traversal Animations.", this);
            return setUp;
        }

        private void Finish()
        {
            running = null;
            holdFacing = false;
            onLink = false;
            LeaveLane();
            ReleaseAgent(true);
            RestoreAnimator(true);
            if (mover == null) return;
            // Keep the pace it was walking at, so the legs don't stop and start again
            if (nav.isActiveAndEnabled && nav.isOnNavMesh) nav.velocity = mover.TraversalVelocity;
            mover.Traversing = false;
        }

        private void Stop()
        {
            if (running != null) StopCoroutine(running);
            bool was = running != null;
            running = null;
            holdFacing = false;
            onLink = false;
            LeaveLane();
            ReleaseAgent(false);
            SetRootMotion(false);
            if (was) RestoreAnimator(false);
            if (mover != null) mover.Traversing = false;
            // An entry cut short (death, despawn) leaves the agent off; the spawner warps it back on
            if (was && nav != null && !nav.enabled) nav.enabled = true;
        }

        // Gives position back to the agent. Arrived: the agent is brought to the body. Cut short (death part way up):
        // the body stays where it is.
        private void ReleaseAgent(bool arrived)
        {
            if (!heldAgent || nav == null) return;
            heldAgent = false;
            nav.radius = fullRadius;
            Vector3 body = transform.position;
            if (arrived && nav.enabled && nav.isOnNavMesh)
            {
                // Setting nextPosition only slides the agent along the NavMesh, so from the foot of a wall it could never
                // reach the top and pulled the body back down: warp when it isn't already here
                if (nav.isOnOffMeshLink || (nav.nextPosition - transform.position).sqrMagnitude > 0.04f) nav.Warp(transform.position);
                else nav.nextPosition = transform.position;
            }
            nav.updatePosition = true;
            if (!arrived) transform.position = body;
        }

        private void RestoreAnimator(bool blend)
        {
            SetRootMotion(false);
            FreeHands();
            if (!hasStates || animator == null || !animator.isActiveAndEnabled) return;
            // Cut short: straight back to their usual weight instead of fading
            if (!blend && layerFade < 1f && layerWeights != null)
            {
                layerFade = 1f;
                for (int i = 1; i < animator.layerCount && i < layerWeights.Length; i++) animator.SetLayerWeight(i, layerWeights[i]);
            }
            Resume(blend ? blendOut : 0f);
        }

        // Back to the state it was in before the crossing, unless it is already there. The hands are free again.
        private void Resume(float blend)
        {
            FreeHands();
            if (!hasStates || resumeHash == 0 || !animator.HasState(0, resumeHash)) return;
            var next = animator.GetNextAnimatorStateInfo(0);
            if (blend > 0f && (animator.IsInTransition(0) ? next : animator.GetCurrentAnimatorStateInfo(0)).fullPathHash == resumeHash) return;
            if (blend > 0f) animator.CrossFadeInFixedTime(resumeHash, blend, 0);
            else animator.Play(resumeHash, 0, 0f);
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

        // Room for a crowd: each enemy in the way can fill several of these
        private static readonly RaycastHit[] stepHits = new RaycastHit[64];

        // Floors and walls, not enemies, corpses, the player or loose objects. Without this an enemy climbing overhead
        // was taken for the ledge, and the next one climbed the air under it.
        private static bool IsLevel(Collider c)
            => c.attachedRigidbody == null && !(c is CharacterController) && c.GetComponentInParent<ICombatant>() == null
               && c.GetComponentInParent<NavMeshAgent>() == null;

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
                    if (h.distance >= best || !IsLevel(h.collider)) continue;
                    best = h.distance;
                    groundY = h.point.y;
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
               || h == ClimbLowHash || h == JumpUpHash || h == WallUpHash || h == WallDownHash || h == OverTopHash || h == OverEdgeHash || h == OntoWallHash;

        private static Quaternion Flat(Vector3 dir, Quaternion fallback)
        {
            dir.y = 0f;
            return dir.sqrMagnitude > 0.0001f ? Quaternion.LookRotation(dir) : fallback;
        }
    }
}
