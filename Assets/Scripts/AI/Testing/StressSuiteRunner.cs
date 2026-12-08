#if UNITY_EDITOR || STATUS_DEBUG
using System.Collections;
using System.Text;
using UnityEngine;
using Combat.AI;
using Combat.Enemies;

namespace Combat.Testing
{
    // Plays a StressSuiteSO hands-free: per run clear, fill, settle, measure, save; then a summary table.
    public class StressSuiteRunner : MonoBehaviour
    {
        private const float ResetSeconds = 1f;
        private const float FillTimeout = 60f;
        // Covers the equip animation after the weapon swap
        private const float EquipSeconds = 1.5f;

        public static StressSuiteRunner Current { get; private set; }
        public static string LastStatus { get; private set; } = "";
        public static string LastFolder { get; private set; } = "";

        public string Status { get; private set; } = "";

        private EnemyStressTest stress;
        private StressSuiteSO suite;
        private readonly StressAutopilot pilot = new StressAutopilot();
        private StressAutopilot.Mode mode;
        private bool finished;
        private string folder;
        private StringBuilder table;
        private string firstScreen;
        private bool screenChanged;
        private Vector3 startPos;
        private Quaternion startRot;

        // Settings put back when the suite ends
        private float oldWindow;
        private EnemyModifierSO oldLayer;
        private bool oldTopUp, oldInvulnerable;
        private int oldVSync, oldFrameRate;
        private bool swappedWeapon;
        private string weaponNote = "";

        // include[i] false skips step i; null runs every step
        public static StressSuiteRunner Run(EnemyStressTest stress, StressSuiteSO suite, bool[] include = null)
        {
            if (Current != null || stress == null || suite == null) return Current;
            var r = stress.gameObject.AddComponent<StressSuiteRunner>();
            r.stress = stress;
            r.suite = suite;
            r.include = include != null ? (bool[])include.Clone() : null;
            return r;
        }

        private bool[] include;

        private bool Included(int i) => include == null || i >= include.Length || include[i];

        private int IncludedCount()
        {
            int n = 0;
            for (int i = 0; i < suite.steps.Count; i++) if (Included(i)) n++;
            return n;
        }

        private void Start()
        {
            Current = this;
            StartCoroutine(Play());
        }

        private void Update()
        {
            if (pilot.Running) pilot.Tick(mode, Time.deltaTime);
        }

        public void Stop()
        {
            StopAllCoroutines();
            Finish("Stopped.");
        }

        // Leaving play mode: put settings back but leave the scene objects alone
        private void OnDisable() => Finish("Stopped.", true);

        private IEnumerator Play()
        {
            oldWindow = stress.window;
            oldLayer = stress.layer;
            oldTopUp = stress.topUp;
            oldInvulnerable = stress.invulnerablePlayer;
            oldVSync = QualitySettings.vSyncCount;
            oldFrameRate = Application.targetFrameRate;

            if (!pilot.Begin()) { Finish("No player to drive (needs a Player tag and MouseLook)."); yield break; }
            var player = AITargets.Player;
            startPos = player.position;
            startRot = player.rotation;

            stress.AutoSave = false;
            stress.invulnerablePlayer = true;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;

            if (suite.weapon != null && !StressWeapon.Equipped)
            {
                swappedWeapon = StressWeapon.TryEquip(suite.weapon, out var reason);
                if (!swappedWeapon)
                {
                    weaponNote = $"Weapon swap skipped ({reason}); the player's own gun was used.";
                    Debug.LogWarning("[Stress suite] " + weaponNote);
                }
                else yield return Wait(EquipSeconds, "Equipping " + suite.weapon.name);
            }

            folder = StressReports.NewSuiteFolder();
            firstScreen = ScreenSize();
            table = new StringBuilder();
            TableHeader();

            int total = IncludedCount(), done = 0;
            for (int i = 0; i < suite.steps.Count; i++)
            {
                if (!Included(i)) continue;
                var step = suite.steps[i];
                string tag = $"Run {step.run} ({++done}/{total})";

                mode = StressAutopilot.Mode.Still;
                stress.Clear();
                EnemyRagdoll.ReleaseAllCorpses();
                pilot.PlaceAt(startPos, startRot);
                yield return Wait(ResetSeconds, tag + ": resetting");

                stress.layer = step.layer;
                stress.topUp = step.topUp;
                float measure = step.Measure(suite);
                stress.window = measure;
                stress.runNumber = step.run;
                stress.PlayerAction = step.player.ToString().ToLowerInvariant();
                if (step.enemies > 0)
                {
                    stress.SetTarget(step.enemies);
                    float until = Time.unscaledTime + FillTimeout;
                    while (stress.Filling && Time.unscaledTime < until)
                    {
                        Status = $"{tag}: filling {stress.Alive} / {step.enemies}";
                        yield return null;
                    }
                }

                mode = step.player;
                yield return Wait(suite.settleSeconds, tag + ": settling");

                stress.ResetStats();
                int kills = stress.Killed;
                yield return Wait(measure, tag + ": measuring");

                string path = stress.SaveReport(folder);
                if (ScreenSize() != firstScreen) screenChanged = true;
                TableRow(step, stress.Killed - kills, path);
            }

            mode = StressAutopilot.Mode.Still;
            Finish(null);
        }

        private IEnumerator Wait(float seconds, string phase)
        {
            float end = Time.unscaledTime + seconds;
            while (Time.unscaledTime < end)
            {
                Status = $"{phase} {end - Time.unscaledTime:0} s";
                yield return null;
            }
        }

        // Puts everything back; null message = the suite completed
        private void Finish(string message, bool teardown = false)
        {
            if (finished) return;
            finished = true;
            pilot.End();
            if (stress != null)
            {
                if (!teardown) stress.Clear();
                stress.window = oldWindow;
                stress.layer = oldLayer;
                stress.topUp = oldTopUp;
                stress.invulnerablePlayer = oldInvulnerable;
                stress.PlayerAction = "";
                stress.AutoSave = true;
            }
            QualitySettings.vSyncCount = oldVSync;
            Application.targetFrameRate = oldFrameRate;
            if (swappedWeapon && !teardown) StressWeapon.Restore();

            if (message == null && table != null)
            {
                if (screenChanged) table.AppendLine().AppendLine("Note: the screen size changed during the suite; see each report's header.");
                string summary = StressReports.WriteText(folder, "summary.txt", table.ToString());
                LastStatus = summary != null ? "Suite done: " + System.IO.Path.GetFileName(folder) : "Suite done, but the summary failed to save; see the console.";
            }
            else LastStatus = message ?? "";
            LastFolder = folder ?? "";
            Status = LastStatus;
            if (Current == this) Current = null;
            if (!teardown) Destroy(this);
        }

        // ---- summary ----

        private void TableHeader()
        {
            table.Append(StressReports.MachineHeader());
            table.AppendLine($"Suite: {suite.name}, {IncludedCount()} of {suite.steps.Count} runs, settle {suite.settleSeconds:0} s, measure per run in the Secs column");
            table.AppendLine($"Enemy: {(stress.archetype != null ? stress.archetype.name : "none")}; player invulnerable; vSyncCount 0 and targetFrameRate -1 during the suite");
            table.AppendLine("Weapon: " + EnemyStressTest.HeldWeaponName());
            if (weaponNote.Length > 0) table.AppendLine(weaponNote);
            table.AppendLine("Times are ms per frame, averaged over the measure window. Kills = enemies killed while measuring.");
            table.AppendLine();
            var sb = new StringBuilder();
            sb.Append(Col("Run", 4)).Append(Col("Enemies", 8)).Append(Col("Layer", 16)).Append(Col("TopUp", 6)).Append(Col("Player", 7))
              .Append(Col("Alive", 6)).Append(Col("Kills", 6)).Append(Col("Kill/s", 7)).Append(Col("Secs", 5)).Append(Col("Frames", 7))
              .Append(Col("Avg", 7)).Append(Col("P95", 7)).Append(Col("Max", 7)).Append(Col("FPS", 5)).Append(Col("AI", 7));
            for (int r = 0; r < stress.RowCount; r++) sb.Append(Col(stress.RowLabel(r), Mathf.Max(8, stress.RowLabel(r).Length + 2)));
            sb.Append("File");
            table.AppendLine(sb.ToString());
        }

        private void TableRow(StressSuiteSO.Step step, int kills, string path)
        {
            var s = stress.Stats;
            var sb = new StringBuilder();
            sb.Append(Col(step.run.ToString(), 4)).Append(Col(step.enemies.ToString(), 8))
              .Append(Col(step.layer != null ? step.layer.name : "-", 16)).Append(Col(step.topUp ? "on" : "off", 6))
              .Append(Col(step.player.ToString().ToLowerInvariant(), 7))
              .Append(Col(stress.Alive.ToString(), 6)).Append(Col(kills.ToString(), 6))
              .Append(Col((s.Seconds > 0f ? kills / s.Seconds : 0f).ToString("0.0"), 7)).Append(Col(s.Seconds.ToString("0"), 5))
              .Append(Col(s.Frames.ToString(), 7))
              .Append(Col(s.AvgMs.ToString("0.00"), 7)).Append(Col(s.P95Ms.ToString("0.00"), 7)).Append(Col(s.MaxMs.ToString("0.00"), 7))
              .Append(Col((s.AvgMs > 0f ? 1000f / s.AvgMs : 0f).ToString("0"), 5)).Append(Col(s.AiMs.ToString("0.00"), 7));
            for (int r = 0; r < stress.RowCount; r++) sb.Append(Col(stress.RowMs(r).ToString("0.00"), Mathf.Max(8, stress.RowLabel(r).Length + 2)));
            sb.Append(path != null ? System.IO.Path.GetFileName(path) : "save failed");
            table.AppendLine(sb.ToString());
        }

        private static string Col(string text, int width) => text.PadRight(width);

        private static string ScreenSize() => $"{Screen.width}x{Screen.height}";
    }
}
#endif
