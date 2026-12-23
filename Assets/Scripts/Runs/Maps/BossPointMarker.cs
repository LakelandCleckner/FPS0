using UnityEngine;

namespace Combat.Runs
{
    // Where the boss can spawn, with the boss area that seals once the player is inside.
    public class BossPointMarker : MapMarker
    {
        [Tooltip("Boss area size in metres, centred on the marker, resting on the ground.")]
        [SerializeField] private Vector3 areaSize = new Vector3(40f, 12f, 40f);

        public Vector3 AreaSize => areaSize;
        public override Color GizmoColor => new Color(0.75f, 0.35f, 1f, 1f);

        // True when the point is inside the boss area.
        public bool Contains(Vector3 point) => Contains(point, 0f);

        // The same, at least inset metres from the area's sides.
        public bool Contains(Vector3 point, float inset)
        {
            Vector3 local = Quaternion.Inverse(Facing) * (point - transform.position);
            return Mathf.Abs(local.x) <= areaSize.x * 0.5f - inset && Mathf.Abs(local.z) <= areaSize.z * 0.5f - inset
                   && local.y >= -1f && local.y <= areaSize.y;
        }

        // The area as world bounds, pulled in from its sides.
        public Bounds Area(float inset)
        {
            Vector3 s = areaSize - new Vector3(inset * 2f, 0f, inset * 2f);
            Vector3 c = transform.position + Vector3.up * areaSize.y * 0.5f;
            var b = new Bounds(c, new Vector3(0f, areaSize.y, 0f));
            foreach (float x in Sides)
                foreach (float z in Sides)
                    b.Encapsulate(c + Facing * new Vector3(s.x * x, 0f, s.z * z));
            return b;
        }

        private static readonly float[] Sides = { -0.5f, 0.5f };

        protected override void OnDrawGizmos()
        {
            base.OnDrawGizmos();
            var old = Gizmos.matrix;
            Gizmos.matrix = Matrix4x4.TRS(transform.position, Facing, Vector3.one);
            Gizmos.color = GizmoColor;
            Gizmos.DrawWireCube(Vector3.up * areaSize.y * 0.5f, areaSize);
            Gizmos.matrix = old;
        }

        private void OnValidate()
        {
            areaSize = Vector3.Max(areaSize, new Vector3(4f, 3f, 4f));
        }
    }
}
