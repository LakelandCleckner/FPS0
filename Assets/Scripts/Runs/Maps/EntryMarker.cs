using UnityEngine;

namespace Combat.Runs
{
    public enum EntryKind { Climb, DropIn }

    // A climb or drop-in entry (fence, ledge, overpass). Acts as a spawn point until the animations exist.
    public class EntryMarker : MapMarker
    {
        [SerializeField] private EntryKind kind = EntryKind.Climb;

        public EntryKind Kind => kind;
        public override Color GizmoColor => new Color(1f, 0.6f, 0.2f, 1f);

        protected override void OnDrawGizmos()
        {
            base.OnDrawGizmos();
            Vector3 p = transform.position;
            Gizmos.color = GizmoColor;
            // Drop-ins show a line down, climbs a line up
            Vector3 top = p + Vector3.up * (Height + 1f);
            if (kind == EntryKind.DropIn) Gizmos.DrawLine(top + Vector3.up * 2f, top);
            else Gizmos.DrawLine(p + Vector3.up * Height, top);
        }
    }
}
