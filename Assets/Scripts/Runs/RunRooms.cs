using System.Collections.Generic;
using UnityEngine;
using Combat.Encounters;

namespace Combat.Runs
{
    // Endless rooms for a run: the first is built when the run starts, the next one whenever the player enters the newest,
    // and rooms two behind are removed with their enemies. The run ending clears them all and sends the player back.
    [RequireComponent(typeof(RunManager))]
    public class RunRooms : MonoBehaviour
    {
        [Tooltip("Rooms kept behind the one the player is in.")]
        [Min(0)] [SerializeField] private int keepBehind = 1;

        private sealed class Room
        {
            public EncounterRoom Data;
            public Encounter Encounter;
            public GameObject Corridor;
            public int Index;
        }

        private RunManager run;
        private readonly List<Room> rooms = new List<Room>();
        private Transform player;
        private Vector3 hubPosition;
        private Quaternion hubRotation;
        private int nextIndex;

        public int RoomsEntered { get; private set; }

        private void Awake() => run = GetComponent<RunManager>();

        private void OnEnable()
        {
            run.Started += HandleStarted;
            run.Ended += HandleEnded;
        }

        private void OnDisable()
        {
            run.Started -= HandleStarted;
            run.Ended -= HandleEnded;
        }

        private void HandleStarted(RunManager r)
        {
            var s = r.Settings;
            if (s == null || s.roomSettings == null) { Debug.LogError("[RunRooms] Run settings need room settings."); return; }
            ClearRooms();
            FindPlayer();
            if (player != null) { hubPosition = player.position; hubRotation = player.rotation; }

            nextIndex = 0;
            RoomsEntered = 0;
            var first = AddRoom(transform.position + s.roomOrigin);
            if (player != null && first != null)
            {
                var d = first.Data;
                TeleportFeet(EntranceFeet(d), Quaternion.identity);
            }
        }

        private void HandleEnded(RunManager r)
        {
            ClearRooms();
            if (player != null) Teleport(hubPosition, hubRotation);
        }

        // Builds the next room past the newest one, or at origin for the first.
        private Room AddRoom(Vector3 firstOrigin)
        {
            var s = run.Settings;
            var prev = rooms.Count > 0 ? rooms[rooms.Count - 1] : null;
            var go = EncounterRoomGenerator.Generate(s.roomSettings, Random.Range(1, int.MaxValue), firstOrigin, null, true, s.RoomBudget(run.RunTier));
            var room = new Room { Data = go.GetComponent<EncounterRoom>(), Encounter = go.GetComponent<Encounter>(), Index = nextIndex++ };

            if (prev != null)
            {
                // Exit and entrance face each other across the two rooms' floor margins, which meet in the middle.
                float gap = EncounterRoomGenerator.FloorMargin(s.roomSettings) * 2f;
                Vector3 p = prev.Data.transform.position;
                float fromZ = prev.Data.depth * 0.5f;
                float toZ = fromZ + gap;
                go.transform.position = p + new Vector3(0f, 0f, toZ + room.Data.depth * 0.5f);
                room.Corridor = EncounterRoomGenerator.BuildCorridor(null, s.roomSettings, p, fromZ, toZ);
            }

            int index = room.Index;
            room.Encounter.onStarted.AddListener(() => HandleEntered(index));
            rooms.Add(room);
            return room;
        }

        private void HandleEntered(int index)
        {
            if (!run.InRun) return;
            RoomsEntered++;
            if (rooms.Count > 0 && rooms[rooms.Count - 1].Index == index) AddRoom(Vector3.zero);
            for (int i = rooms.Count - 1; i >= 0; i--)
                if (rooms[i].Index < index - keepBehind) Remove(i);
        }

        private void Remove(int i)
        {
            var r = rooms[i];
            rooms.RemoveAt(i);
            if (r.Encounter != null) r.Encounter.DespawnAll();
            if (r.Data != null) Destroy(r.Data.gameObject);
            if (r.Corridor != null) Destroy(r.Corridor);
        }

        private void ClearRooms()
        {
            for (int i = rooms.Count - 1; i >= 0; i--) Remove(i);
        }

        // The room the player is standing in, or null.
        public EncounterRoom CurrentRoom
        {
            get
            {
                if (player == null) return null;
                foreach (var r in rooms)
                    if (r.Encounter != null && r.Encounter.Zone.Contains(player.position)) return r.Data;
                return null;
            }
        }

        // Entrance of the room the player is in (or the newest), for respawning.
        public bool TryGetRespawn(out Vector3 position)
        {
            var d = CurrentRoom;
            if (d == null && rooms.Count > 0) d = rooms[rooms.Count - 1].Data;
            position = d != null ? EntranceFeet(d) : Vector3.zero;
            return d != null;
        }

        // Floor point just inside a room's entrance.
        private static Vector3 EntranceFeet(EncounterRoom d) => d.transform.position + new Vector3(0f, 0.05f, -d.depth * 0.5f + 3f);

        private void FindPlayer()
        {
            var movement = FindFirstObjectByType<PlayerMovement>();
            player = movement != null ? movement.transform : null;
        }

        // Feet go to the given floor point, so the capsule never starts inside the floor.
        public void TeleportFeet(Vector3 feet, Quaternion rotation)
        {
            if (player == null) return;
            var cc = player.GetComponent<CharacterController>();
            Vector3 offset = Vector3.zero;
            if (cc != null)
            {
                Vector3 bottom = player.TransformPoint(cc.center) - Vector3.up * (cc.height * 0.5f * player.lossyScale.y);
                offset = player.position - bottom + Vector3.up * (cc.skinWidth + 0.05f);
            }
            Teleport(feet + offset, rotation);
        }

        public void Teleport(Vector3 position, Quaternion rotation)
        {
            if (player == null) return;
            var cc = player.GetComponent<CharacterController>();
            if (cc != null) cc.enabled = false;
            player.SetPositionAndRotation(position, rotation);
            Physics.SyncTransforms();
            if (cc != null) cc.enabled = true;
        }
    }
}
