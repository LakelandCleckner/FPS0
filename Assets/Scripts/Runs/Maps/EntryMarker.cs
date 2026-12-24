using UnityEngine;

namespace Combat.Runs
{
    public enum EntryKind { Climb, DropIn }

    // A climb or drop-in entry (fence, ledge, overpass). The marker is where the enemy ends up, on the NavMesh.
    // Start is where it comes from: the lip it pulls up over (climb) or the top it steps off (drop-in).
    // Without a start it is a plain spawn point.
    public class EntryMarker : MapMarker
    {
        [SerializeField] private EntryKind kind = EntryKind.Climb;
        [Tooltip("Climb: the top edge of the wall, where the hands grip. Drop-in: the spot on the ledge it steps off from.")]
        [SerializeField] private Transform start;

        public EntryKind Kind => kind;
        public Transform Start => start;

        // A climber starts this far under the lip and this far back from it, as in EnemyTraversal
        private const float ClimbReach = 2.3f, ClimbGap = 0.35f;

        // Where the enemy's feet are when it appears
        public Vector3 From
        {
            get
            {
                if (start == null) return transform.position;
                if (kind == EntryKind.DropIn) return start.position;
                Vector3 back = start.position - transform.position;
                back.y = 0f;
                return start.position + back.normalized * ClimbGap + Vector3.down * ClimbReach;
            }
        }
        public override Color GizmoColor => new Color(1f, 0.6f, 0.2f, 1f);

        protected override void OnDrawGizmos()
        {
            base.OnDrawGizmos();
            Vector3 p = transform.position;
            Gizmos.color = GizmoColor;
            if (start != null)
            {
                // Path from the start to the marker
                Vector3 s = start.position;
                Gizmos.DrawWireCube(s, Vector3.one * 0.3f);
                if (kind == EntryKind.Climb) Gizmos.DrawLine(s, new Vector3(p.x, s.y, p.z));
                else Gizmos.DrawLine(s, new Vector3(s.x, p.y, s.z));
                Gizmos.DrawLine(kind == EntryKind.Climb ? new Vector3(p.x, s.y, p.z) : new Vector3(s.x, p.y, s.z), p);
                return;
            }
            // No start yet: drop-ins show a line down, climbs a line up
            Vector3 top = p + Vector3.up * (Height + 1f);
            if (kind == EntryKind.DropIn) Gizmos.DrawLine(top + Vector3.up * 2f, top);
            else Gizmos.DrawLine(p + Vector3.up * Height, top);
        }
    }
}
