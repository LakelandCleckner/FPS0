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
    // link and enemy is doing so a stuck enemy shows why. Delete with the course.
    [DefaultExecutionOrder(-500)]
    public class TraversalTestCourse : MonoBehaviour
    {
        [SerializeField] private NavMeshSurface surface;
        [SerializeField] private GameObject[] enemies;
        [SerializeField, Min(0.5f)] private float logEvery = 2f;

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
        }

        private void Update()
        {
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
