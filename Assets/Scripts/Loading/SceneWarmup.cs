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
        private const float FrameBudget = 0.012f;

        // True from the start of a load until the scene is warm; runs wait for it and spawners leave their prewarm to it
        public static bool Pending { get; private set; }
        // Enemies at once the current scene is warmed for
        public static int MaxEnemies { get; private set; } = WarmupPlan.ReferenceEnemies;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Pending = false;
            MaxEnemies = WarmupPlan.ReferenceEnemies;
        }

        public static void Begin() => Pending = true;
        public static void End() => Pending = false;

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
            return plan;
        }

        // Fills the bar from 'from' to 1. A step that throws is logged and skipped, so loading always finishes.
        public static IEnumerator Run(WarmupPlan plan, LoadingScreen screen, float from)
        {
            MaxEnemies = plan.MaxEnemies;
            if (plan.Empty) yield break;

            List<WarmupPlan.Step> steps;
            try { steps = plan.Build(); }
            catch (Exception e) { Debug.LogException(e); yield break; }

            float cost = 0f;
            foreach (var s in steps) cost += s.Cost * s.Total;
            float start = Time.realtimeSinceStartup;
            float frame = start;
            float done = 0f;
            int made = 0;

            foreach (var s in steps)
            {
                // Share fixed before Prepare changes the total, so the bar never goes back
                float share = s.Cost * s.Total;
                bool ok = Try(() => s.Prepare?.Invoke(s));
                for (int i = 0; ok && i < s.Total; i++)
                {
                    int item = i;
                    ok = Try(() => s.Make(item));
                    if (ok) made++;
                    if (Time.realtimeSinceStartup - frame < FrameBudget) continue;
                    float p = (done + share * (i + 1) / s.Total) / cost;
                    screen.Show($"{s.Label} {i + 1} / {s.Total}", Mathf.Lerp(from, 1f, p));
                    yield return null;
                    frame = Time.realtimeSinceStartup;
                }
                done += share;
            }
            screen.Show("Ready", 1f);
            Debug.Log($"[Warmup] {SceneManager.GetActiveScene().name}: {made} items for {MaxEnemies} enemies in {Time.realtimeSinceStartup - start:0.00} s.");
        }

        private static bool Try(Action a)
        {
            try { a(); return true; }
            catch (Exception e) { Debug.LogException(e); return false; }
        }
    }
}
