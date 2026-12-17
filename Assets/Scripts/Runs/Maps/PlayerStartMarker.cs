using UnityEngine;

namespace Combat.Runs
{
    // Where the player stands when the map loads; also the respawn fallback.
    public class PlayerStartMarker : MapMarker
    {
        public override Color GizmoColor => new Color(0.3f, 0.6f, 1f, 1f);
    }
}
