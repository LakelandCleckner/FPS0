using Unity.AI.Navigation;
using UnityEngine;

namespace Combat.AI
{
    public enum TraversalDirection
    {
        Both,
        UpOnly,
        DownOnly,
    }

    public enum GoingDownMove
    {
        Drop,
        ClimbDown,
    }

    // Sits next to a NavMeshLink and says which way enemies may cross it, and how they go down it.
    // The link's own Bidirectional box and the order of its ends are set from here. Links without this
    // component keep their own settings and are dropped off when crossed downward.
    [RequireComponent(typeof(NavMeshLink))]
    [DisallowMultipleComponent]
    public class TraversalLink : MonoBehaviour
    {
        [Tooltip("Which way enemies may cross. Up and down come from the heights of the link's two ends.")]
        [SerializeField] private TraversalDirection direction = TraversalDirection.Both;
        [Tooltip("Drop: step off and fall. Climb Down: back over the edge and climb down the wall.\n" +
                 "Climb Down needs a solid, near-vertical wall under the edge; without one the enemy drops.")]
        [SerializeField] private GoingDownMove goingDown = GoingDownMove.Drop;

        public TraversalDirection Direction => direction;
        public GoingDownMove GoingDown => goingDown;

        private void OnEnable() => Apply();

        private void OnValidate() => Apply();

        // For tools that build links
        public void Set(TraversalDirection newDirection, GoingDownMove newGoingDown)
        {
            direction = newDirection;
            goingDown = newGoingDown;
            Apply();
        }

        // A one-way link runs from its start to its end, so the start has to be the top or the bottom to match
        private void Apply()
        {
            var link = GetComponent<NavMeshLink>();
            if (link == null) return;

            bool both = direction == TraversalDirection.Both;
            if (link.bidirectional != both)
            {
                link.bidirectional = both;
                MarkChanged(link);
            }

            float rise = EndOf(link).y - StartOf(link).y;
            if ((direction == TraversalDirection.UpOnly && rise < 0f) || (direction == TraversalDirection.DownOnly && rise > 0f))
            {
                (link.startPoint, link.endPoint) = (link.endPoint, link.startPoint);
                (link.startTransform, link.endTransform) = (link.endTransform, link.startTransform);
                MarkChanged(link);
            }
        }

        private static void MarkChanged(NavMeshLink link)
        {
#if UNITY_EDITOR
            if (!Application.isPlaying) UnityEditor.EditorUtility.SetDirty(link);
#endif
        }

        // World ends, as the link works them out: its scale is never used
        internal static Vector3 StartOf(NavMeshLink link) => link.startTransform != null
            ? link.startTransform.position : link.transform.position + link.transform.rotation * link.startPoint;

        internal static Vector3 EndOf(NavMeshLink link) => link.endTransform != null
            ? link.endTransform.position : link.transform.position + link.transform.rotation * link.endPoint;

#if UNITY_EDITOR
        // An arrowhead at each end enemies can arrive at: green going up, orange going down
        private void OnDrawGizmos()
        {
            var link = GetComponent<NavMeshLink>();
            if (link == null) return;
            Vector3 a = StartOf(link), b = EndOf(link);
            Vector3 top = a.y >= b.y ? a : b, bottom = a.y >= b.y ? b : a;
            if ((top - bottom).sqrMagnitude < 0.01f) return;
            if (direction != TraversalDirection.DownOnly) Arrow(bottom, top, Color.green);
            if (direction != TraversalDirection.UpOnly) Arrow(top, bottom, new Color(1f, 0.55f, 0f));
        }

        private static void Arrow(Vector3 from, Vector3 to, Color color)
        {
            Gizmos.color = color;
            Gizmos.DrawLine(from, to);
            Vector3 dir = (to - from).normalized;
            Vector3 side = Vector3.Cross(dir, Vector3.up);
            side = side.sqrMagnitude > 0.001f ? side.normalized : Vector3.right;
            Gizmos.DrawLine(to, to - dir * 0.5f + side * 0.25f);
            Gizmos.DrawLine(to, to - dir * 0.5f - side * 0.25f);
        }
#endif
    }
}
