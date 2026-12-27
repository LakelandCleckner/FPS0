using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using Combat.Core;
using Combat.Effects;
using Combat.Enemies;
using Combat.Hazards;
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
        // Overlay layers a body shows at once
        private const int OverlaysPerBody = 3;
        // Tracers start beside the camera and fly through the hold
        private const float TracerStart = 3f;
        private const float TracerSide = 1.5f;
        private const float ArcLength = 3f;
        // Shader variant recording: gun models shown beside the view
        private const float ModelDistance = 2f;
        private const float ModelSpread = 0.8f;

        // Already played this session
        private static readonly HashSet<(GameObject, Color, bool)> playedEffects = new HashSet<(GameObject, Color, bool)>();
        private static readonly HashSet<GameObject> playedBodies = new HashSet<GameObject>();
        private static readonly HashSet<StatusSO> playedOverlays = new HashSet<StatusSO>();
        private static readonly HashSet<(DamageTypeSO, RoundSO)> playedTracers = new HashSet<(DamageTypeSO, RoundSO)>();
        private static readonly HashSet<Material> playedArcs = new HashSet<Material>();
        private static readonly HashSet<HazardPoolSpec> playedHazards = new HashSet<HazardPoolSpec>();
        private static bool playedDefaultArc;

        // Effects and bodies played by the last rehearsal
        public static int LastCount { get; private set; }

#if UNITY_EDITOR
        private const string PrefKey = "FPS0.RehearseWarmup";

        public static bool Enabled
        {
            // Always on while recording shader variants, since the rehearsal is what draws them
            get => ShaderVariantRecording.Active || UnityEditor.EditorPrefs.GetBool(PrefKey, true);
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
            playedOverlays.Clear();
            playedTracers.Clear();
            playedArcs.Clear();
            playedHazards.Clear();
            playedDefaultArc = false;
            LastCount = 0;
        }

        public static IEnumerator Play(WarmupPlan plan)
        {
            LastCount = 0;
            var cam = Camera.main;
            if (!Enabled || cam == null) yield break;

            var effects = new List<GameObject>();
            var bodies = new List<EnemyPoolAdapter>();
            var hazards = new List<HazardHandle>();
            var models = new List<GameObject>();
            var overlays = new List<StatusSO>();
            Vector3 ahead = cam.transform.position + cam.transform.forward * Distance;

            plan.EachStatus(s =>
            {
                if (s.overlayMaterial != null && !playedOverlays.Contains(s)) overlays.Add(s);
            });

            plan.EachVfx((prefab, tint, colorize) =>
            {
                if (playedEffects.Add((prefab, tint, colorize))) Try(() => PlayEffect(prefab, tint, colorize, ahead, effects));
            });
            var view = cam.transform;
            plan.EachTracer((type, round) =>
            {
                if (playedTracers.Add((type, round))) Try(() => FireTracer(view, type, round));
            });
            plan.EachArc((material, color) =>
            {
                bool fresh = material != null ? playedArcs.Add(material) : !playedDefaultArc;
                if (material == null) playedDefaultArc = true;
                if (fresh) Try(() => DrawArc(ahead, view, material, color));
            });

            plan.EachHazard((spec, color) =>
            {
                if (playedHazards.Add(spec)) Try(() => ShowHazard(spec, color, ahead, hazards));
            });

            var spawner = UnityEngine.Object.FindFirstObjectByType<EnemySpawner>();
            if (spawner != null)
                plan.EachBody(def =>
                {
                    if (playedBodies.Add(def.Prefab)) Try(() => DropBodies(spawner, def, ahead, bodies, overlays, RagdollsPerBody));
                });
            // Shader variant recording: one body per look too, spread out so each is drawn
            if (spawner != null)
                plan.EachLook(def => Try(() => DropBodies(spawner, def, ahead + Spread(), bodies, overlays, 1)));
            plan.EachWeaponModel(prefab => Try(() => ShowModel(prefab, view, models)));
            if (LastCount == 0) yield break;

            float until = Time.realtimeSinceStartup + HoldSeconds;
            for (int f = 0; f < HoldFrames || Time.realtimeSinceStartup < until; f++) yield return null;

            foreach (var fx in effects) Try(() => VfxPool.Release(fx));
            foreach (var b in bodies) if (b != null) Try(b.Release);
            // Fades out and goes back to its pool on its own
            foreach (var h in hazards) Try(h.Expire);
            foreach (var m in models) if (m != null) UnityEngine.Object.Destroy(m);
        }

        private static Vector3 Spread()
            => new Vector3(UnityEngine.Random.Range(-EffectSpread, EffectSpread), 0f, UnityEngine.Random.Range(-EffectSpread, EffectSpread));

        // A gun model in front of the view, so its materials are drawn once
        private static void ShowModel(GameObject prefab, Transform view, List<GameObject> models)
        {
            Vector3 at = view.position + view.forward * ModelDistance + UnityEngine.Random.insideUnitSphere * ModelSpread;
            models.Add(UnityEngine.Object.Instantiate(prefab, at, view.rotation));
            LastCount++;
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

        // Down the view, long enough to fly through the hold so its body, round and trail are drawn
        private static void FireTracer(Transform view, DamageTypeSO type, RoundSO round)
        {
            Vector3 from = view.position + view.forward * TracerStart + view.right * TracerSide;
            float length = Mathf.Max(Distance, type.tracerSpeed * HoldSeconds);
            TracerVfx.Fire(from, from + view.forward * length, type, false, round);
            LastCount++;
        }

        private static void DrawArc(Vector3 ahead, Transform view, Material material, Color color)
        {
            Vector3 half = view.right * (ArcLength * 0.5f);
            ArcVfx.Draw(ahead - half, ahead + half, color, material);
            LastCount++;
        }

        // Hits nobody: no masks and no tick
        private static void ShowHazard(HazardPoolSpec spec, Color color, Vector3 ahead, List<HazardHandle> hazards)
        {
            var h = HazardPool.Spawn(spec, ahead + UnityEngine.Random.insideUnitSphere * EffectSpread, color, 0, 0, null, null);
            if (!h.Ticking) return;
            hazards.Add(h);
            LastCount++;
        }

        // Ragdolled in the frame they spawn, so their AI never runs
        private static void DropBodies(EnemySpawner spawner, EnemySpawnDef def, Vector3 ahead, List<EnemyPoolAdapter> bodies, List<StatusSO> overlays, int count)
        {
            // Run rooms aren't built yet behind the loading screen, so there may be no NavMesh
            Vector3 at = NavMesh.SamplePosition(ahead, out var hit, NavReach, NavMesh.AllAreas) ? hit.position : ahead;
            int dropped = 0;
            for (int i = 0; i < count; i++)
            {
                var handle = spawner.Spawn(def, at + Vector3.right * (BodySpacing * i));
                if (handle == null) break;
                var adapter = handle.GameObject.GetComponent<EnemyPoolAdapter>();
                if (adapter != null) bodies.Add(adapter);
                var ragdoll = handle.GameObject.GetComponent<EnemyRagdoll>();
                if (ragdoll == null) continue;
                ragdoll.Rehearse();
                dropped++;
                ShowOverlays(handle.GameObject, overlays);
            }
            if (dropped > 0) EnemyRagdoll.Blast(at, BlastRadius);
            LastCount++;
        }

        // Up to 3 status overlays on one body, so each overlay material is drawn once
        private static void ShowOverlays(GameObject body, List<StatusSO> overlays)
        {
            if (overlays.Count == 0) return;
            var overlay = body.GetComponent<StatusOverlay>();
            if (overlay == null) return;
            overlay.ShowEveryLayer = true;
            for (int i = 0; i < OverlaysPerBody && overlays.Count > 0; i++)
            {
                var s = overlays[overlays.Count - 1];
                overlays.RemoveAt(overlays.Count - 1);
                overlay.Add(s);
                playedOverlays.Add(s);
                LastCount++;
            }
        }

        private static void Try(Action a)
        {
            try { a(); }
            catch (Exception e) { Debug.LogException(e); }
        }
    }
}
