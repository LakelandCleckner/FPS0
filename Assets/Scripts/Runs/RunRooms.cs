using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Combat.AI;
using Combat.Encounters;
using Combat.Spawning;

namespace Combat.Runs
{
    // Endless rooms for a run: the first is built when the run starts, the next one whenever the player enters the newest,
    // and rooms two behind are removed with their enemies. A full bar turns the next room into the boss room, which seals
    // once the player is inside and spawns the boss; killing it clears the run. The run ending clears them all and sends the player back.
    [RequireComponent(typeof(RunManager))]
    public class RunRooms : MonoBehaviour, IRunSpace
    {
        [Tooltip("Rooms kept behind the one the player is in.")]
        [Min(0)] [SerializeField] private int keepBehind = 1;
        [Tooltip("How far past the boss room's entrance the player walks before it seals.")]
        [Min(0.5f)] [SerializeField] private float sealDepth = 3f;

        private sealed class Room
        {
            public EncounterRoom Data;
            public Encounter Encounter;
            public GameObject Corridor;
            public int Index;
            public bool Entered;
        }

        private RunManager run;
        private readonly List<Room> rooms = new List<Room>();
        private Transform player;
        private Vector3 hubPosition;
        private Quaternion hubRotation;
        private int nextIndex;
        private Room bossRoom;
        private bool bossPending;
        private EnemyBrain boss;

        public int RoomsEntered { get; private set; }
        public EnemyBrain Boss => boss;
        public EncounterRoom BossRoom => bossRoom != null ? bossRoom.Data : null;
        public bool Ready => true;

        // The boss room is always the next room.
        public bool TryGetBossWaypoint(out Vector3 at)
        {
            at = Vector3.zero;
            return false;
        }

        // Rooms build when the run starts; nothing to load first.
        public IEnumerator Prepare(RunManager r) => null;

        // Only the space picked for the run reacts to it.
        private bool Mine => ReferenceEquals(run.Space, this);

        private void Awake() => run = GetComponent<RunManager>();

        private void OnEnable()
        {
            run.Started += HandleStarted;
            run.Ended += HandleEnded;
            run.ProgressFilled += HandleFilled;
            run.Died += HandleDied;
            EnemyBrain.Killed += HandleKilled;
        }

        private void OnDisable()
        {
            run.Started -= HandleStarted;
            run.Ended -= HandleEnded;
            run.ProgressFilled -= HandleFilled;
            run.Died -= HandleDied;
            EnemyBrain.Killed -= HandleKilled;
        }

        // A death at the boss heals it to full.
        private void HandleDied(RunManager r)
        {
            if (!Mine) return;
            if (r.Current != RunManager.State.Boss || boss == null) return;
            var h = boss.GetComponent<CombatantHealth>();
            if (h != null) h.Heal(h.MaxHealth);
        }

        private void HandleStarted(RunManager r)
        {
            if (!Mine) return;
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
            if (!Mine) return;
            ClearRooms();
            if (player != null) Teleport(hubPosition, hubRotation);
        }

        // The room ahead (never entered yet) is swapped for the boss room.
        private void HandleFilled(RunManager r)
        {
            if (!Mine || rooms.Count == 0 || bossRoom != null) return;
            if (rooms.Count > 1 && !rooms[rooms.Count - 1].Entered) Remove(rooms.Count - 1);
            AddRoom(Vector3.zero, true);
        }

        // Builds the next room past the newest one, or at origin for the first.
        private Room AddRoom(Vector3 firstOrigin, bool isBoss = false)
        {
            var s = run.Settings;
            var prev = rooms.Count > 0 ? rooms[rooms.Count - 1] : null;
            var go = EncounterRoomGenerator.Generate(s.roomSettings, Random.Range(1, int.MaxValue), firstOrigin, null, !isBoss, s.RoomBudget(run.RunTier), !isBoss);
            var room = new Room { Data = go.GetComponent<EncounterRoom>(), Encounter = go.GetComponent<Encounter>(), Index = nextIndex++ };

            if (prev != null)
            {
                // Exit and entrance face each other across the two rooms' floor margins, which meet in the middle.
                float gap = EncounterRoomGenerator.FloorMargin(s.roomSettings) * 2f;
                Vector3 p = prev.Data.transform.position;
                float fromZ = prev.Data.depth * 0.5f;
                float toZ = fromZ + gap;
                go.transform.position = p + new Vector3(0f, 0f, toZ + room.Data.depth * 0.5f);
                room.Corridor = EncounterRoomGenerator.BuildCorridor(null, s.roomSettings, p, fromZ, toZ, isBoss ? s.roomSettings.doorMaterial : null);
            }

            int index = room.Index;
            room.Encounter.onStarted.AddListener(() => HandleEntered(index));
            if (isBoss) { bossRoom = room; go.name = "Boss Room"; }
            rooms.Add(room);
            return room;
        }

        private void HandleEntered(int index)
        {
            if (!run.InRun) return;
            RoomsEntered++;
            var entered = rooms.Find(x => x.Index == index);
            if (entered != null) entered.Entered = true;
            if (bossRoom != null && bossRoom.Index == index) bossPending = true;
            else if (bossRoom == null && rooms.Count > 0 && rooms[rooms.Count - 1].Index == index) AddRoom(Vector3.zero);
            for (int i = rooms.Count - 1; i >= 0; i--)
                if (rooms[i].Index < index - keepBehind) Remove(i);
        }

        private void Update()
        {
            if (!bossPending || bossRoom == null || player == null) return;
            var d = bossRoom.Data;
            float z = d.transform.InverseTransformPoint(player.position).z;
            if (z < -d.depth * 0.5f + sealDepth) return;
            bossPending = false;
            EncounterRoomGenerator.BuildSeal(d.transform, run.Settings.roomSettings, d.depth);
            EncounterRoom.RebuildNavMesh(d.gameObject);
            SpawnBoss(bossRoom);
            run.BeginBoss();
        }

        private void SpawnBoss(Room room)
        {
            var def = run.Settings.PickBoss();
            var spawner = FindFirstObjectByType<EnemySpawner>();
            if (!def.IsSet || spawner == null) { Debug.LogError("[RunRooms] No boss to spawn: set bosses on the run settings and keep an EnemySpawner in the scene."); return; }
            var d = room.Data;
            Vector3 pos = d.transform.position + new Vector3(0f, 0.05f, d.depth * 0.2f);
            var handle = spawner.Spawn(def, pos, Quaternion.LookRotation(Vector3.back));
            boss = handle != null ? handle.GameObject.GetComponent<EnemyBrain>() : null;
            if (boss != null && room.Encounter != null) boss.SetCombatZone(room.Encounter.Zone);
            if (boss != null) EnsureOnNavMesh(boss, d);
        }

        // Rare spawns land off the NavMesh and stand still; move the boss onto it and log where it happened.
        private static void EnsureOnNavMesh(EnemyBrain b, EncounterRoom d)
        {
            var nav = b.GetComponent<UnityEngine.AI.NavMeshAgent>();
            if (nav == null || !nav.isActiveAndEnabled || nav.isOnNavMesh) return;
            Vector3 from = b.transform.position;
            bool fixedIt = UnityEngine.AI.NavMesh.SamplePosition(d.transform.position, out var hit, 10f, UnityEngine.AI.NavMesh.AllAreas)
                           && nav.Warp(hit.position);
            Debug.LogWarning($"[RunRooms] Boss '{b.name}' spawned off the NavMesh at {from} (room seed {d.seed}); " +
                             (fixedIt ? $"moved to {hit.position}." : "no NavMesh within 10 m of the room centre."), b);
        }

        private void HandleKilled(EnemyBrain b)
        {
            if (b == null || b != boss) return;
            boss = null;
            if (run.Current == RunManager.State.Boss) run.ClearRun();
        }

        private void Remove(int i)
        {
            var r = rooms[i];
            rooms.RemoveAt(i);
            if (r == bossRoom) { bossRoom = null; bossPending = false; }
            if (r.Encounter != null) r.Encounter.DespawnAll();
            if (r.Data != null) Destroy(r.Data.gameObject);
            if (r.Corridor != null) Destroy(r.Corridor);
        }

        private void ClearRooms()
        {
            for (int i = rooms.Count - 1; i >= 0; i--) Remove(i);
            if (boss != null)
            {
                var adapter = boss.GetComponent<EnemyPoolAdapter>();
                if (adapter != null) adapter.Release();
                else Destroy(boss.gameObject);
                boss = null;
            }
        }

        // Fills the bar and puts the player at the boss room's entrance, which seals it and spawns the boss.
        public bool SkipToBoss()
        {
            if (run.Current != RunManager.State.Running || run.Settings == null) return false;
            if (!run.ProgressFull) run.AddProgress(run.ProgressTarget);
            if (bossRoom == null || bossRoom.Data == null) return false;
            TeleportFeet(EntranceFeet(bossRoom.Data) + Vector3.forward * sealDepth, Quaternion.identity);
            return true;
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

        // Entrance of the room the player is in (or the newest entered), for respawning.
        public bool TryGetRespawn(Vector3 from, out Vector3 feet, out Quaternion facing)
        {
            facing = Quaternion.identity;
            var d = CurrentRoom;
            for (int i = rooms.Count - 1; d == null && i >= 0; i--)
                if (rooms[i].Entered) d = rooms[i].Data;
            if (d == null && rooms.Count > 0) d = rooms[0].Data;
            feet = d != null ? EntranceFeet(d) : Vector3.zero;
            return d != null;
        }

        // Exit near the boss room's back wall, chest in front of it.
        public bool TryGetRewardSpot(float exitInset, float chestGap, out Transform parent, out Vector3 chest, out Vector3 exit)
        {
            var room = BossRoom;
            parent = room != null ? room.transform : null;
            chest = exit = Vector3.zero;
            if (room == null) return false;
            float back = room.depth * 0.5f - exitInset;
            exit = new Vector3(0f, 0.05f, back);
            chest = new Vector3(0f, 0.05f, Mathf.Max(0f, back - chestGap));
            return true;
        }

        // Floor point just inside a room's entrance.
        private static Vector3 EntranceFeet(EncounterRoom d) => d.transform.position + new Vector3(0f, 0.05f, -d.depth * 0.5f + 3f);

        private void FindPlayer() => player = PlayerTeleport.FindPlayer();

        public void TeleportFeet(Vector3 feet, Quaternion rotation)
        {
            if (player == null) FindPlayer();
            PlayerTeleport.Feet(player, feet, rotation);
        }

        public void Teleport(Vector3 position, Quaternion rotation)
        {
            if (player == null) FindPlayer();
            PlayerTeleport.To(player, position, rotation);
        }
    }
}
