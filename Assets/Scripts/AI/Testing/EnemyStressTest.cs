#if UNITY_EDITOR || STATUS_DEBUG
using System.Collections.Generic;
using System.Text;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.AI;
using Combat.AI;
using Combat.Enemies;
using Combat.Loading;
using Combat.Spawning;

namespace Combat.Testing
{
    // Enemy count stress test: keeps N enemies alive in a ring around the player and records frame and AI cost.
    public class EnemyStressTest : MonoBehaviour, IWarmupSource
    {
        [Header("What to spawn")]
        public EnemyArchetypeSO archetype;
        [Tooltip("Optional layer (element, shield). Empty = the plain archetype.")]
        public EnemyModifierSO layer;

        [Header("Count")]
        [Min(0)] public int target;
        [Tooltip("Respawn as they die so the alive count stays at the target.")]
        public bool topUp = true;
        [Tooltip("Most spawns per frame, so a fill is spread over a few frames.")]
        [Min(1)] public int spawnsPerFrame = 10;
        [Tooltip("Most dead enemies replaced per frame by top-up. Low, since doors bring them in one at a time.")]
        [Min(1)] public int topUpPerFrame = 2;
        [Tooltip("A fill prewarms the pool to target + the body's Max Corpses + this, for bodies sinking or waiting to go back.")]
        [Min(0)] public int prewarmHeadroom = 50;
        [Tooltip("Enemies warmed behind the loading screen when the scene starts, with the archetype and layer set then. 0 = none.")]
        [Min(0)] public int warmUpFor = 200;

        [Header("Placement")]
        [Min(0f)] public float minRadius = 25f;
        [Min(0f)] public float maxRadius = 60f;
        [Tooltip("Spawned enemies engage the player at once instead of waiting to see or hear them.")]
        public bool alertOnSpawn = true;

        [Header("Readout")]
        [Tooltip("Seconds of frames the averages cover.")]
        [Min(1f)] public float window = 5f;
        public bool showOverlay = true;

        [Header("Runs")]
        [Tooltip("Run number for the next report; goes up by one after each save.")]
        [Min(0)] public int runNumber;
        [Tooltip("The player takes no damage while set.")]
        public bool invulnerablePlayer;
        [Tooltip("Spawned enemies stop at 1 health and can't die; shields still break and chain.")]
        public bool immortalEnemies;
        [Tooltip("A broken shield comes back this many seconds after its last hit. 0 = the shield's own recharge.")]
        [Min(0f)] public float shieldRefill;

        // Ten seconds uncapped at up to about 1600 fps
        private const int Capacity = 16384;
        private const float SummaryInterval = 0.25f;

        // Label, profiler category, marker name; built-in names read 0 if this Unity version names them differently
        private static readonly (string label, ProfilerCategory cat, string marker, bool ai)[] RowDefs =
        {
            ("Main thread", ProfilerCategory.Internal, "Main Thread", false),
            ("GOAP", ProfilerCategory.Ai, AIProfiling.GoapName, true),
            ("Brain", ProfilerCategory.Ai, AIProfiling.BrainName, true),
            ("Perception", ProfilerCategory.Ai, AIProfiling.PerceptionName, true),
            ("Mover", ProfilerCategory.Ai, AIProfiling.MoverName, true),
            ("Ragdoll death", ProfilerCategory.Ai, AIProfiling.RagdollName, true),
            ("Status VFX", ProfilerCategory.Ai, AIProfiling.StatusVfxName, true),
            ("NavMesh", ProfilerCategory.Ai, "NavMeshManager", false),
            ("Physics", ProfilerCategory.Physics, "Physics.Simulate", false),
            ("Animators", ProfilerCategory.Animation, "Director.ProcessFrame", false),
        };

        public struct Summary
        {
            public int Frames;
            public float Seconds;
            public float AvgMs, P95Ms, MaxMs;
            public float AiMs;
        }

        public static EnemyStressTest Active { get; private set; }

        public int Alive => alive.Count;
        public int Pending => pending;
        // A fill started by SetTarget; refills from top-up don't count
        public bool Filling => filling;
        public int Spawned { get; private set; }
        public int Killed { get; private set; }
        public string LastMessage { get; private set; } = "";
        public Summary Stats => summary;
        public int RowCount => RowDefs.Length;
        public string RowLabel(int i) => RowDefs[i].label;
        public bool RowIsAi(int i) => RowDefs[i].ai;
        public float RowMs(int i) => rowAvg[i];
        // Off while the suite runs; it saves each run itself
        public bool AutoSave { get; set; } = true;
        // What the player was doing (suite runs); empty for manual runs
        public string PlayerAction { get; set; } = "";
        // Extra header line for the report (statuses held, suite runs)
        public string RunNote { get; set; } = "";
        // Layers handed out in turn, one per spawn; empty = the single layer
        public readonly List<EnemyModifierSO> MixLayers = new List<EnemyModifierSO>();

        private readonly HashSet<EnemyBrain> alive = new HashSet<EnemyBrain>();
        private readonly List<EnemyBrain> scratch = new List<EnemyBrain>();
        private EnemySpawner spawner;
        private int pending;
        private bool filling;
        private EnemySpawnDef def;
        private EnemyArchetypeSO defArchetype;
        private EnemyModifierSO defLayer;

        private ProfilerRecorder[] recorders;
        private readonly float[] times = new float[Capacity];
        private readonly float[] frameMs = new float[Capacity];
        private float[,] rowValues;
        private int head, count;
        private readonly float[] rowAvg = new float[RowDefs.Length];
        private readonly List<float> sorted = new List<float>(Capacity);
        private Summary summary;
        private float nextSummary;
        private float statsStart;
        // One automatic save per fill, once the readout window has run in full
        private bool saveArmed;
        private CombatantHealth playerHealth;
        private bool invulnerableApplied;
        private GUIStyle style;

        // Health and shield per tracked enemy, looked up once
        private struct Parts { public CombatantHealth Health; public EnemyShield Shield; }
        private readonly Dictionary<EnemyBrain, Parts> parts = new Dictionary<EnemyBrain, Parts>();
        private bool immortalApplied;

        // ---- lifetime ----

        private void OnEnable()
        {
            Active = this;
            EnemyBrain.Killed += HandleKilled;
            rowValues ??= new float[Capacity, RowDefs.Length];
            recorders = new ProfilerRecorder[RowDefs.Length];
            for (int i = 0; i < RowDefs.Length; i++)
                recorders[i] = ProfilerRecorder.StartNew(RowDefs[i].cat, RowDefs[i].marker);
            ResetStats();
        }

        private void OnDisable()
        {
            if (Active == this) Active = null;
            EnemyBrain.Killed -= HandleKilled;
            if (invulnerableApplied && playerHealth != null) playerHealth.Invulnerable = false;
            invulnerableApplied = false;
            foreach (var b in alive) SetImmortal(b, false);
            immortalApplied = false;
            if (recorders != null) foreach (var r in recorders) r.Dispose();
            recorders = null;
        }

        private void HandleKilled(EnemyBrain b)
        {
            if (alive.Remove(b)) Killed++;
            parts.Remove(b);
        }

        public void AddWarmup(WarmupPlan plan)
        {
            if (warmUpFor <= 0 || archetype == null) return;
            plan.Expect(warmUpFor);
            plan.AddEnemy(CurrentDef(), warmUpFor, prewarmHeadroom);
        }

        // ---- controls ----

        // Fills to this many alive; with top-up on, keeps it there.
        public void SetTarget(int n)
        {
            target = Mathf.Max(0, n);
            pending = Mathf.Max(0, target - alive.Count);
            saveArmed = false;
            if (archetype == null) { LastMessage = "No archetype set."; pending = 0; return; }
            if (FindSpawner() == null) { LastMessage = "No EnemySpawner in the scene."; pending = 0; return; }
            // Corpses keep their instance, so the pool needs room for them too
            var d = CurrentDef();
            spawner.PrewarmTotal(d, target + EnemySpawner.CorpseRoom(d) + prewarmHeadroom);
            filling = pending > 0;
            LastMessage = filling ? $"Filling to {target}." : $"{alive.Count} alive.";
            // Nothing to fill: the new target's report starts now
            if (!filling && target > 0) { ResetStats(); saveArmed = true; }
        }

        // Returns every tracked enemy to its pool and stops spawning.
        public void Clear()
        {
            target = 0;
            pending = 0;
            filling = false;
            saveArmed = false;
            scratch.Clear();
            scratch.AddRange(alive);
            alive.Clear();
            foreach (var b in scratch)
            {
                if (b == null) continue;
                SetImmortal(b, false);
                var adapter = b.GetComponent<EnemyPoolAdapter>();
                if (adapter != null) adapter.Release();
            }
            scratch.Clear();
            parts.Clear();
            LastMessage = "Cleared.";
            ResetStats();
            PoolStats.ResetCounts();
        }

        public void ResetStats()
        {
            head = 0;
            count = 0;
            statsStart = Time.unscaledTime;
            summary = default;
            System.Array.Clear(rowAvg, 0, rowAvg.Length);
        }

        // ---- frame ----

        private void Update()
        {
            HandleKeys();
            Prune();
            ApplyInvulnerable();
            ApplyTestEnemies();

            if (!filling) Record();

            var player = AITargets.Player;
            if (player != null && archetype != null && FindSpawner() != null)
            {
                Vector3 feet = AITargets.FeetOf(player);
                if (topUp && !filling) pending = Mathf.Max(0, target - alive.Count);
                int limit = filling ? spawnsPerFrame : topUpPerFrame;
                for (int i = 0; i < limit && pending > 0; i++)
                {
                    if (!SpawnOne(feet)) { pending = 0; break; }
                    pending--;
                }
                if (alertOnSpawn && AITargets.PlayerAlive) Alert(feet);
            }

            // A fill's prewarm and spawn frames don't count toward the readout
            if (filling && pending == 0) { filling = false; ResetStats(); saveArmed = target > 0; LastMessage = $"{alive.Count} alive."; }

            if (Time.unscaledTime >= nextSummary)
            {
                nextSummary = Time.unscaledTime + SummaryInterval;
                Summarise();
            }

            if (saveArmed && Time.unscaledTime - statsStart >= window)
            {
                saveArmed = false;
                if (AutoSave) SaveReport();
            }
        }

        // Run 0: no enemies, saved once the readout window has run
        public void SaveBaseline()
        {
            Clear();
            saveArmed = true;
            LastMessage = $"Baseline: saving in {window:0} s.";
        }

        // Writes the report to the reports folder (or the given one); returns the file path, or null on failure.
        public string SaveReport(string folder = null)
        {
            string stem = $"run{runNumber:00}_{System.DateTime.Now:yyyy-MM-dd_HHmmss}_{StressReports.Token(archetype != null ? archetype.name : null)}";
            if (MixLayers.Count > 0) stem += "_mixed";
            else if (layer != null) stem += "_" + StressReports.Token(layer.name);
            stem += $"_{alive.Count}_topup-{(topUp ? "on" : "off")}";

            var lines = new StringBuilder();
            lines.AppendLine($"Run: {runNumber}");
            lines.AppendLine($"Invulnerable player: {(invulnerablePlayer ? "on" : "off")}");
            if (PlayerAction.Length > 0) lines.AppendLine($"Player: {PlayerAction}");
            lines.AppendLine($"Weapon: {HeldWeaponName()}");
            if (RunNote.Length > 0) lines.AppendLine(RunNote);
            if (immortalEnemies) lines.AppendLine("Immortal enemies: on");
            if (shieldRefill > 0f) lines.AppendLine($"Shield refill: {shieldRefill:0.##} s after the last hit");

            string path = StressReports.Save(stem, lines.ToString(), BuildReport(), folder);
            if (path != null) runNumber++;
            LastMessage = path != null ? "Saved " + System.IO.Path.GetFileName(path) : "Save failed; see the console.";
            return path;
        }

        // The player's held weapon by asset name, for report headers
        public static string HeldWeaponName()
        {
            var p = AITargets.Player;
            var held = p != null ? p.GetComponentInChildren<Combat.Weapons.WeaponLoadout>(true) : null;
            var src = held != null && held.Active != null ? held.Active.DamageSource : null;
            var w = src != null ? src.Weapon : null;
            return w != null ? w.name : "unknown";
        }

        // Keeps the player's Invulnerable flag set while the box is ticked (respawn clears it)
        private void ApplyInvulnerable()
        {
            if (!invulnerablePlayer && !invulnerableApplied) return;
            if (playerHealth == null)
            {
                var p = AITargets.Player;
                if (p == null) return;
                playerHealth = p.GetComponentInParent<CombatantHealth>();
                if (playerHealth == null) playerHealth = p.GetComponentInChildren<CombatantHealth>();
                if (playerHealth == null) return;
            }
            if (invulnerablePlayer) { if (!playerHealth.Invulnerable) playerHealth.Invulnerable = true; invulnerableApplied = true; }
            else { playerHealth.Invulnerable = false; invulnerableApplied = false; }
        }

        // Immortal flag on every tracked enemy when the box changes; refills broken shields
        private void ApplyTestEnemies()
        {
            if (immortalEnemies != immortalApplied)
            {
                foreach (var b in alive) SetImmortal(b, immortalEnemies);
                immortalApplied = immortalEnemies;
            }
            if (shieldRefill <= 0f) return;
            float now = Time.time;
            foreach (var b in alive)
            {
                if (b == null) continue;
                var s = PartsOf(b).Shield;
                if (s != null && s.Definition != null && !s.Up && now - s.LastAbsorbTime >= shieldRefill) s.Restore();
            }
        }

        private void SetImmortal(EnemyBrain b, bool on)
        {
            if (b == null) return;
            var h = PartsOf(b).Health;
            if (h != null) h.CannotDie = on;
        }

        private Parts PartsOf(EnemyBrain b)
        {
            if (parts.TryGetValue(b, out var p)) return p;
            p.Health = b.GetComponentInParent<CombatantHealth>();
            if (p.Health == null) p.Health = b.GetComponentInChildren<CombatantHealth>(true);
            p.Shield = p.Health != null ? p.Health.GetComponentInChildren<EnemyShield>(true) : null;
            if (p.Shield == null) p.Shield = b.GetComponentInChildren<EnemyShield>(true);
            parts[b] = p;
            return p;
        }

        private void HandleKeys()
        {
            var input = PlayerInputRouter.For(this);
            if (input == null || !input.DebugEnabled || SceneWarmup.Pending) return;
            var d = input.Debug;
            if (d.StressSpawn50.WasPressedThisFrame()) SetTarget(50);
            if (d.StressSpawn100.WasPressedThisFrame()) SetTarget(100);
            if (d.StressSpawn200.WasPressedThisFrame()) SetTarget(200);
            if (d.StressClear.WasPressedThisFrame()) Clear();
            if (d.StressTopUp.WasPressedThisFrame()) { topUp = !topUp; LastMessage = topUp ? "Top-up on." : "Top-up off."; }
        }

        // Drops enemies that left without dying (returned to the pool elsewhere)
        private void Prune()
        {
            scratch.Clear();
            foreach (var b in alive) if (b == null || !b.isActiveAndEnabled) scratch.Add(b);
            foreach (var b in scratch) { SetImmortal(b, false); alive.Remove(b); parts.Remove(b); }
            scratch.Clear();
        }

        private bool SpawnOne(Vector3 centre)
        {
            float max = Mathf.Max(minRadius, maxRadius);
            for (int t = 0; t < 4; t++)
            {
                float a = Random.value * Mathf.PI * 2f;
                float r = Mathf.Lerp(minRadius, max, Mathf.Sqrt(Random.value));
                Vector3 p = centre + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * r;
                if (!NavMesh.SamplePosition(p, out var hit, 4f, NavMesh.AllAreas)) continue;

                Vector3 face = centre - hit.position;
                face.y = 0f;
                var rot = face.sqrMagnitude > 0.01f ? Quaternion.LookRotation(face) : Quaternion.identity;
                var h = spawner.Spawn(NextDef(), hit.position, rot);
                if (h == null) { LastMessage = "Spawn failed; see the console."; return false; }

                var b = h.GameObject.GetComponent<EnemyBrain>();
                if (b != null)
                {
                    alive.Add(b);
                    // Always set, so a reused instance never keeps an old flag
                    parts.Remove(b);
                    SetImmortal(b, immortalEnemies);
                }
                Spawned++;
                return true;
            }
            LastMessage = "No NavMesh in the spawn ring.";
            return false;
        }

        // Unaware enemies get the player's position, as if a squadmate called it out
        private void Alert(Vector3 feet)
        {
            foreach (var b in alive)
                if (b != null && b.Perception != null && !b.Perception.HasTarget) b.Perception.ShareContact(feet);
        }

        private int mixNext;
        private EnemyArchetypeSO mixArchetype;
        private readonly Dictionary<EnemyModifierSO, EnemySpawnDef> mixDefs = new Dictionary<EnemyModifierSO, EnemySpawnDef>();

        // The next spawn's definition: the mix in turn, else the single layer
        private EnemySpawnDef NextDef()
        {
            if (MixLayers.Count == 0) return CurrentDef();
            if (mixArchetype != archetype) { mixDefs.Clear(); mixArchetype = archetype; }
            var l = MixLayers[mixNext++ % MixLayers.Count];
            if (l == null) return CurrentDef();
            if (!mixDefs.TryGetValue(l, out var d))
            {
                d = new EnemySpawnDef(null, archetype, new List<EnemyModifierSO> { l });
                mixDefs[l] = d;
            }
            return d;
        }

        private EnemySpawnDef CurrentDef()
        {
            if (defArchetype != archetype || defLayer != layer || !def.IsSet)
            {
                def = new EnemySpawnDef(null, archetype, layer != null ? new List<EnemyModifierSO> { layer } : null);
                defArchetype = archetype;
                defLayer = layer;
            }
            return def;
        }

        private EnemySpawner FindSpawner()
        {
            if (spawner == null) spawner = FindFirstObjectByType<EnemySpawner>();
            return spawner;
        }

        // Free and total instances in the archetype's body pool; false before it has one
        public bool PoolCounts(out int free, out int total)
        {
            free = total = 0;
            return archetype != null && FindSpawner() != null && spawner.PoolCounts(CurrentDef(), out free, out total);
        }

        // ---- readout ----

        private void Record()
        {
            times[head] = Time.unscaledTime;
            frameMs[head] = Time.unscaledDeltaTime * 1000f;
            for (int i = 0; i < RowDefs.Length; i++)
                rowValues[head, i] = recorders != null && recorders[i].Valid ? recorders[i].LastValue * 1e-6f : 0f;
            head = (head + 1) % Capacity;
            if (count < Capacity) count++;
        }

        private void Summarise()
        {
            float now = Time.unscaledTime;
            sorted.Clear();
            System.Array.Clear(rowAvg, 0, rowAvg.Length);
            float sum = 0f, max = 0f, oldest = now;

            for (int k = 0; k < count; k++)
            {
                int i = (head - 1 - k + Capacity) % Capacity;
                if (now - times[i] > window) break;
                float ms = frameMs[i];
                sorted.Add(ms);
                sum += ms;
                if (ms > max) max = ms;
                oldest = times[i];
                for (int r = 0; r < RowDefs.Length; r++) rowAvg[r] += rowValues[i, r];
            }

            int n = sorted.Count;
            summary = default;
            if (n == 0) return;
            for (int r = 0; r < RowDefs.Length; r++) rowAvg[r] /= n;
            sorted.Sort();
            summary.Frames = n;
            summary.Seconds = now - oldest;
            summary.AvgMs = sum / n;
            summary.P95Ms = sorted[Mathf.Min(n - 1, Mathf.FloorToInt(n * 0.95f))];
            summary.MaxMs = max;
            for (int r = 0; r < RowDefs.Length; r++) if (RowDefs[r].ai) summary.AiMs += rowAvg[r];
        }

        // Plain text for pasting: setup, counts, frame times and the cost per system.
        public string BuildReport()
        {
            Summarise();
            var s = summary;
            var sb = new StringBuilder();
            string what = archetype != null ? archetype.name : "none";
            if (MixLayers.Count > 0)
            {
                what += " + mixed:";
                foreach (var l in MixLayers) what += " " + (l != null ? l.name : "none");
            }
            else if (layer != null) what += " + " + layer.name;
            sb.AppendLine($"Enemy stress test: {what}");
            sb.AppendLine($"Alive {alive.Count} / target {target}, top-up {(topUp ? $"on ({topUpPerFrame} per frame)" : "off")}, alert {(alertOnSpawn ? "on" : "off")}, ring {minRadius:0}-{maxRadius:0} m");
            sb.AppendLine($"Spawned {Spawned}, killed {Killed}, corpses {EnemyRagdoll.CorpseCount}, brains {EnemyBrain.Active.Count}");
            if (PoolCounts(out int poolFree, out int poolTotal)) sb.AppendLine($"Pool: {poolFree} free of {poolTotal} (prewarm headroom {prewarmHeadroom})");
            sb.AppendLine($"Pickups: {Combat.Loot.ItemDrop.LiveCount} gear and {Combat.Economy.CoinDrop.Live.Count} coins on the floor, {Combat.Loot.PickupPool.FreeCount} free");
            sb.AppendLine($"Window {s.Seconds:0.0} s, {s.Frames} frames");
            sb.AppendLine($"Frame ms: avg {s.AvgMs:0.00}, p95 {s.P95Ms:0.00}, max {s.MaxMs:0.00} ({(s.AvgMs > 0f ? 1000f / s.AvgMs : 0f):0} fps avg)");
            sb.AppendLine($"AI total ms (our markers): {s.AiMs:0.00}");
            for (int r = 0; r < RowDefs.Length; r++)
                sb.AppendLine($"  {RowDefs[r].label} ({RowDefs[r].marker}): {rowAvg[r]:0.00} ms");
            sb.AppendLine("Built-in rows read 0 when the marker name is not found.");
            var planner = GoapControllerMono.Active;
            if (planner != null)
                sb.AppendLine(planner.planEveryFrame
                    ? $"Planning: every enemy every frame, {planner.PlansPerSecond:0} plans/s"
                    : $"Planning: {planner.nearRate:0.#}/s to {planner.nearDistance:0} m, {planner.midRate:0.#}/s to {planner.farDistance:0} m, {planner.farRate:0.#}/s beyond; {planner.PlansPerSecond:0} plans/s, {planner.PlansPerFrame:0.0} per frame");
            sb.AppendLine();
            sb.Append(PoolStats.Report());
            return sb.ToString();
        }

        private void OnGUI()
        {
            if (!showOverlay || (target == 0 && alive.Count == 0)) return;
            style ??= new GUIStyle(GUI.skin.box) { alignment = TextAnchor.UpperLeft, fontSize = 13, richText = true };
            var s = summary;
            string text = Filling
                ? $"<b>Stress</b>  filling {alive.Count} / {target}"
                : $"<b>Stress</b>  alive {alive.Count} / {target}  top-up {(topUp ? "on" : "off")}\n" +
                  $"frame avg {s.AvgMs:0.0} ms  p95 {s.P95Ms:0.0}  max {s.MaxMs:0.0}   AI {s.AiMs:0.00} ms";
            GUI.Box(new Rect(Screen.width - 380, 10, 370, Filling ? 26 : 44), text, style);
        }
    }
}
#endif
