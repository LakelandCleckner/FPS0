using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Combat.Loading
{
    // Collects a scene's warm-up plan and works through it a few milliseconds per frame. Driven by SceneLoader.
    public static class SceneWarmup
    {
        // Work per frame, so the bar keeps moving (seconds)
        private const double FrameBudget = 0.012;

        // One finished step: how many items and how long they took, without the frames drawn in between
        public struct StepTime
        {
            public string Label;
            public int Made;
            public double Ms;
        }

        private static readonly List<StepTime> lastSteps = new List<StepTime>();

        // True from the start of a load until the scene is warm; runs wait for it and spawners leave their prewarm to it
        public static bool Pending { get; private set; }
        // Enemies at once the current scene is warmed for
        public static int MaxEnemies { get; private set; } = WarmupPlan.ReferenceEnemies;
        // The last warm-up, for the readouts
        public static IReadOnlyList<StepTime> LastSteps => lastSteps;
        public static double LastSeconds { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Pending = false;
            MaxEnemies = WarmupPlan.ReferenceEnemies;
            lastSteps.Clear();
            LastSeconds = 0;
        }

        public static void Begin() => Pending = true;

        // Pool peaks count from here
        public static void End()
        {
            Pending = false;
            PoolStats.ResetCounts();
        }

        // A count tuned at the reference enemy count, for this scene's
        public static int Scaled(int reference)
            => reference <= 0 ? 0 : Mathf.Max(1, Mathf.CeilToInt(reference * (float)MaxEnemies / WarmupPlan.ReferenceEnemies));

        // Everything the active sources in the loaded scenes ask for
        public static WarmupPlan Collect()
        {
            var plan = new WarmupPlan();
            foreach (var b in UnityEngine.Object.FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None))
            {
                if (!(b is IWarmupSource source)) continue;
                try { source.AddWarmup(plan); }
                catch (Exception e) { Debug.LogException(e, b); }
            }
#if UNITY_EDITOR
            if (ShaderVariantRecording.Active) plan.AddEverything();
#endif
            return plan;
        }

        // Fills the bar from 'from' to 1. A step that throws is logged and skipped, so loading always finishes.
        public static IEnumerator Run(WarmupPlan plan, LoadingScreen screen, float from)
        {
            MaxEnemies = plan.MaxEnemies;
            lastSteps.Clear();
            LastSeconds = 0;
            if (plan.Empty) yield break;

            List<WarmupPlan.Step> steps;
            try { steps = plan.Build(); }
            catch (Exception e) { Debug.LogException(e); yield break; }

            float cost = 0f;
            foreach (var s in steps) cost += s.Cost * s.Total;
            double start = Time.realtimeSinceStartupAsDouble;
            double frame = start;
            float done = 0f;
            int made = 0;

            foreach (var s in steps)
            {
                // Share fixed before Prepare changes the total, so the bar never goes back
                float share = s.Cost * s.Total;
                int stepMade = 0;
                double work = 0;
                double sliceStart = Time.realtimeSinceStartupAsDouble;
                bool ok = Try(() => s.Prepare?.Invoke(s));
                for (int i = 0; ok && i < s.Total; i++)
                {
                    int item = i;
                    ok = Try(() => s.Make(item));
                    if (ok) stepMade++;
                    double now = Time.realtimeSinceStartupAsDouble;
                    if (now - frame < FrameBudget) continue;
                    work += now - sliceStart;
                    float p = (done + share * (i + 1) / s.Total) / cost;
                    screen.Show($"{s.Label} {i + 1} / {s.Total}", Mathf.Lerp(from, 1f, p));
                    yield return null;
                    frame = sliceStart = Time.realtimeSinceStartupAsDouble;
                }
                work += Time.realtimeSinceStartupAsDouble - sliceStart;
                lastSteps.Add(new StepTime { Label = s.Label, Made = stepMade, Ms = work * 1000.0 });
                made += stepMade;
                done += share;
            }
            screen.Show("Rehearsing effects", 1f);
            double rehearsal = Time.realtimeSinceStartupAsDouble;
            yield return WarmupRehearsal.Play(plan);
            if (WarmupRehearsal.LastCount > 0)
                lastSteps.Add(new StepTime { Label = "Rehearsal (frames drawn included)", Made = WarmupRehearsal.LastCount, Ms = (Time.realtimeSinceStartupAsDouble - rehearsal) * 1000.0 });

            // Full collection now, so the warm-up's garbage isn't collected in the first fight
            screen.Show("Cleaning up memory", 1f);
            yield return null;
            double collect = Time.realtimeSinceStartupAsDouble;
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            lastSteps.Add(new StepTime { Label = "Garbage collection", Made = 1, Ms = (Time.realtimeSinceStartupAsDouble - collect) * 1000.0 });

            screen.Show("Ready", 1f);
            LastSeconds = Time.realtimeSinceStartupAsDouble - start;
            Debug.Log($"[Warmup] {SceneManager.GetActiveScene().name}: {made} items for {MaxEnemies} enemies in {LastSeconds:0.00} s.");
        }

        private static bool Try(Action a)
        {
            try { a(); return true; }
            catch (Exception e) { Debug.LogException(e); return false; }
        }
    }
}
