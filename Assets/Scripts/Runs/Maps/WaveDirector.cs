using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using Combat.AI;
using Combat.Enemies;
using Combat.Spawning;

namespace Combat.Runs
{
    // Keeps a map run full of enemies: sends squads in from hidden spots near the player and refills as they die.
    // RunMaps adds it; the numbers come from the run settings' wave settings.
    [RequireComponent(typeof(RunMaps))]
    public class WaveDirector : MonoBehaviour
    {
        private const float RetryDelay = 0.25f;
        private const float SnapReach = 2f;
        private const float HeadHeight = 1.8f;
        private const float ChestHeight = 1.1f;
        private const float FootHeight = 0.3f;

        private struct Incoming
        {
            public EnemySpawnDef Def;
            public bool Leader;
        }

        // Why spots were passed over the last time the director looked for one.
        public struct SpotCheck
        {
            public int Usable, TooClose, TooFar, Recent, Seen;
        }

        private RunManager run;
        private RunMaps maps;
        private EnemySpawner spawner;
        private RunMap map;
        private int sightMask;

        private readonly HashSet<EnemyBrain> alive = new HashSet<EnemyBrain>();
        private readonly List<EnemyBrain> scratch = new List<EnemyBrain>();
        private readonly Dictionary<Transform, float> readyAt = new Dictionary<Transform, float>();
        private readonly List<Transform> usable = new List<Transform>();

        // The squad coming in now, one enemy per frame
        private readonly Queue<Incoming> incoming = new Queue<Incoming>();
        private readonly List<EnemyBrain> members = new List<EnemyBrain>();
        private EnemyBrain leader;
        private EnemySquadSO incomingSquad;
        private Vector3 spotPosition;
        private Quaternion spotFacing;

        private float nextSquad, nextHunt, resumeAt;
        private bool playerWasDown;

        // Holds back new squads; enemies already out keep fighting.
        public bool Paused { get; set; }
        public bool Active => map != null;
        public int Alive => alive.Count;
        public int Coming => incoming.Count;
        public int Target => Settings != null ? Settings.AliveTarget(run.RunTier) : 0;
        public int SquadsSent { get; private set; }
        public string LastSpot { get; private set; } = "";
        public SpotCheck LastCheck { get; private set; }

        private WaveSettingsSO Settings => run.Settings != null ? run.Settings.waves : null;

        private void Awake()
        {
            run = GetComponent<RunManager>();
            maps = GetComponent<RunMaps>();
            sightMask = LayerMask.GetMask("Default", "Ground");
        }

        private void OnEnable()
        {
            run.Started += HandleStarted;
            run.Ended += HandleEnded;
            EnemyBrain.Killed += HandleKilled;
        }

        private void OnDisable()
        {
            run.Started -= HandleStarted;
            run.Ended -= HandleEnded;
            EnemyBrain.Killed -= HandleKilled;
        }

        private void HandleStarted(RunManager r)
        {
            if (!ReferenceEquals(r.Space, maps) || maps.Current == null) return;
            Clear();
            if (Settings == null || Settings.squad == null || Settings.squad.TotalCount == 0)
            {
                Debug.LogWarning("[WaveDirector] No squad to send: set wave settings with a squad on the run settings.");
                return;
            }
            if (spawner == null) spawner = FindFirstObjectByType<EnemySpawner>();
            if (spawner == null) { Debug.LogError("[WaveDirector] No EnemySpawner in the scene."); return; }
            if (maps.Current.SpawnSpotCount == 0) { Debug.LogWarning($"[WaveDirector] {maps.Current.Map.Label} has no spawn points."); return; }
            if (Settings.squad.TotalCount > Target)
                Debug.LogWarning($"[WaveDirector] {Settings.squad.Label} has more enemies than may be alive at once ({Target}), so it never comes.");
            map = maps.Current;
        }

        private void HandleEnded(RunManager r)
        {
            if (map != null) Clear();
        }

        private void HandleKilled(EnemyBrain b) => alive.Remove(b);

        // Sends every enemy and corpse back to its pool and stops.
        private void Clear()
        {
            bool wasActive = map != null;
            map = null;
            incoming.Clear();
            members.Clear();
            leader = null;
            readyAt.Clear();
            nextSquad = nextHunt = resumeAt = 0f;
            playerWasDown = false;
            Paused = false;
            SquadsSent = 0;
            LastSpot = "";
            LastCheck = default;

            scratch.Clear();
            scratch.AddRange(alive);
            alive.Clear();
            foreach (var b in scratch)
                if (b != null && b.isActiveAndEnabled && b.TryGetComponent<EnemyPoolAdapter>(out var adapter)) adapter.Release();
            scratch.Clear();
            if (wasActive) EnemyRagdoll.ReleaseAllCorpses();
        }

        private void Update()
        {
            if (map == null || Settings == null) return;
            Prune();
            if (incoming.Count > 0) SpawnNext();
            if (!run.InRun || PlayerDown()) return;

            Vector3 feet = AITargets.FeetOf(AITargets.Player);
            if (Settings.huntPlayer) Hunt(feet);
            if (!Paused && incoming.Count == 0 && Time.time >= nextSquad) TrySendSquad(feet);
        }

        // Dead, or back for less than the respawn grace.
        private bool PlayerDown()
        {
            if (!AITargets.PlayerAlive) { playerWasDown = true; return true; }
            if (playerWasDown)
            {
                playerWasDown = false;
                resumeAt = Time.time + Settings.respawnGrace;
            }
            return Time.time < resumeAt;
        }

        // Enemies that went back to their pool without dying
        private void Prune()
        {
            scratch.Clear();
            foreach (var b in alive) if (b == null || !b.isActiveAndEnabled) scratch.Add(b);
            foreach (var b in scratch) alive.Remove(b);
            scratch.Clear();
        }

        // New enemies are told at once, the rest on the interval; their own sight always wins.
        private void Hunt(Vector3 feet)
        {
            bool all = Time.time >= nextHunt;
            if (all) nextHunt = Time.time + Settings.huntInterval;
            foreach (var b in alive)
                if (b.Perception != null && (all || !b.Perception.HasTarget)) b.Perception.ShareContact(feet);
        }

        // ---- squads ----

        private void TrySendSquad(Vector3 feet)
        {
            var squad = Settings.squad;
            if (squad == null || alive.Count + squad.TotalCount > Target) return;
            nextSquad = Time.time + RetryDelay;
            if (!TryPickSpot(feet, out var spot)) return;

            readyAt[spot] = Time.time + Settings.spotCooldown;
            spotPosition = NavMesh.SamplePosition(spot.position, out var hit, SnapReach, NavMesh.AllAreas) ? hit.position : spot.position;
            Vector3 face = feet - spotPosition;
            face.y = 0f;
            spotFacing = face.sqrMagnitude > 0.01f ? Quaternion.LookRotation(face) : spot.rotation;

            incomingSquad = squad;
            members.Clear();
            leader = null;
            foreach (var m in squad.members)
            {
                if (!m.IsSet) continue;
                for (int i = 0; i < Mathf.Max(1, m.count); i++) incoming.Enqueue(new Incoming { Def = m.Def, Leader = m.leader });
            }
            LastSpot = spot.name;
            SquadsSent++;
        }

        private void SpawnNext()
        {
            var next = incoming.Dequeue();
            var h = spawner.Spawn(next.Def, Scatter(), spotFacing);
            if (h != null && h.GameObject.TryGetComponent<EnemyBrain>(out var b))
            {
                alive.Add(b);
                members.Add(b);
                if (next.Leader && leader == null) leader = b;
            }
            if (incoming.Count > 0) return;

            // Some may have died on the way in
            members.RemoveAll(m => !alive.Contains(m));
            if (leader != null && !alive.Contains(leader)) leader = null;
            EnemySquad.Form(members, leader, incomingSquad.Label);
            members.Clear();
            nextSquad = Time.time + Settings.squadInterval;
        }

        // Around the spot without crossing a wall or an edge; the spot itself when that place is in view.
        private Vector3 Scatter()
        {
            Vector2 c = Random.insideUnitCircle * incomingSquad.spread;
            Vector3 p = spotPosition + new Vector3(c.x, 0f, c.y);
            if (NavMesh.Raycast(spotPosition, p, out var hit, NavMesh.AllAreas)) p = hit.position;
            if (!NavMesh.SamplePosition(p, out var on, SnapReach, NavMesh.AllAreas)) return spotPosition;
            return Seen(on.position) ? spotPosition : on.position;
        }

        // ---- spots ----

        // A random spot in range that the player can't see and that wasn't just used.
        private bool TryPickSpot(Vector3 feet, out Transform spot)
        {
            var check = new SpotCheck();
            usable.Clear();
            float min = Settings.minDistance * Settings.minDistance;
            float max = Settings.maxDistance * Settings.maxDistance;
            for (int i = 0; i < map.SpawnSpotCount; i++)
            {
                var t = map.SpawnSpot(i);
                if (t == null || !t.gameObject.activeInHierarchy) continue;
                float d = (t.position - feet).sqrMagnitude;
                if (d < min) check.TooClose++;
                else if (d > max) check.TooFar++;
                else if (readyAt.TryGetValue(t, out float ready) && Time.time < ready) check.Recent++;
                else if (Seen(t.position)) check.Seen++;
                else usable.Add(t);
            }
            check.Usable = usable.Count;
            LastCheck = check;
            spot = usable.Count > 0 ? usable[Random.Range(0, usable.Count)] : null;
            return spot != null;
        }

        // A clear line from the player's view to a body standing here, whichever way the player is looking.
        private bool Seen(Vector3 ground)
        {
            var cam = Camera.main;
            Vector3 eye = cam != null ? cam.transform.position : AITargets.FeetOf(AITargets.Player) + Vector3.up * HeadHeight;
            return Open(eye, ground + Vector3.up * HeadHeight) || Open(eye, ground + Vector3.up * ChestHeight)
                   || Open(eye, ground + Vector3.up * FootHeight);
        }

        private bool Open(Vector3 from, Vector3 to)
            => !Physics.Linecast(from, to, sightMask, QueryTriggerInteraction.Ignore);
    }
}
