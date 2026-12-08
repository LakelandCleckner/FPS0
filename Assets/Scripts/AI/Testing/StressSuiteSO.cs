#if UNITY_EDITOR || STATUS_DEBUG
using System.Collections.Generic;
using UnityEngine;
using Combat.Enemies;
using Combat.Status;
using Combat.Weapons;

namespace Combat.Testing
{
    // The stress suite: runs played back to back by StressSuiteRunner, one report each plus a summary.
    [CreateAssetMenu(menuName = "FPS0/Testing/Stress Suite", fileName = "StressSuite")]
    public class StressSuiteSO : ScriptableObject
    {
        [System.Serializable]
        public class Step
        {
            [Min(0)] public int run;
            [Min(0)] public int enemies;
            [Tooltip("Optional layer (element, shield). Empty = the plain archetype.")]
            public EnemyModifierSO layer;
            [Tooltip("Respawn as they die so the count holds.")]
            public bool topUp;
            [Tooltip("Still: no input. Move: walks a circle. Shoot: walks the circle and fires, clearing its path first.")]
            public StressAutopilot.Mode player;
            [Tooltip("Seconds measured for this run. 0 = the suite's measure time.")]
            [Min(0f)] public float measureSeconds;
            [Tooltip("Layers handed out in turn, one per enemy (mixed runs). Overrides Layer when set.")]
            public List<EnemyModifierSO> mixLayers = new List<EnemyModifierSO>();
            [Tooltip("Statuses held on every enemy at full aura; with several, each enemy gets the next in turn. Enemies are kept alive.")]
            public List<StatusSO> statuses = new List<StatusSO>();
            [Tooltip("Weapon for this run. Empty = the suite's weapon.")]
            public WeaponSO weapon;

            public float Measure(StressSuiteSO suite) => measureSeconds > 0f ? measureSeconds : suite.measureSeconds;
            public WeaponSO Weapon(StressSuiteSO suite) => weapon != null ? weapon : suite.weapon;

            public string LayerLabel => mixLayers.Count > 0 ? $"mixed ({mixLayers.Count})" : layer != null ? layer.name : "-";
            public string StatusLabel => statuses.Count > 1 ? $"mixed ({statuses.Count})" : statuses.Count == 1 && statuses[0] != null ? statuses[0].name : "-";
        }

        // Shooting runs measure longer so deaths and refills settle into a steady rate
        public const float ShootMeasureSeconds = 30f;
        public const float StatusMeasureSeconds = 15f;

        [Tooltip("Seconds after a fill before measuring, so enemies reach the player.")]
        [Min(0f)] public float settleSeconds = 5f;
        [Tooltip("Seconds measured per run (the readout window).")]
        [Min(1f)] public float measureSeconds = 10f;
        [Tooltip("After each clean measure, record the Profiler for the same length and read it into a _profile.txt per run (editor only).")]
        public bool profile = true;
        [Tooltip("Also stream each run's profile window to a .raw file (every frame; hundreds of MB per run) to open in the Profiler or Profile Analyzer.")]
        public bool saveCapture = false;
        [Tooltip("Swapped into the held slot for the suite (StressRifle: one-shot kills). Empty = the player's own gun.")]
        public WeaponSO weapon;
        public List<Step> steps = new List<Step>();

        // Reset, fill, settle and measure per run
        public float EstimatedSeconds
        {
            get
            {
                float t = 0f;
                foreach (var s in steps) t += 2f + settleSeconds + s.Measure(this) * (profile ? 2f : 1f);
                return t;
            }
        }

        // Baseline, moving at 50/100/200 without top-up, shooting at 50/100/200 with top-up, shooting into a layer
        public void FillDefault(EnemyModifierSO fireLayer)
        {
            steps.Clear();
            Add(0, 0, null, false, StressAutopilot.Mode.Still);
            Add(1, 50, null, false, StressAutopilot.Mode.Move);
            Add(2, 100, null, false, StressAutopilot.Mode.Move);
            Add(3, 200, null, false, StressAutopilot.Mode.Move);
            Add(4, 50, null, true, StressAutopilot.Mode.Shoot);
            Add(5, 100, null, true, StressAutopilot.Mode.Shoot);
            Add(6, 200, null, true, StressAutopilot.Mode.Shoot);
            Add(7, 100, fireLayer, true, StressAutopilot.Mode.Shoot);
        }

        private Step Add(int run, int enemies, EnemyModifierSO layer, bool topUp, StressAutopilot.Mode player)
        {
            var s = new Step { run = run, enemies = enemies, layer = layer, topUp = topUp, player = player,
                               measureSeconds = player == StressAutopilot.Mode.Shoot ? ShootMeasureSeconds : 0f };
            steps.Add(s);
            return s;
        }

        // A status held on every enemy at full aura; the player stands still
        public void AddStatusRun(int run, int enemies, params StatusSO[] held)
        {
            var s = Add(run, enemies, null, true, StressAutopilot.Mode.Still);
            s.measureSeconds = StatusMeasureSeconds;
            foreach (var h in held) if (h != null) s.statuses.Add(h);
        }

        // Shielded enemies shot with the given weapon (match the element for break effects)
        public void AddShieldRun(int run, int enemies, WeaponSO weapon, params EnemyModifierSO[] shields)
        {
            var s = Add(run, enemies, shields.Length == 1 ? shields[0] : null, true, StressAutopilot.Mode.Shoot);
            s.weapon = weapon;
            if (shields.Length > 1) foreach (var l in shields) if (l != null) s.mixLayers.Add(l);
        }
    }
}
#endif
