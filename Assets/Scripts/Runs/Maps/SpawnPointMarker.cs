using UnityEngine;

namespace Combat.Runs
{
    // A hidden spot an enemy appears at.
    public class SpawnPointMarker : MapMarker
    {
        public override Color GizmoColor => new Color(1f, 0.35f, 0.3f, 1f);
    }
}
