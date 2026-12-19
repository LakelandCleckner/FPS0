using UnityEngine;

namespace Combat.Runs
{
    // Where a dead player can come back; only used while no enemy is near it or can see it.
    public class RespawnPointMarker : MapMarker
    {
        public override Color GizmoColor => new Color(0.3f, 1f, 0.85f, 1f);
    }
}
