#if UNITY_EDITOR || STATUS_DEBUG
using System.Collections.Generic;
using UnityEngine;
using Combat.Enemies;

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
            [Tooltip("Still: no input. Move: walks a circle. Shoot: stands and fires at the nearest enemy.")]
            public StressAutopilot.Mode player;
        }

        [Tooltip("Seconds after a fill before measuring, so enemies reach the player.")]
        [Min(0f)] public float settleSeconds = 5f;
        [Tooltip("Seconds measured per run (the readout window).")]
        [Min(1f)] public float measureSeconds = 10f;
        public List<Step> steps = new List<Step>();

        // Reset, fill, settle and measure per run
        public float EstimatedSeconds => steps.Count * (2f + settleSeconds + measureSeconds);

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

        private void Add(int run, int enemies, EnemyModifierSO layer, bool topUp, StressAutopilot.Mode player)
        {
            steps.Add(new Step { run = run, enemies = enemies, layer = layer, topUp = topUp, player = player });
        }
    }
}
#endif
