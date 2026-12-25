using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using Combat.AI;
using Combat.Encounters;
using Combat.Enemies;
using Combat.Spawning;

namespace Combat.Runs
{
    // Keeps a map run full of enemies: sends squads in from hidden spots, entries and doors near the player and refills as they die.
    // RunMaps adds it; the numbers come from the run settings' wave settings.
    [RequireComponent(typeof(RunMaps))]
    public class WaveDirector : MonoBehaviour
    {
        private const float RetryDelay = 0.25f;
        private const float SurveyInterval = 0.25f;
        private const float SnapReach = 2f;
        private const float HeadHeight = 1.8f;
        private const float ChestHeight = 1.1f;
        private const float FootHeight = 0.3f;
        private const float AreaHeight = 20f;
        // Kept free under the most alive, so the boss never goes over it
        private const int BossRoom = 1;
        // Enemies sent back to their pool per frame when a boss fight starts or ends
        private const int LeavePerFrame = 8;
        // A gunner without a clear shot this long gives up its turn (s)
        private const float NoShotTime = 1.25f;

        private struct Incoming
        {
            public EnemySpawnDef Def;
            public bool Leader;
        }

        // A squad on its way in, one enemy at a time
        private class Arrival
        {
            public EnemySquadSO Squad;
            public SpawnWay Way;
            public Vector3 Position;
            public Quaternion Facing;
            public float NextAt;
            public int Sent;
            public EnemyBrain Leader;
            public readonly Queue<Incoming> Waiting = new Queue<Incoming>();
            public readonly List<EnemyBrain> Members = new List<EnemyBrain>();
        }

        // Whether a squad can come in at a spot now, or why not.
        public enum SpotState { Usable, Seen, Recent, TooClose, TooFar, Off }

        private RunManager run;
        private RunMaps maps;
        private EnemySpawner spawner;
        private RunMap map;
        private int sightMask;

        private readonly HashSet<EnemyBrain> alive = new HashSet<EnemyBrain>();
        private readonly List<EnemyBrain> scratch = new List<EnemyBrain>();
        private readonly Dictionary<Transform, float> readyAt = new Dictionary<Transform, float>();
        private readonly List<SpawnWay> usable = new List<SpawnWay>();
        private readonly List<SpawnWay> usableEntries = new List<SpawnWay>();

        private readonly List<Arrival> arrivals = new List<Arrival>();
        // Picked and waiting for room
        private WaveSettingsSO.SquadEntry nextUp;
        private List<WaveSettingsSO.SquadEntry> mapSquads;

        // When each shooting gunner's turn began
        private readonly Dictionary<EnemyBrain, float> turns = new Dictionary<EnemyBrain, float>();
        // The player whose shooting limit was changed
        private Transform limited;

        private readonly int[] ranks = new int[System.Enum.GetValues(typeof(EnemyRank)).Length];
        // The sealed boss area; no new squads while set
        private BossPointMarker arena;
        private Bounds arenaZone;
        private readonly Queue<EnemyBrain> leaving = new Queue<EnemyBrain>();

        private float nextSquad, nextGuide, nextSurvey, resumeAt;
        private bool playerWasDown;

        // Holds back new squads; enemies already out keep fighting.
        public bool Paused { get; set; }
        public bool Active => map != null;
        public int Alive => alive.Count;
        // Close enough to count toward the target
        public int Near { get; private set; }
        public int Far => Mathf.Max(0, alive.Count - Near);
        public int Gunners { get; private set; }
        // Alive by rank, Minor first
        public IReadOnlyList<int> Ranks => ranks;
        // Mixes squads, ranks and the alive target as at this tier, for testing. 0 = the run's own tier.
        public int TestTier { get; set; }
        public int MixTier => TestTier > 0 ? TestTier : run.RunTier;
        public int Shooting => AttackTokens.InUse(AITargets.Player, AttackKind.Ranged);
        public string NextUp => nextUp != null && nextUp.squad != null ? nextUp.squad.Label : "";
        // Sent but not out yet
        public int Coming { get; private set; }
        public IReadOnlyList<SpawnWay> Ways => map != null ? map.Ways : null;
        public int Target => Settings != null ? Settings.AliveTarget(MixTier) : 0;
        public int SquadsSent { get; private set; }
        public string LastSquad { get; private set; } = "";
        public string LastSpot { get; private set; } = "";
        // Every squad in this run's mix, at any tier
        public IEnumerable<WaveSettingsSO.SquadEntry> Mix => Settings.Mix(mapSquads);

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
            run.Cleared += HandleCleared;
            run.Ended += HandleEnded;
            EnemyBrain.Killed += HandleKilled;
        }

        private void OnDisable()
        {
            run.Started -= HandleStarted;
            run.Cleared -= HandleCleared;
            run.Ended -= HandleEnded;
            EnemyBrain.Killed -= HandleKilled;
            LiftLimit();
        }

        private void HandleStarted(RunManager r)
        {
            if (!ReferenceEquals(r.Space, maps) || maps.Current == null) return;
            Clear();
            mapSquads = Settings != null ? Settings.MapEntries(maps.Current.Map.squads) : null;
            if (Settings == null || Settings.Pick(MixTier, int.MaxValue, mapSquads) == null)
            {
                Debug.LogWarning("[WaveDirector] No squad to send: set wave settings with a squad for this tier on the run settings.");
                return;
            }
            if (spawner == null) spawner = FindFirstObjectByType<EnemySpawner>();
            if (spawner == null) { Debug.LogError("[WaveDirector] No EnemySpawner in the scene."); return; }
            if (maps.Current.Ways.Count == 0) { Debug.LogWarning($"[WaveDirector] {maps.Current.Map.Label} has no spawn points, entries or doors."); return; }
            foreach (var e in Settings.Mix(mapSquads))
                if (e.ComesAt(MixTier) && e.Size > Target)
                    Debug.LogWarning($"[WaveDirector] {e.squad.Label} has more enemies than may be alive at once ({Target}), so it never comes.");
            map = maps.Current;
        }

        // Everyone leaves once the run is cleared.
        private void HandleCleared(RunManager r)
        {
            if (map != null) SendAway(null);
        }

        // For the rest of the run: no new squads, enemies outside the boss area leave, the ones inside fight on.
        public void HoldFor(BossPointMarker point)
        {
            if (map == null || point == null) return;
            arena = point;
            arenaZone = point.Area(1f);
            SendAway(point);
        }

        // Stops squads on their way in and queues enemies outside the area for their pool; no area = everyone.
        private void SendAway(BossPointMarker keep)
        {
            leaving.Clear();
            foreach (var b in alive)
                if (b != null && (keep == null || !keep.Contains(b.transform.position))) leaving.Enqueue(b);
            nextUp = null;
            Coming = 0;
            foreach (var a in arrivals)
            {
                a.Waiting.Clear();
                a.Members.RemoveAll(leaving.Contains);
                Finish(a);
            }
            arrivals.Clear();
        }

        private void LetLeave()
        {
            for (int i = 0; i < LeavePerFrame && leaving.Count > 0; i++)
            {
                var b = leaving.Dequeue();
                // Killed while waiting to leave
                if (!alive.Remove(b)) continue;
                turns.Remove(b);
                if (b != null && b.isActiveAndEnabled && b.TryGetComponent<EnemyPoolAdapter>(out var adapter)) adapter.Release();
            }
        }

        private void HandleEnded(RunManager r)
        {
            if (map != null) Clear();
        }

        private void HandleKilled(EnemyBrain b)
        {
            alive.Remove(b);
            turns.Remove(b);
        }

        // Sends every enemy and corpse back to its pool and stops.
        private void Clear()
        {
            bool wasActive = map != null;
            if (wasActive)
                foreach (var d in map.Doors) if (d != null) d.Close();
            map = null;
            arrivals.Clear();
            Coming = 0;
            nextUp = null;
            arena = null;
            leaving.Clear();
            readyAt.Clear();
            turns.Clear();
            LiftLimit();
            Near = Gunners = 0;
            System.Array.Clear(ranks, 0, ranks.Length);
            TestTier = 0;
            nextSquad = nextGuide = nextSurvey = resumeAt = 0f;
            playerWasDown = false;
            Paused = false;
            SquadsSent = 0;
            LastSquad = LastSpot = "";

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
            LetLeave();
            SpawnNext();
            if (!run.InRun || PlayerDown()) return;

            Vector3 feet = AITargets.FeetOf(AITargets.Player);
            Guide(feet);
            if (Time.time >= nextSurvey) Survey(feet);
            if (!Paused && arena == null && Time.time >= nextSquad) TrySendSquad(feet);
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
            foreach (var b in scratch) { alive.Remove(b); turns.Remove(b); }
            scratch.Clear();
        }

        // Tells enemies roughly where the player is and moves gunners' areas along; new enemies at once, the rest on the interval.
        private void Guide(Vector3 feet)
        {
            bool all = Time.time >= nextGuide;
            if (all) nextGuide = Time.time + Settings.huntInterval;
            foreach (var b in alive)
            {
                if (b.Perception == null) continue;
                // Their own sight always wins
                if (Settings.huntPlayer && (all || !b.Perception.HasTarget)) b.Perception.HintHunt(feet);
                if (b.IsRangedProfile && b.Perception.HasTarget && (all || !b.HasCombatZone)) MoveArea(b, b.Perception.BelievedPosition);
            }
        }

        // Keeps a gunner fighting from around where it thinks the player is instead of around its squad.
        private void MoveArea(EnemyBrain b, Vector3 feet)
        {
            // The whole boss area during the boss fight
            var area = arena != null ? arenaZone : new Bounds(feet, new Vector3(Settings.gunnerArea, AreaHeight, Settings.gunnerArea));
            float follow = arena != null ? 0.1f : Settings.gunnerAreaFollow;
            if (b.HasCombatZone && (b.CombatZone.center - area.center).sqrMagnitude < follow * follow) return;
            // A new area drops a firing point or cover outside it: not mid-burst or halfway over a link
            if (b.Ranged.CurrentPhase == EnemyRangedAttack.Phase.Bursting) return;
            if (b.TryGetComponent<EnemyMover>(out var mover) && mover.Traversing) return;
            b.SetCombatZone(area);
        }

        // Counts who is near and who has a gun, and keeps the shooting limit.
        private void Survey(Vector3 feet)
        {
            nextSurvey = Time.time + SurveyInterval;
            limited = AITargets.Player;
            int limit = Settings.gunnersShooting;
            AttackTokens.SetBudget(limited, AttackKind.Ranged, limit > 0 ? limit : AttackTokens.DefaultRangedBudget);
            bool full = limit > 0 && Shooting >= limit;

            int near = 0, gunners = 0;
            System.Array.Clear(ranks, 0, ranks.Length);
            float reach = Settings.nearDistance * Settings.nearDistance;
            foreach (var b in alive)
            {
                if ((b.transform.position - feet).sqrMagnitude <= reach) near++;
                ranks[(int)b.Rank]++;
                if (!b.IsRangedProfile) continue;
                gunners++;
                TakeTurns(b, full);
            }
            Near = near;
            Gunners = gunners;
        }

        // With the limit reached, a gunner whose turn is up or whose shot is gone lets another shoot once its burst is done.
        private void TakeTurns(EnemyBrain b, bool full)
        {
            if (!b.HasRangedToken) { turns.Remove(b); return; }
            if (!turns.TryGetValue(b, out float since)) { turns[b] = Time.time; return; }
            if (!full || b.Ranged.CurrentPhase == EnemyRangedAttack.Phase.Bursting) return;
            float held = Time.time - since;
            bool noShot = held > NoShotTime && b.TimeSinceClearShot > NoShotTime;
            if (held < Settings.gunnerTurn && !noShot) return;
            b.ReleaseRangedToken();
            turns.Remove(b);
        }

        private void LiftLimit()
        {
            if (limited != null) AttackTokens.SetBudget(limited, AttackKind.Ranged, AttackTokens.DefaultRangedBudget);
            limited = null;
        }

        // ---- squads ----

        private void TrySendSquad(Vector3 feet)
        {
            // Picked before there is room, so small squads don't take every gap
            if (nextUp == null || !nextUp.ComesAt(MixTier) || nextUp.Size > Target) nextUp = Settings.Pick(MixTier, Target, mapSquads);
            if (nextUp == null || Near + Coming + nextUp.Size > Target || !HasRoom(nextUp)) return;
            nextSquad = Time.time + RetryDelay;
            if (TryPickWay(feet, out var way)) Send(nextUp, way, feet);
        }

        private bool HasRoom(WaveSettingsSO.SquadEntry e) => alive.Count + Coming + e.Size <= Settings.maxAlive - BossRoom;

        // Sends a squad in from any usable spot without waiting for the alive target, for testing. No entry = the next squad.
        public bool SendNow(WaveSettingsSO.SquadEntry entry = null)
            => map != null && Settings != null && arena == null && TryPickWay(AITargets.FeetOf(AITargets.Player), out var way) && SendAt(way, entry);

        // Sends a squad in here whatever the distance and view, for testing. False when the way is in use or the map is full.
        public bool SendAt(SpawnWay way, WaveSettingsSO.SquadEntry entry = null)
        {
            if (map == null || Settings == null || !run.InRun || arena != null || way.At == null || InUse(way)) return false;
            entry ??= nextUp ?? Settings.Pick(MixTier, Target, mapSquads);
            if (entry == null || entry.Size == 0 || !HasRoom(entry)) return false;
            Send(entry, way, AITargets.FeetOf(AITargets.Player));
            return true;
        }

        private void Send(WaveSettingsSO.SquadEntry entry, SpawnWay way, Vector3 feet)
        {
            var squad = entry.squad;
            var a = new Arrival { Squad = squad, Way = way, NextAt = Time.time };
            Vector3 at = way.At.position;
            a.Position = NavMesh.SamplePosition(at, out var hit, SnapReach, NavMesh.AllAreas) ? hit.position : at;
            Vector3 face = feet - a.Position;
            face.y = 0f;
            a.Facing = face.sqrMagnitude > 0.01f ? Quaternion.LookRotation(face) : way.At.rotation;
            foreach (var m in squad.members)
            {
                if (!m.IsSet) continue;
                for (int i = 0; i < Mathf.Max(1, m.count); i++) a.Waiting.Enqueue(new Incoming { Def = entry.rollRanks ? Settings.RollRank(m.Def, MixTier) : m.Def, Leader = m.leader });
            }
            if (way.Door != null)
            {
                way.Door.Open();
                a.NextAt += SpawnDoor.OpenLead;
            }
            Coming += a.Waiting.Count;
            arrivals.Add(a);
            // A squad sent by hand doesn't cost the waiting one its turn
            if (entry == nextUp) nextUp = null;
            nextSquad = Time.time + Settings.squadInterval;
            LastSquad = squad.Label;
            LastSpot = way.At.name;
            SquadsSent++;
        }

        // At most one enemy a frame, whichever squad is ready for its next one first.
        private void SpawnNext()
        {
            for (int i = 0; i < arrivals.Count; i++)
            {
                var a = arrivals[i];
                if (Time.time < a.NextAt) continue;
                BringIn(a);
                if (a.Waiting.Count > 0) return;
                arrivals.RemoveAt(i);
                Finish(a);
                return;
            }
        }

        private void BringIn(Arrival a)
        {
            var next = a.Waiting.Dequeue();
            Coming--;
            var door = a.Way.Door;
            var entry = a.Way.Entry;
            Vector3 at = door != null ? door.SpawnSpot(a.Sent) : entry != null ? a.Position : Scatter(a);
            var h = spawner.Spawn(next.Def, at, door != null ? door.Facing() : a.Facing);
            if (h != null && h.GameObject.TryGetComponent<EnemyBrain>(out var b))
            {
                alive.Add(b);
                Near++;
                a.Members.Add(b);
                if (next.Leader && a.Leader == null) a.Leader = b;
                if (door != null) door.BringIn(b, a.Sent);
                else if (entry != null && b.TryGetComponent<EnemyTraversal>(out var traversal)) traversal.PlayEntry(entry);
            }
            a.Sent++;
            if (door != null) a.NextAt = Time.time + door.FileInterval;
            else if (entry != null) a.NextAt = Time.time + Settings.entryInterval;
        }

        // Everyone is out: they fight as a squad from here.
        private void Finish(Arrival a)
        {
            // Some may have died on the way in
            a.Members.RemoveAll(m => !alive.Contains(m));
            if (a.Leader != null && !alive.Contains(a.Leader)) a.Leader = null;
            EnemySquad.Form(a.Members, a.Leader, a.Squad.Label);
            if (a.Way.At != null) readyAt[a.Way.At] = Time.time + Settings.spotCooldown;
            if (a.Way.Door != null) a.Way.Door.CloseBehind();
        }

        // Around the spot without crossing a wall or an edge; the spot itself when that place is in view.
        private Vector3 Scatter(Arrival a)
        {
            Vector2 c = Random.insideUnitCircle * a.Squad.spread;
            Vector3 p = a.Position + new Vector3(c.x, 0f, c.y);
            if (NavMesh.Raycast(a.Position, p, out var hit, NavMesh.AllAreas)) p = hit.position;
            if (!NavMesh.SamplePosition(p, out var on, SnapReach, NavMesh.AllAreas)) return a.Position;
            return Seen(on.position) ? a.Position : on.position;
        }

        // ---- ways in ----

        // A squad is still coming through here.
        public bool InUse(SpawnWay way)
        {
            if (way.Door != null && way.Door.Busy) return true;
            foreach (var a in arrivals) if (a.Way.At == way.At) return true;
            return false;
        }

        // A random way in, in range, that wasn't just used and starts where the player can't see.
        private bool TryPickWay(Vector3 feet, out SpawnWay way)
        {
            usable.Clear();
            usableEntries.Clear();
            foreach (var w in map.Ways)
                if (Check(w, feet) == SpotState.Usable) (w.IsEntry ? usableEntries : usable).Add(w);
            way = default;
            if (usable.Count + usableEntries.Count == 0) return false;
            bool enter = usableEntries.Count > 0 && (usable.Count == 0 || Random.value < Settings.entryChance);
            var from = enter ? usableEntries : usable;
            way = from[Random.Range(0, from.Count)];
            return true;
        }

        public SpotState Check(SpawnWay w, Vector3 feet)
        {
            if (w.At == null || !w.At.gameObject.activeInHierarchy) return SpotState.Off;
            float d = (w.At.position - feet).sqrMagnitude;
            if (d < Settings.minDistance * Settings.minDistance) return SpotState.TooClose;
            if (d > Settings.maxDistance * Settings.maxDistance) return SpotState.TooFar;
            if (InUse(w) || (readyAt.TryGetValue(w.At, out float ready) && Time.time < ready)) return SpotState.Recent;
            return Seen(w.From) ? SpotState.Seen : SpotState.Usable;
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
