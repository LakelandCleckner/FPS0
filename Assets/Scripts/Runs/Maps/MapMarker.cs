using UnityEngine;

namespace Combat.Runs
{
    // Base for the markers placed in a map scene: a standing figure and a facing arrow in the Scene view.
    public abstract class MapMarker : MonoBehaviour
    {
        protected const float Height = 2f;

        public abstract Color GizmoColor { get; }

        // Facing on the ground plane.
        public Quaternion Facing
        {
            get
            {
                Vector3 f = transform.forward;
                f.y = 0f;
                return f.sqrMagnitude > 0.0001f ? Quaternion.LookRotation(f) : Quaternion.identity;
            }
        }

        protected virtual void OnDrawGizmos()
        {
            Vector3 p = transform.position;
            Gizmos.color = GizmoColor;
            Gizmos.DrawWireSphere(p + Vector3.up * 0.25f, 0.25f);
            Gizmos.DrawLine(p, p + Vector3.up * Height);
            Gizmos.DrawWireSphere(p + Vector3.up * Height, 0.2f);
            Vector3 f = Facing * Vector3.forward;
            Vector3 mid = p + Vector3.up * Height * 0.6f;
            Gizmos.DrawLine(mid, mid + f);
            Gizmos.DrawLine(mid + f, mid + f * 0.7f + Vector3.up * 0.2f);
            Gizmos.DrawLine(mid + f, mid + f * 0.7f - Vector3.up * 0.2f);
        }
    }
}
