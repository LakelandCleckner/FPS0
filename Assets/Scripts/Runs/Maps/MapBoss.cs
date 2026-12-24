using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using Combat.AI;
using Combat.Spawning;
using Combat.Status;

namespace Combat.Runs
{
    // The boss of a map run: a full bar puts it at a random boss point, where it can't be hurt or alerted until the player walks in.
    // Its area then seals and the fight starts; killing it clears the run. RunMaps adds it.
    [RequireComponent(typeof(RunMaps))]
    public class MapBoss : MonoBehaviour
    {
        // How far inside the area the player is before it seals (m)
        private const float SealDepth = 3f;
        // Enemies pick spots this far inside the walls (m)
        private const float ZoneInset = 1f;
        private const float SpotInset = 4f;
        private const float SpotReach = 2f;
        private const int SpotSteps = 5;
        // An enemy this close makes a respawn spot a last choice (m)
        private const float Crowded = 8f;
        private const float SnapReach = 5f;
        private const float HuntInterval = 1f;
        // Above a boss's head (m)
        private const float WaypointHeight = 4f;

        private RunManager run;
        private RunMaps maps;
        private WaveDirector director;
        private BossSeal seal;
        private EnemyBrain boss;
        private Vector3 spot;
        private float nextHunt;
        private static NavMeshPath path;
        private readonly List<Vector3> openSpots = new List<Vector3>();

        public EnemyBrain Boss => boss;
        // The boss point picked for this run, once the bar is full
        public BossPointMarker Point { get; private set; }
        // The area has sealed this run; stays true after the boss is dead
        public bool Fought { get; private set; }
        // Name of the boss point to use instead of a random one, for testing. Empty = random.
        public string TestPoint { get; set; } = "";

        private bool Mine => ReferenceEquals(run.Space, maps) && maps.Current != null;

        // Over the boss while it waits for the player.
        public bool TryGetWaypoint(out Vector3 at)
        {
            at = Vector3.zero;
            if (boss == null || Fought) return false;
            at = boss.transform.position + Vector3.up * WaypointHeight;
            return true;
        }

        private void Awake()
        {
            run = GetComponent<RunManager>();
            maps = GetComponent<RunMaps>();
        }

        private void OnEnable()
        {
            run.Started += HandleStarted;
            run.ProgressFilled += HandleFilled;
            run.Died += HandleDied;
            run.Cleared += HandleCleared;
            run.Ended += HandleEnded;
            EnemyBrain.Killed += HandleKilled;
        }

        private void OnDisable()
        {
            run.Started -= HandleStarted;
            run.ProgressFilled -= HandleFilled;
            run.Died -= HandleDied;
            run.Cleared -= HandleCleared;
            run.Ended -= HandleEnded;
            EnemyBrain.Killed -= HandleKilled;
        }

        private void HandleStarted(RunManager r) => Clear();
        private void HandleEnded(RunManager r) => Clear();

        private void HandleFilled(RunManager r)
        {
            if (!Mine || boss != null) return;
            Point = PickPoint();
            if (Point == null) { Debug.LogError($"[MapBoss] {maps.Current.Map.Label} has no boss point, so this run can't be cleared."); return; }
            Spawn();
        }

        // Any boss point the player isn't standing in; their own only when there is no other.
        private BossPointMarker PickPoint()
        {
            Vector3 feet = AITargets.FeetOf(AITargets.Player);
            var open = new List<BossPointMarker>();
            BossPointMarker own = null;
            foreach (var p in maps.Current.BossPoints)
            {
                if (p == null || !p.isActiveAndEnabled) continue;
                if (!string.IsNullOrEmpty(TestPoint) && p.name == TestPoint) return p;
                if (p.Contains(feet)) own = p;
                else open.Add(p);
            }
            return open.Count > 0 ? open[Random.Range(0, open.Count)] : own;
        }

        private void Spawn()
        {
            var def = run.Settings.PickBoss();
            var spawner = FindFirstObjectByType<EnemySpawner>();
            if (!def.IsSet || spawner == null) { Debug.LogError("[MapBoss] No boss to spawn: set bosses on the run settings and keep an EnemySpawner in the scene."); return; }
            spot = Point.transform.position;
            if (NavMesh.SamplePosition(spot, out var hit, SnapReach, NavMesh.AllAreas)) spot = hit.position;
            else Debug.LogWarning($"[MapBoss] {Point.name} is not on the NavMesh; the boss may not move.", Point);

            var handle = spawner.Spawn(def, spot, Point.Facing);
            boss = handle != null ? handle.GameObject.GetComponent<EnemyBrain>() : null;
            if (boss == null) return;
            boss.SetCombatZone(Point.Area(ZoneInset));
            Rest(true);
            Debug.Log($"[MapBoss] {boss.name} is at {Point.name}.");
        }

        // Resting: unaware of the player and can't be hurt.
        private void Rest(bool rest)
        {
            if (boss.Perception != null) boss.Perception.Asleep = rest;
            if (boss.TryGetComponent<CombatantHealth>(out var h)) h.Invulnerable = rest;
        }

        private void Update()
        {
            if (boss == null || Point == null || !run.InRun || !AITargets.PlayerAlive) return;
            Vector3 feet = AITargets.FeetOf(AITargets.Player);
            if (!Fought)
            {
                if (Point.Contains(feet, SealDepth)) Begin(feet);
                return;
            }
            // Finds the player again after a death or behind cover
            if (Time.time < nextHunt || boss.Perception == null) return;
            nextHunt = Time.time + HuntInterval;
            boss.Perception.ShareContact(feet);
        }

        private void Begin(Vector3 feet)
        {
            Fought = true;
            seal = BossSeal.Create(maps.Current.Scene, Point, run.Settings.bossWall);
            if (director == null) director = GetComponent<WaveDirector>();
            if (director != null) director.HoldFor(Point);
            Rest(false);
            if (boss.TryGetComponent<StatusReceiver>(out var status)) status.ClearStatuses();
            if (boss.Perception != null) boss.Perception.ShareContact(feet);
            nextHunt = Time.time + HuntInterval;
            run.BeginBoss();
        }

        // A death at the boss heals it to full.
        private void HandleDied(RunManager r)
        {
            if (boss == null || r.Current != RunManager.State.Boss) return;
            if (boss.TryGetComponent<CombatantHealth>(out var h)) h.Heal(h.MaxHealth);
        }

        private void HandleKilled(EnemyBrain b)
        {
            if (b == null || b != boss) return;
            boss = null;
            // Killed by a tool before the fight
            if (run.Current == RunManager.State.Running) run.BeginBoss();
            if (run.Current == RunManager.State.Boss) run.ClearRun();
        }

        private void HandleCleared(RunManager r)
        {
            RemoveSeal();
            Release();
        }

        private void Clear()
        {
            RemoveSeal();
            Release();
            Point = null;
            Fought = false;
        }

        private void RemoveSeal()
        {
            if (seal != null) Destroy(seal.gameObject);
            seal = null;
        }

        // Sends a living boss back to its pool.
        private void Release()
        {
            if (boss == null) return;
            var b = boss;
            boss = null;
            if (b.isActiveAndEnabled && b.TryGetComponent<EnemyPoolAdapter>(out var adapter)) adapter.Release();
        }

        // A spot inside the area as far from the boss as it gets, away from other enemies when there is one.
        public bool TryGetSpotInside(out Vector3 feet, out Quaternion facing)
        {
            feet = Vector3.zero;
            facing = Quaternion.identity;
            if (Point == null) return false;
            Vector3 from = boss != null ? boss.transform.position : spot;
            OpenSpots(Point, spot, openSpots);
            if (openSpots.Count == 0) return false;
            float best = float.MinValue;
            foreach (var p in openSpots)
            {
                float score = Vector3.Distance(p, from) - (HasEnemyNear(p) ? 1000f : 0f);
                if (score <= best) continue;
                best = score;
                feet = p;
            }
            Vector3 look = from - feet;
            look.y = 0f;
            if (look.sqrMagnitude > 0.01f) facing = Quaternion.LookRotation(look);
            return true;
        }

        // Spots on a grid inside the area that can be walked to from the boss's spot.
        public static void OpenSpots(BossPointMarker point, Vector3 from, List<Vector3> into)
        {
            into.Clear();
            path ??= new NavMeshPath();
            Vector3 half = point.AreaSize * 0.5f - new Vector3(SpotInset, 0f, SpotInset);
            for (int i = 0; i < SpotSteps; i++)
                for (int j = 0; j < SpotSteps; j++)
                {
                    var local = new Vector3(Mathf.Lerp(-half.x, half.x, i / (SpotSteps - 1f)), 0f, Mathf.Lerp(-half.z, half.z, j / (SpotSteps - 1f)));
                    Vector3 p = point.transform.position + point.Facing * local;
                    if (!NavMesh.SamplePosition(p, out var hit, SpotReach, NavMesh.AllAreas) || !point.Contains(hit.position, SealDepth)) continue;
                    // Rules out roofs and closed-off corners
                    if (NavMesh.CalculatePath(from, hit.position, NavMesh.AllAreas, path) && path.status == NavMeshPathStatus.PathComplete) into.Add(hit.position);
                }
        }

        private static bool HasEnemyNear(Vector3 p)
        {
            foreach (var b in EnemyBrain.Active)
                if (b != null && (b.transform.position - p).sqrMagnitude < Crowded * Crowded) return true;
            return false;
        }

        // Fills the bar and puts the player inside the boss area.
        public bool Skip(Transform player)
        {
            if (!Mine || run.Current != RunManager.State.Running) return false;
            if (!run.ProgressFull) run.AddProgress(run.ProgressTarget);
            return boss != null && PutInside(player);
        }

        // Starts the fight at this point, for testing: moves a waiting boss, or ends the fight going on and starts over here.
        public bool FightAt(BossPointMarker point)
        {
            if (!Mine || !run.InRun || point == null || !AITargets.PlayerAlive) return false;
            RemoveSeal();
            Release();
            Fought = false;
            Point = point;
            Spawn();
            if (boss == null) return false;
            if (!run.ProgressFull) run.AddProgress(run.ProgressTarget);
            return PutInside(PlayerTeleport.FindPlayer());
        }

        // Deep enough inside the area that it seals and the fight starts.
        private bool PutInside(Transform player)
        {
            if (!TryGetSpotInside(out var feet, out var facing))
            {
                Debug.LogWarning($"[MapBoss] No open spot inside {Point.name} to put the player.", Point);
                return false;
            }
            PlayerTeleport.Feet(player, feet, facing);
            return true;
        }
    }
}
