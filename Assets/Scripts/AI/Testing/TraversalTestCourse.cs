#if UNITY_EDITOR
using System.Text;
using Unity.AI.Navigation;
using UnityEngine;
using UnityEngine.AI;
using Combat.AI;

namespace Combat.Testing
{
    // Temporary: the traversal test course built by FPS0/Enemies/Build Traversal Test Course.
    // Bakes its own NavMesh on play, re-registers the links on it, wakes the enemies, and logs what each
    // link and enemy is doing so a stuck enemy shows why. Sends each shooter back and forth between the ends of its wall
    // by moving its combat zone, the same way encounter rooms keep enemies inside. Delete with the course.
    [DefaultExecutionOrder(-500)]
    public class TraversalTestCourse : MonoBehaviour
    {
        [SerializeField] private NavMeshSurface surface;
        [SerializeField] private GameObject[] enemies;
        [SerializeField, Min(0.5f)] private float logEvery = 2f;
        [SerializeField] private Shooter[] shooters;
        [Tooltip("How long a shooter stays at one end of its wall before it is sent to the other (s).")]
        [SerializeField, Min(0f)] private float shooterStay = 5f;
        [SerializeField, HideInInspector] private float zoneSize = 6f;

        [System.Serializable]
        private class Shooter
        {
            public GameObject enemy;
            public Vector3 top, bottom; // ends of its wall, from the course centre
            public bool onTop;          // the end it is sent to
            [System.NonSerialized] public EnemyBrain Brain;
            [System.NonSerialized] public EnemyTraversal Traversal;
            [System.NonSerialized] public float LeaveAt = -1f; // below 0 = not there yet
        }

        private NavMeshLink[] links;
        private float nextLog;

        private void Awake()
        {
            if (surface != null)
            {
                surface.BuildNavMesh();
                // The surface hasn't run OnEnable yet, so the build isn't live: add it now, before anything spawns
                surface.AddData();
            }
            // Links enabled before the NavMesh existed may not have joined it: re-register them on it
            links = GetComponentsInChildren<NavMeshLink>(true);
            foreach (var l in links) { l.enabled = false; l.enabled = true; }
            foreach (var e in enemies) if (e != null) e.SetActive(true);
        }

        private void Start()
        {
            // Does a path go through each link? Complete = the link is joined to the NavMesh at both ends.
            var sb = new StringBuilder("[TraversalTest] Links:");
            var path = new NavMeshPath();
            foreach (var l in links)
            {
                Vector3 a = l.transform.TransformPoint(l.startPoint), b = l.transform.TransformPoint(l.endPoint);
                bool okA = NavMesh.SamplePosition(a, out var ha, 1f, NavMesh.AllAreas);
                bool okB = NavMesh.SamplePosition(b, out var hb, 1f, NavMesh.AllAreas);
                string status = okA && okB && NavMesh.CalculatePath(ha.position, hb.position, NavMesh.AllAreas, path)
                    ? $"{path.status}, {path.corners.Length} corners" : $"end off NavMesh (start {okA}, end {okB})";
                sb.Append($"\n  {l.name}: {status}");
            }
            Debug.Log(sb.ToString(), this);

            if (shooters == null) return;
            foreach (var s in shooters)
            {
                if (s.enemy == null) continue;
                s.Brain = s.enemy.GetComponentInChildren<EnemyBrain>();
                s.Traversal = s.enemy.GetComponentInChildren<EnemyTraversal>();
                SendShooter(s);
            }
        }

        // Its firing points have to be inside the zone, so it walks there, over the link
        private void SendShooter(Shooter s)
        {
            if (s.Brain == null) return;
            s.LeaveAt = -1f;
            Vector3 centre = transform.TransformPoint(s.onTop ? s.top : s.bottom);
            s.Brain.SetCombatZone(new Bounds(centre, new Vector3(zoneSize, 20f, zoneSize)));
        }

        private void UpdateShooters()
        {
            if (shooters == null || !AITargets.PlayerAlive) return;
            foreach (var s in shooters)
            {
                if (s.enemy == null || !s.enemy.activeInHierarchy || s.Brain == null) continue;
                // It only fights, and moves, once it knows about the player
                var per = s.Brain.Perception;
                if (per != null && !per.HasTarget) per.HearNoise(AITargets.FeetOf(AITargets.Player), AITargets.Player);

                bool arrived = s.Brain.InZone(s.enemy.transform.position) && (s.Traversal == null || !s.Traversal.Busy);
                if (!arrived) continue;
                if (s.LeaveAt < 0f) s.LeaveAt = Time.time + shooterStay;
                if (Time.time < s.LeaveAt) continue;
                s.onTop = !s.onTop;
                SendShooter(s);
            }
        }

        private void Update()
        {
            UpdateShooters();
            if (Time.time < nextLog) return;
            nextLog = Time.time + logEvery;
            var sb = new StringBuilder("[TraversalTest] Enemies:");
            foreach (var e in enemies)
            {
                if (e == null || !e.activeInHierarchy) continue;
                var nav = e.GetComponentInChildren<NavMeshAgent>();
                var per = e.GetComponentInChildren<EnemyPerception>();
                var trav = e.GetComponentInChildren<EnemyTraversal>();
                sb.Append($"\n  {e.name} at {e.transform.localPosition:F1}: ");
                sb.Append(per == null ? "no perception" : $"target {per.HasTarget}, lastKnown {per.HasLastKnown}");
                if (nav == null) { sb.Append(", no agent"); continue; }
                sb.Append(!nav.isActiveAndEnabled ? ", agent off" : !nav.isOnNavMesh ? ", agent not on NavMesh" :
                    $", path {(nav.hasPath ? nav.pathStatus.ToString() : "none")}, left {nav.remainingDistance:F1} m, " +
                    $"stopped {nav.isStopped}, on link {nav.isOnOffMeshLink}, auto-cross {nav.autoTraverseOffMeshLink}, " +
                    $"dest {(nav.destination - transform.position):F1}");
                sb.Append(trav == null ? ", NO EnemyTraversal" : trav.Busy ? ", traversing" : "");
            }
            Debug.Log(sb.ToString(), this);
        }
    }
}
#endif
