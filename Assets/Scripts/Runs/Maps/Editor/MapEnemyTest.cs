using System.Collections.Generic;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;
using Combat.AI;
using Combat.Enemies;
using Combat.Spawning;

namespace Combat.Runs.EditorTools
{
    // Play mode test enemies for the Map Lab: one at every spawn point, or one at the top of every climb and drop link,
    // to see a map's links used before runs have waves. Zombies chase the player; gunners are kept in a zone that
    // follows the player, so they come down too instead of shooting from where they spawned.
    internal static class MapEnemyTest
    {
        private static readonly string[] ArchetypePaths =
        {
            "Assets/GameData/Enemies/AlienZombie/AlienZombie_Archetype.asset",
            "Assets/GameData/Enemies/Ranged/Pistoler_Archetype.asset",
            "Assets/GameData/Enemies/Ranged/Rifleman_Archetype.asset",
        };

        private const int SpawnsPerUpdate = 4;
        private const float Reach = 2f;
        private const float ContactInterval = 1f;
        // Gunners pick firing points inside this square around the player (m)
        private const float ZoneSize = 130f;
        // The player walks this far from the middle of a gunner's zone before it moves (m)
        private const float ZoneMove = 8f;

        private struct Spot
        {
            public string Name;
            public Vector3 Position;
            public Quaternion Rotation;
        }

        private static readonly Queue<Spot> waiting = new Queue<Spot>();
        private static readonly List<EnemyBrain> alive = new List<EnemyBrain>();
        private static readonly List<EnemyArchetypeSO> archetypes = new List<EnemyArchetypeSO>();
        private static EnemySpawner spawner;
        private static CombatantHealth playerHealth;
        private static bool running, madeInvulnerable;
        // The next enemy type; carries on between presses, so a spot can get another type the next time
        private static int next;
        private static float nextContact;

        public static bool ProtectPlayer = true;

        public static int Alive => alive.Count;
        public static int Waiting => waiting.Count;

        public static int Crossing
        {
            get
            {
                int n = 0;
                foreach (var b in alive)
                    if (b != null && b.TryGetComponent<EnemyMover>(out var mover) && mover.Traversing) n++;
                return n;
            }
        }

        // The map loaded by the run that is going, or null.
        public static RunMap LoadedMap
        {
            get
            {
                var run = Application.isPlaying ? RunManager.Active : null;
                return run != null && run.InRun && run.Space is RunMaps maps ? maps.Current : null;
            }
        }

        public static void SpawnAtSpawnPoints(RunMap map)
        {
            var spots = new List<Spot>();
            for (int i = 0; i < map.SpawnSpotCount; i++)
            {
                var t = map.SpawnSpot(i);
                if (t != null) spots.Add(new Spot { Name = t.name, Position = t.position, Rotation = t.rotation });
            }
            Begin(spots, "spawn points and entries");
        }

        public static void SpawnAtLinks(RunMap map)
        {
            var spots = new List<Spot>();
            foreach (var root in map.Scene.GetRootGameObjects())
                foreach (var traversal in root.GetComponentsInChildren<TraversalLink>())
                {
                    var link = traversal.GetComponent<NavMeshLink>();
                    if (link == null || !link.isActiveAndEnabled) continue;
                    Vector3 a = End(link, link.startTransform, link.startPoint);
                    Vector3 b = End(link, link.endTransform, link.endPoint);
                    Vector3 top = a.y >= b.y ? a : b;
                    Vector3 toBottom = (a.y >= b.y ? b : a) - top;
                    toBottom.y = 0f;
                    spots.Add(new Spot
                    {
                        Name = traversal.name,
                        Position = top,
                        Rotation = toBottom.sqrMagnitude > 0.01f ? Quaternion.LookRotation(toBottom) : Quaternion.identity
                    });
                }
            Begin(spots, "link tops");
        }

        // A rifleman and a pistoler in front of the player, moving in all 8 directions to check their animations.
        public static void WalkGunners()
        {
            if (!FindSpawner()) return;
            GunnerWalkTest.Begin(spawner);
            if (GunnerWalkTest.Count > 0) Run();
        }

        private static bool FindSpawner()
        {
            if (spawner == null) spawner = Object.FindFirstObjectByType<EnemySpawner>();
            if (spawner == null) Debug.LogWarning("[Map Lab] No EnemySpawner in play, so no test enemies.");
            return spawner != null;
        }

        // World end of a link; its scale is never used
        internal static Vector3 End(NavMeshLink link, Transform end, Vector3 point)
            => end != null ? end.position : link.transform.position + link.transform.rotation * point;

        private static void Begin(List<Spot> spots, string what)
        {
            if (spots.Count == 0) { Debug.LogWarning($"[Map Lab] No {what} on this map."); return; }
            if (!FindSpawner()) return;

            archetypes.Clear();
            foreach (var path in ArchetypePaths)
            {
                var a = AssetDatabase.LoadAssetAtPath<EnemyArchetypeSO>(path);
                if (a != null) archetypes.Add(a);
                else Debug.LogWarning("[Map Lab] No enemy at " + path + "; left out of the test.");
            }
            if (archetypes.Count == 0) return;

            int added = 0;
            foreach (var s in spots)
            {
                var spot = s;
                if (!NavMesh.SamplePosition(spot.Position, out var hit, Reach, NavMesh.AllAreas))
                {
                    Debug.LogWarning($"[Map Lab] {spot.Name} is not on the NavMesh; no test enemy there.");
                    continue;
                }
                spot.Position = hit.position;
                waiting.Enqueue(spot);
                added++;
            }
            // Three types in turn: one extra step when the spots divide evenly, so the next press shifts them
            if (added % archetypes.Count == 0) next++;
            Debug.Log($"[Map Lab] Test enemies at {added} of {spots.Count} {what}.");
            Run();
        }

        private static void Run()
        {
            if (running) return;
            running = true;
            nextContact = 0f;
            EnemyBrain.Killed += HandleKilled;
            EditorApplication.update += Tick;
            EditorApplication.playModeStateChanged += HandlePlayMode;
        }

        // Puts every test enemy back in its pool and stops.
        public static void Clear()
        {
            waiting.Clear();
            GunnerWalkTest.Clear();
            var leaving = alive.ToArray();
            alive.Clear();
            foreach (var b in leaving)
                if (b != null && b.isActiveAndEnabled && b.TryGetComponent<EnemyPoolAdapter>(out var adapter)) adapter.Release();
            Stop();
        }

        private static void Stop()
        {
            if (!running) return;
            running = false;
            EnemyBrain.Killed -= HandleKilled;
            EditorApplication.update -= Tick;
            EditorApplication.playModeStateChanged -= HandlePlayMode;
            if (madeInvulnerable && playerHealth != null) playerHealth.Invulnerable = false;
            madeInvulnerable = false;
            playerHealth = null;
            spawner = null;
        }

        private static void HandleKilled(EnemyBrain b) => alive.Remove(b);

        // The scene is going away, so there is nothing to put back
        private static void HandlePlayMode(PlayModeStateChange change)
        {
            if (change != PlayModeStateChange.ExitingPlayMode) return;
            waiting.Clear();
            alive.Clear();
            GunnerWalkTest.Forget();
            Stop();
        }

        private static void Tick()
        {
            if (!Application.isPlaying || EditorApplication.isPaused) return;
            // The run ended and its map is gone
            if (LoadedMap == null || spawner == null) { Clear(); return; }

            for (int i = 0; i < SpawnsPerUpdate && waiting.Count > 0; i++) Spawn(waiting.Dequeue());
            Protect();
            GunnerWalkTest.Tick();

            if (Time.time < nextContact || !AITargets.PlayerAlive) return;
            nextContact = Time.time + ContactInterval;
            Vector3 feet = AITargets.FeetOf(AITargets.Player);
            foreach (var b in alive) Send(b, feet);
        }

        private static void Spawn(Spot spot)
        {
            var archetype = archetypes[next++ % archetypes.Count];
            var h = spawner.Spawn(archetype, spot.Position, spot.Rotation);
            if (h != null && h.GameObject.TryGetComponent<EnemyBrain>(out var b)) alive.Add(b);
        }

        // Tells an enemy where the player is, and brings a gunner's zone along with the player
        private static void Send(EnemyBrain b, Vector3 feet)
        {
            if (b == null || !b.isActiveAndEnabled) return;
            if (b.Perception != null) b.Perception.ShareContact(feet);
            if (!b.IsRangedProfile) return;
            // A new zone drops its firing point: not halfway over a link
            if (b.TryGetComponent<EnemyMover>(out var mover) && mover.Traversing) return;
            if (b.HasCombatZone && (b.CombatZone.center - feet).sqrMagnitude < ZoneMove * ZoneMove) return;
            b.SetCombatZone(new Bounds(feet, new Vector3(ZoneSize, 20f, ZoneSize)));
        }

        private static void Protect()
        {
            if (playerHealth == null)
            {
                var p = AITargets.Player;
                if (p == null) return;
                playerHealth = p.GetComponentInParent<CombatantHealth>();
                if (playerHealth == null) playerHealth = p.GetComponentInChildren<CombatantHealth>();
                if (playerHealth == null) return;
            }
            if (ProtectPlayer)
            {
                if (playerHealth.Invulnerable) return;
                playerHealth.Invulnerable = true;
                madeInvulnerable = true;
            }
            else if (madeInvulnerable)
            {
                playerHealth.Invulnerable = false;
                madeInvulnerable = false;
            }
        }
    }
}
