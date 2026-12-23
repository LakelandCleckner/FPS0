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
        private const float SurveyInterval = 0.25f;
        private const float SnapReach = 2f;
        private const float HeadHeight = 1.8f;
        private const float ChestHeight = 1.1f;
        private const float FootHeight = 0.3f;
        private const float AreaHeight = 20f;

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
        // Picked and waiting for room
        private EnemySquadSO nextUp;
        private Vector3 spotPosition;
        private Quaternion spotFacing;

        // When each shooting gunner's turn began
        private readonly Dictionary<EnemyBrain, float> turns = new Dictionary<EnemyBrain, float>();
        // The player whose shooting limit was changed
        private Transform limited;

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
        public int Shooting => AttackTokens.InUse(AITargets.Player, AttackKind.Ranged);
        public string NextUp => nextUp != null ? nextUp.Label : "";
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
            LiftLimit();
        }

        private void HandleStarted(RunManager r)
        {
            if (!ReferenceEquals(r.Space, maps) || maps.Current == null) return;
            Clear();
            if (Settings == null || Settings.Pick(int.MaxValue) == null)
            {
                Debug.LogWarning("[WaveDirector] No squad to send: set wave settings with a squad on the run settings.");
                return;
            }
            if (spawner == null) spawner = FindFirstObjectByType<EnemySpawner>();
            if (spawner == null) { Debug.LogError("[WaveDirector] No EnemySpawner in the scene."); return; }
            if (maps.Current.SpawnSpotCount == 0) { Debug.LogWarning($"[WaveDirector] {maps.Current.Map.Label} has no spawn points."); return; }
            foreach (var e in Settings.squads)
                if (e.Size > Target)
                    Debug.LogWarning($"[WaveDirector] {e.squad.Label} has more enemies than may be alive at once ({Target}), so it never comes.");
            map = maps.Current;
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
            map = null;
            incoming.Clear();
            members.Clear();
            leader = null;
            nextUp = null;
            readyAt.Clear();
            turns.Clear();
            LiftLimit();
            Near = Gunners = 0;
            nextSquad = nextGuide = nextSurvey = resumeAt = 0f;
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
            Guide(feet);
            if (Time.time >= nextSurvey) Survey(feet);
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
            foreach (var b in scratch) { alive.Remove(b); turns.Remove(b); }
            scratch.Clear();
        }

        // Tells enemies where the player is and moves gunners' areas along; new enemies at once, the rest on the interval.
        private void Guide(Vector3 feet)
        {
            bool all = Time.time >= nextGuide;
            if (all) nextGuide = Time.time + Settings.huntInterval;
            foreach (var b in alive)
            {
                if (b.Perception == null) continue;
                // Their own sight always wins
                if (Settings.huntPlayer && (all || !b.Perception.HasTarget)) b.Perception.ShareContact(feet);
                if (b.IsRangedProfile && b.Perception.HasTarget && (all || !b.HasCombatZone)) MoveArea(b, feet);
            }
        }

        // Keeps a gunner fighting from around the player instead of around its squad.
        private void MoveArea(EnemyBrain b, Vector3 feet)
        {
            float follow = Settings.gunnerAreaFollow;
            if (b.HasCombatZone && (b.CombatZone.center - feet).sqrMagnitude < follow * follow) return;
            // A new area drops its firing point and cover: not mid-burst or halfway over a link
            if (b.Ranged.CurrentPhase == EnemyRangedAttack.Phase.Bursting) return;
            if (b.TryGetComponent<EnemyMover>(out var mover) && mover.Traversing) return;
            b.SetCombatZone(new Bounds(feet, new Vector3(Settings.gunnerArea, AreaHeight, Settings.gunnerArea)));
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
            float reach = Settings.nearDistance * Settings.nearDistance;
            foreach (var b in alive)
            {
                if ((b.transform.position - feet).sqrMagnitude <= reach) near++;
                if (!b.IsRangedProfile) continue;
                gunners++;
                TakeTurns(b, full);
            }
            Near = near;
            Gunners = gunners;
        }

        // With the limit reached, a gunner whose turn is up lets another shoot once its burst is done.
        private void TakeTurns(EnemyBrain b, bool full)
        {
            if (!b.HasRangedToken) { turns.Remove(b); return; }
            if (!turns.TryGetValue(b, out float since)) { turns[b] = Time.time; return; }
            if (!full || Time.time - since < Settings.gunnerTurn || b.Ranged.CurrentPhase == EnemyRangedAttack.Phase.Bursting) return;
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
            if (nextUp == null || nextUp.TotalCount > Target) nextUp = Settings.Pick(Target);
            var squad = nextUp;
            if (squad == null || Near + squad.TotalCount > Target || alive.Count + squad.TotalCount > Settings.maxAlive) return;
            nextSquad = Time.time + RetryDelay;
            if (!TryPickSpot(feet, out var spot)) return;

            readyAt[spot] = Time.time + Settings.spotCooldown;
            spotPosition = NavMesh.SamplePosition(spot.position, out var hit, SnapReach, NavMesh.AllAreas) ? hit.position : spot.position;
            Vector3 face = feet - spotPosition;
            face.y = 0f;
            spotFacing = face.sqrMagnitude > 0.01f ? Quaternion.LookRotation(face) : spot.rotation;

            incomingSquad = squad;
            nextUp = null;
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
                Near++;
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
