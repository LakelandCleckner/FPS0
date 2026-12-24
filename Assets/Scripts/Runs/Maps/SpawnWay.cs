using UnityEngine;
using Combat.Encounters;

namespace Combat.Runs
{
    // One place a squad can come in on a map: a spawn point, a climb or drop-in entry, or a spawn door.
    public readonly struct SpawnWay
    {
        public readonly Transform At;
        // Set only when it can be played; an entry with no start point is a plain spawn point
        public readonly EntryMarker Entry;
        public readonly SpawnDoor Door;

        public SpawnWay(Transform at) { At = at; Entry = null; Door = null; }
        public SpawnWay(EntryMarker entry) { At = entry.transform; Entry = entry.Start != null ? entry : null; Door = null; }
        public SpawnWay(SpawnDoor door) { At = door.transform; Entry = null; Door = door; }

        public bool IsEntry => Entry != null || Door != null;

        // Where enemies first appear, at their feet
        public Vector3 From
        {
            get
            {
                if (Entry != null) return Entry.From;
                return Door != null && Door.SpawnPoint != null ? Door.SpawnPoint.position : At.position;
            }
        }
    }
}
