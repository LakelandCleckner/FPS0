using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using Combat.Effects;
using Combat.Enemies;
using Combat.Spawning;
using Combat.Status;

namespace Combat.Loading
{
    // Plays each warmed effect once and drops a few ragdolls behind the loading screen, so first-use costs land there.
    // Nothing is killed: no XP, loot, perks or kill events.
    public static class WarmupRehearsal
    {
        // Overlapping bodies, so their contacts run too
        private const int RagdollsPerBody = 3;
        private const float BodySpacing = 0.5f;
        private const float HoldSeconds = 0.3f;
        private const int HoldFrames = 4;
        // In front of the camera, where everything gets drawn
        private const float Distance = 8f;
        private const float EffectSpread = 3f;
        private const float BlastRadius = 3f;
        private const float NavReach = 4f;

        // Already played this session
        private static readonly HashSet<(GameObject, Color, bool)> playedEffects = new HashSet<(GameObject, Color, bool)>();
        private static readonly HashSet<GameObject> playedBodies = new HashSet<GameObject>();

        // Effects and bodies played by the last rehearsal
        public static int LastCount { get; private set; }

#if UNITY_EDITOR
        private const string PrefKey = "FPS0.RehearseWarmup";

        public static bool Enabled
        {
            get => UnityEditor.EditorPrefs.GetBool(PrefKey, true);
            set => UnityEditor.EditorPrefs.SetBool(PrefKey, value);
        }
#else
        public static bool Enabled => true;
#endif

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            playedEffects.Clear();
            playedBodies.Clear();
            LastCount = 0;
        }

        public static IEnumerator Play(WarmupPlan plan)
        {
            LastCount = 0;
            var cam = Camera.main;
            if (!Enabled || cam == null) yield break;

            var effects = new List<GameObject>();
            var bodies = new List<EnemyPoolAdapter>();
            Vector3 ahead = cam.transform.position + cam.transform.forward * Distance;

            plan.EachVfx((prefab, tint, colorize) =>
            {
                if (playedEffects.Add((prefab, tint, colorize))) Try(() => PlayEffect(prefab, tint, colorize, ahead, effects));
            });
            var spawner = UnityEngine.Object.FindFirstObjectByType<EnemySpawner>();
            if (spawner != null)
                plan.EachBody(def =>
                {
                    if (playedBodies.Add(def.Prefab)) Try(() => DropBodies(spawner, def, ahead, bodies));
                });
            if (LastCount == 0) yield break;

            float until = Time.realtimeSinceStartup + HoldSeconds;
            for (int f = 0; f < HoldFrames || Time.realtimeSinceStartup < until; f++) yield return null;

            foreach (var fx in effects) Try(() => VfxPool.Release(fx));
            foreach (var b in bodies) if (b != null) Try(b.Release);
        }

        private static void PlayEffect(GameObject prefab, Color tint, bool colorize, Vector3 ahead, List<GameObject> effects)
        {
            var fx = VfxPool.Spawn(prefab, ahead + UnityEngine.Random.insideUnitSphere * EffectSpread, Quaternion.identity, null, tint, 0f, 1f, colorize);
            if (fx == null) return;
            effects.Add(fx);
            // No enemy to follow; a real use switches it back on
            foreach (var aura in fx.GetComponentsInChildren<StatusAura>(true)) aura.enabled = false;
            LastCount++;
        }

        // Ragdolled in the frame they spawn, so their AI never runs
        private static void DropBodies(EnemySpawner spawner, EnemySpawnDef def, Vector3 ahead, List<EnemyPoolAdapter> bodies)
        {
            // Run rooms aren't built yet behind the loading screen, so there may be no NavMesh
            Vector3 at = NavMesh.SamplePosition(ahead, out var hit, NavReach, NavMesh.AllAreas) ? hit.position : ahead;
            int dropped = 0;
            for (int i = 0; i < RagdollsPerBody; i++)
            {
                var handle = spawner.Spawn(def, at + Vector3.right * (BodySpacing * i));
                if (handle == null) break;
                var adapter = handle.GameObject.GetComponent<EnemyPoolAdapter>();
                if (adapter != null) bodies.Add(adapter);
                var ragdoll = handle.GameObject.GetComponent<EnemyRagdoll>();
                if (ragdoll == null) continue;
                ragdoll.Rehearse();
                dropped++;
            }
            if (dropped > 0) EnemyRagdoll.Blast(at, BlastRadius);
            LastCount++;
        }

        private static void Try(Action a)
        {
            try { a(); }
            catch (Exception e) { Debug.LogException(e); }
        }
    }
}
