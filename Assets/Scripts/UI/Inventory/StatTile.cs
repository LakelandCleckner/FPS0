using System;
using UnityEngine.EventSystems;

namespace Combat.UI
{
    // One stat on the Character tab. Left and right take back and spend points, up and down go to the next stat.
    public class StatTile : UITile
    {
        // Null for a stat that takes no points
        public Action<int> Stepped { get; set; }

        public override void OnMove(AxisEventData e)
        {
            if (e.moveDir == MoveDirection.Left) Stepped?.Invoke(-1);
            else if (e.moveDir == MoveDirection.Right) Stepped?.Invoke(1);
            else base.OnMove(e);
        }
    }
}
