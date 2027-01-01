using System;
using System.Collections;
using UnityEngine;
using Combat.Enemies;
using Combat.Loading;
using Combat.Progression;
using Combat.Sources;

namespace Combat.Runs
{
    // One run at a time: picks the tier, counts down the timer, fills progress from kills, and ends cleared or failed.
    // The run space (rooms or a map), the boss, deaths and rewards hook into its events.
    public class RunManager : MonoBehaviour, IWarmupSource
    {
        // Loading: the run space gets ready (a map loads) before the timer starts.
        public enum State { Idle, Running, Boss, Cleared, Failed, Loading }

        [SerializeField] private RunSettingsSO settings;
        [Tooltip("Found in the scene if empty.")]
        [SerializeField] private PlayerXp xp;

        public static RunManager Active { get; private set; }

        // Counts the runs begun since the game started; 0 before the first
        public static int RunNumber { get; private set; }

        public RunSettingsSO Settings => settings;
        public State Current { get; private set; } = State.Idle;
        public int RunTier { get; private set; }
        public float TimeLeft { get; private set; }
        public float Progress { get; private set; }
        public int Deaths { get; private set; }
        public int Kills { get; private set; }
        // Seconds the death penalties took off the timer.
        public float TimeLostToDeaths { get; private set; }
        // The player ended the last run from the pause menu.
        public bool GaveUp { get; private set; }
        // Best tier cleared this session; the next one up is unlocked.
        public int HighestCleared { get; private set; }
        // The current or last run cleared a tier that had never been cleared.
        public bool NewBest { get; private set; }

        // Started from a hub launch; its end returns to the hub.
        public bool Launched { get; private set; }
        // Scenes without a run space (the hub) never start runs.
        public bool HasSpace => rooms != null || maps != null;

        private RunRooms rooms;
        private RunMaps maps;
        private IRunSpace chosen;

        // The space of the current or last run; before any run, the one the settings pick.
        public IRunSpace Space => chosen ?? PickSpace();

        public bool InRun => Current == State.Running || Current == State.Boss;
        // Cleared, with the player still in the boss room until they take the exit.
        public bool AwaitingExit { get; private set; }
        // Maps have their own target
        public float ProgressTarget => settings == null ? 0f : Space is RunMaps ? settings.mapProgressTarget : settings.progressTarget;
        public bool ProgressFull => settings != null && Progress >= ProgressTarget;
        public float ProgressFraction => settings != null ? Mathf.Clamp01(Progress / ProgressTarget) : 0f;

        public event Action<RunManager> Started;
        // The bar is full; the boss portal can open.
        public event Action<RunManager> ProgressFilled;
        public event Action<RunManager> BossStarted;
        public event Action<RunManager> Cleared;
        public event Action<RunManager> Failed;
        // A failed run, or a cleared run once the player takes the exit.
        public event Action<RunManager> Ended;
        // A death during a run, after its time penalty.
        public event Action<RunManager> Died;

        private void Awake()
        {
            Active = this;
            if (xp == null) xp = FindFirstObjectByType<PlayerXp>();
            rooms = GetComponent<RunRooms>();
            maps = GetComponent<RunMaps>();
            if (settings == null) Debug.LogWarning("[RunManager] No run settings.");
            else if (settings.UsesMaps && rooms != null && maps == null) Debug.LogWarning("[RunManager] Run settings are on Maps but there is no RunMaps here; runs use rooms.");
#if UNITY_EDITOR
            RunPoolReport.Attach(this);
#endif
        }

        // Bodies and effects for this run's rooms and bosses.
        public void AddWarmup(WarmupPlan plan)
        {
            if (HasSpace && settings != null) settings.AddWarmup(plan);
        }

        // A frame after Start, so the save, HUD and respawn point are ready before a launched run begins.
        // Also waits for the warm-up, so the timer never runs behind the loading screen.
        private IEnumerator Start()
        {
            yield return null;
            while (SceneWarmup.Pending) yield return null;
            if (!HasSpace || !RunLaunch.TryTake(out int tier, out bool stay)) yield break;
            if (StartRun(tier)) Launched = !stay;
            else Debug.LogWarning($"[RunManager] Couldn't start launched tier {tier}; highest cleared is {HighestCleared}.");
        }

        private void OnDestroy() { if (Active == this) Active = null; }
        private void OnEnable() { if (xp != null) xp.KillAwarded += HandleKill; }
        private void OnDisable() { if (xp != null) xp.KillAwarded -= HandleKill; }

        public bool IsUnlocked(int tier) => tier >= 1 && tier <= HighestCleared + 1;

        public bool CanStart(int tier) => HasSpace && !InRun && Current != State.Loading && !AwaitingExit && IsUnlocked(tier);

        // Maps when the settings ask for them or a tool asked for a map; rooms otherwise.
        private IRunSpace PickSpace()
        {
            bool wantMaps = (settings != null && settings.UsesMaps) || RunLaunch.HasMap;
            if (wantMaps && maps != null) return maps;
            return rooms != null ? rooms : (IRunSpace)maps;
        }

        public bool StartRun(int tier)
        {
            if (settings == null || !CanStart(tier)) return false;
            Launched = false;
            RunTier = tier;
            Tier.Set(tier);
            TimeLeft = settings.timeLimit;
            Progress = 0f;
            Deaths = 0;
            Kills = 0;
            TimeLostToDeaths = 0f;
            GaveUp = false;
            NewBest = false;
            chosen = PickSpace();
            var prepare = chosen.Prepare(this);
            if (prepare == null) Begin();
            else
            {
                Current = State.Loading;
                StartCoroutine(PrepareThenBegin(prepare));
            }
            return true;
        }

        private IEnumerator PrepareThenBegin(IEnumerator prepare)
        {
            yield return prepare;
            // Sent back to idle while loading
            if (Current != State.Loading) yield break;
            if (!chosen.Ready)
            {
                Current = State.Idle;
                Debug.LogWarning($"[RunManager] The run space wasn't ready; tier {RunTier} run not started.");
                yield return BackToHub();
                yield break;
            }
            Begin();
        }

        // A launched run that couldn't start goes back to the hub.
        private IEnumerator BackToHub()
        {
            // Launched is set just after StartRun returns
            yield return null;
            while (SceneLoader.Busy) yield return null;
            if (!Launched || Current != State.Idle) yield break;
            Launched = false;
            SceneLoader.Travel(RunLaunch.HubScene);
        }

        private void Begin()
        {
            Current = State.Running;
            RunNumber++;
            Debug.Log($"[RunManager] Tier {RunTier} run started.");
            Started?.Invoke(this);
        }

        private void Update()
        {
            if (!InRun) return;
            TimeLeft -= Time.deltaTime;
            if (TimeLeft <= 0f) { TimeLeft = 0f; FailRun(); }
        }

        private void HandleKill(EnemyRank rank, int tier, WeaponDamageSource weapon, float killXp)
        {
            if (InRun) Kills++;
            if (Current != State.Running || settings == null) return;
            AddProgress(settings.ProgressFor(rank));
        }

        public void AddProgress(float amount)
        {
            if (Current != State.Running || amount <= 0f) return;
            bool wasFull = ProgressFull;
            Progress = Mathf.Min(Progress + amount, ProgressTarget);
            if (!wasFull && ProgressFull) ProgressFilled?.Invoke(this);
        }

        // Moves into the boss fight once the bar is full.
        public bool BeginBoss()
        {
            if (Current != State.Running || !ProgressFull) return false;
            Current = State.Boss;
            BossStarted?.Invoke(this);
            return true;
        }

        public void ClearRun()
        {
            if (!InRun) return;
            Current = State.Cleared;
            AwaitingExit = true;
            NewBest = RunTier > HighestCleared;
            HighestCleared = Mathf.Max(HighestCleared, RunTier);
            Debug.Log($"[RunManager] Tier {RunTier} cleared with {TimeLeft:0}s left, {Deaths} deaths.");
            Cleared?.Invoke(this);
        }

        // Ends a cleared run once the player takes the exit.
        public void ExitRun()
        {
            if (!AwaitingExit) return;
            AwaitingExit = false;
            Ended?.Invoke(this);
        }

        public void FailRun()
        {
            if (!InRun) return;
            Current = State.Failed;
            Debug.Log($"[RunManager] Tier {RunTier} failed.");
            Failed?.Invoke(this);
            Ended?.Invoke(this);
        }

        // The player's own choice: a failed run, without the results screen.
        public void GiveUp()
        {
            if (!InRun) return;
            GaveUp = true;
            FailRun();
        }

        // A death: counts it and takes time off.
        public void RecordDeath()
        {
            if (!InRun || settings == null) return;
            Deaths++;
            float penalty = Current == State.Boss ? settings.bossDeathPenalty : settings.deathPenalty;
            // The last penalty can be longer than what was left
            TimeLostToDeaths += Mathf.Min(penalty, TimeLeft);
            TimeLeft -= penalty;
            Died?.Invoke(this);
            if (TimeLeft <= 0f) { TimeLeft = 0f; FailRun(); }
        }

        public void SetHighestCleared(int tier) => HighestCleared = Mathf.Max(0, tier);

        // Adds or removes run time; running out fails the run.
        public void AddTime(float seconds)
        {
            if (!InRun) return;
            TimeLeft += seconds;
            if (TimeLeft <= 0f) { TimeLeft = 0f; FailRun(); }
        }

        // Back to idle after a run has ended.
        public void ReturnToIdle()
        {
            if (InRun) return;
            ExitRun();
            Current = State.Idle;
        }

        // Inspector shortcuts until the run tool exists.
        [ContextMenu("Start next tier")]
        private void StartNextTier() { ReturnToIdle(); StartRun(HighestCleared + 1); }

        [ContextMenu("Fill progress")]
        private void FillProgress() { if (settings != null) AddProgress(ProgressTarget); }

        [ContextMenu("Clear run")]
        private void ForceClear() => ClearRun();

        [ContextMenu("Take exit")]
        private void TakeExit() => ExitRun();

        [ContextMenu("Fail run")]
        private void ForceFail() => FailRun();
    }
}
