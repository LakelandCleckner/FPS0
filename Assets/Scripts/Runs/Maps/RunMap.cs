using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using Combat.Encounters;

namespace Combat.Runs
{
    // The markers of a loaded map scene, read once after it loads.
    public sealed class RunMap
    {
        public readonly MapSO Map;
        public readonly Scene Scene;
        public readonly List<PlayerStartMarker> Starts = new List<PlayerStartMarker>();
        public readonly List<SpawnPointMarker> SpawnPoints = new List<SpawnPointMarker>();
        public readonly List<EntryMarker> Entries = new List<EntryMarker>();
        public readonly List<SpawnDoor> Doors = new List<SpawnDoor>();
        public readonly List<BossPointMarker> BossPoints = new List<BossPointMarker>();
        public readonly List<RespawnPointMarker> Respawns = new List<RespawnPointMarker>();
        // Every way in for a squad: spawn points, entries and doors
        public readonly List<SpawnWay> Ways = new List<SpawnWay>();

        private RunMap(MapSO map, Scene scene)
        {
            Map = map;
            Scene = scene;
        }

        // Inactive markers are left out unless asked for (tools list them all).
        public static RunMap Read(MapSO map, Scene scene, bool includeInactive = false)
        {
            var m = new RunMap(map, scene);
            if (!scene.IsValid() || !scene.isLoaded) return m;
            foreach (var root in scene.GetRootGameObjects())
            {
                m.Starts.AddRange(root.GetComponentsInChildren<PlayerStartMarker>(includeInactive));
                m.SpawnPoints.AddRange(root.GetComponentsInChildren<SpawnPointMarker>(includeInactive));
                m.Entries.AddRange(root.GetComponentsInChildren<EntryMarker>(includeInactive));
                m.Doors.AddRange(root.GetComponentsInChildren<SpawnDoor>(includeInactive));
                m.BossPoints.AddRange(root.GetComponentsInChildren<BossPointMarker>(includeInactive));
                m.Respawns.AddRange(root.GetComponentsInChildren<RespawnPointMarker>(includeInactive));
            }
            foreach (var s in m.SpawnPoints) m.Ways.Add(new SpawnWay(s.transform));
            foreach (var e in m.Entries) m.Ways.Add(new SpawnWay(e));
            foreach (var d in m.Doors) m.Ways.Add(new SpawnWay(d));
            return m;
        }

        // The first start, for tools; runs pick one at random with RandomStart.
        public PlayerStartMarker PlayerStart => Starts.Count > 0 ? Starts[0] : null;

        public PlayerStartMarker RandomStart()
        {
            int n = 0;
            foreach (var s in Starts) if (s != null) n++;
            if (n == 0) return null;
            int pick = Random.Range(0, n);
            foreach (var s in Starts)
            {
                if (s == null) continue;
                if (pick-- == 0) return s;
            }
            return null;
        }

        // Spawn points and entries together, for placing test enemies.
        public int SpawnSpotCount => SpawnPoints.Count + Entries.Count;

        public Transform SpawnSpot(int i)
            => i < SpawnPoints.Count ? SpawnPoints[i].transform : Entries[i - SpawnPoints.Count].transform;

        // The boss point whose area holds the point, or null.
        public BossPointMarker BossAreaAt(Vector3 point)
        {
            foreach (var b in BossPoints)
                if (b != null && b.Contains(point)) return b;
            return null;
        }

        public string Summary
            => $"{Starts.Count} player start, {SpawnPoints.Count} spawn points, {Entries.Count} entries, {Doors.Count} spawn doors, " +
               $"{BossPoints.Count} boss points, {Respawns.Count} respawn points";
    }
}
