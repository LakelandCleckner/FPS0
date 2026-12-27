using System.Collections.Generic;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Profiling;
using Combat.Loading;

namespace Combat.Effects
{
    // Pooled spawner for one-shot and looping VFX prefabs. Instances are pooled per prefab and tint, so each is tinted once.
    public static class VfxPool
    {
        private static readonly Dictionary<(GameObject, Color, bool), Stack<VfxInstance>> free = new Dictionary<(GameObject, Color, bool), Stack<VfxInstance>>();
        private static readonly List<VfxInstance> timed = new List<VfxInstance>(32);
        private static readonly List<VfxInstance> pending = new List<VfxInstance>(8);
        // Counts per prefab and tint, for the pool readout and the mid-fight create warning
        private static readonly Dictionary<(GameObject, Color, bool), PoolStat> stats = new Dictionary<(GameObject, Color, bool), PoolStat>();
        private static Transform root;

        private static readonly ProfilerMarker CreateMarker = new ProfilerMarker("Combat.VfxPool.Create");

        // True while play mode or the app is shutting down; pooled objects may already be destroyed
        public static bool Quitting { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            free.Clear();
            timed.Clear();
            pending.Clear();
            stats.Clear();
            root = null;
            Quitting = false;
            Application.quitting -= OnQuitting;
            Application.quitting += OnQuitting;
            GameSettings.ParticleAmount.Changed -= ShowParticleAmount;
            GameSettings.ParticleAmount.Changed += ShowParticleAmount;
        }

        private static void OnQuitting() => Quitting = true;

        // Effects already playing, like shield shells; the free ones catch up when they are next used
        private static void ShowParticleAmount()
        {
            if (!Application.isPlaying) return;
            foreach (var inst in Object.FindObjectsByType<VfxInstance>(FindObjectsSortMode.None)) inst.ShowParticleAmount();
        }

        // lifetime 0 = stays until Release. tint alpha 0 = leave the prefab's colours. colorize = also tint white parts.
        public static GameObject Spawn(GameObject prefab, Vector3 position, Quaternion rotation, Transform parent,
                                       Color tint, float lifetime, float scale = 1f, bool colorize = false)
        {
            if (prefab == null || Quitting) return null;
            EnsureRoot();

            if (tint.a <= 0f) { tint = Color.clear; colorize = false; }
            VfxInstance inst = null;
            if (free.TryGetValue((prefab, tint, colorize), out var stack))
                while (stack.Count > 0 && inst == null) inst = stack.Pop();

            bool created = inst == null;
            if (created) inst = Create(prefab, tint, colorize);
            inst.InUse = true;
            inst.Stat.Out(created);
            if (created) WarnMidFight(inst);

            var t = inst.transform;
            t.SetParent(parent != null ? parent : root, false);
            t.SetPositionAndRotation(position, rotation);
            t.localScale = inst.BaseScale * scale;

            inst.gameObject.SetActive(true);
            inst.Restart(lifetime > 0f ? FlashAmount.OfBlast : 1f);

            inst.ReleaseAt = lifetime > 0f ? Time.time + lifetime : 0f;
            if (lifetime > 0f && !inst.Timed) { inst.Timed = true; timed.Add(inst); }
            return inst.gameObject;
        }

        // Tops this prefab and tint's free instances up to count, so a first burst doesn't instantiate mid-fight.
        public static void Prewarm(GameObject prefab, Color tint, int count, bool colorize = false)
        {
            if (prefab == null || Quitting || count <= 0) return;
            EnsureRoot();

            if (tint.a <= 0f) { tint = Color.clear; colorize = false; }
            var key = (prefab, tint, colorize);
            if (!free.TryGetValue(key, out var stack)) free[key] = stack = new Stack<VfxInstance>();
            while (stack.Count < count)
            {
                var inst = Create(prefab, tint, colorize);
                inst.gameObject.SetActive(false);
                stack.Push(inst);
            }
        }

        // Free instances of this prefab and tint
        public static int FreeCount(GameObject prefab, Color tint, bool colorize = false)
        {
            if (tint.a <= 0f) { tint = Color.clear; colorize = false; }
            return free.TryGetValue((prefab, tint, colorize), out var stack) ? stack.Count : 0;
        }

        // Readout group for this prefab and tint (Shields, Blasts); Effects until set
        public static void SetGroup(GameObject prefab, Color tint, bool colorize, string group)
        {
            if (tint.a <= 0f) { tint = Color.clear; colorize = false; }
            StatFor(prefab, tint, colorize).Group = group;
        }

        private static PoolStat StatFor(GameObject prefab, Color tint, bool colorize)
        {
            var key = (prefab, tint, colorize);
            if (stats.TryGetValue(key, out var s)) return s;
            string name = prefab.name + (tint.a > 0f ? " #" + ColorUtility.ToHtmlStringRGB(tint) : "") + (colorize ? " colorized" : "");
            return stats[key] = PoolStats.Add("Effects", name);
        }

        // Names the effect and tint whose free stack ran dry, with how many of that pool are out
        [System.Diagnostics.Conditional("UNITY_EDITOR"), System.Diagnostics.Conditional("DEVELOPMENT_BUILD")]
        private static void WarnMidFight(VfxInstance inst)
        {
            var s = inst.Stat;
            Debug.LogWarning("[VfxPool] Created " + s.Name + " mid-fight: " + s.InUse + " in use of " + s.Total + " made, " + timed.Count + " timed overall");
        }

        // A new tinted instance under the pool root, shadows off
        private static VfxInstance Create(GameObject prefab, Color tint, bool colorize)
        {
            using var _ = CreateMarker.Auto();
            // Prefab name as a child sample, so a capture shows which effect grew its pool
            Profiler.BeginSample(prefab.name);
            var inst = CreateInstance(prefab, tint, colorize);
            Profiler.EndSample();
            return inst;
        }

        private static VfxInstance CreateInstance(GameObject prefab, Color tint, bool colorize)
        {
            var go = Object.Instantiate(prefab, root);
            var inst = go.AddComponent<VfxInstance>();
            inst.Prefab = prefab;
            inst.Tint = tint;
            inst.Colorize = colorize;
            inst.Stat = StatFor(prefab, tint, colorize);
            inst.Stat.Made();
            inst.BaseScale = prefab.transform.localScale;
            if (tint.a > 0f) VfxTint.Apply(go, tint, colorize);
            // Prefabs set to destroy or disable themselves when done would drain the pool or come back with parts missing
            foreach (var ps in go.GetComponentsInChildren<ParticleSystem>(true))
            {
                var main = ps.main;
                if (main.stopAction == ParticleSystemStopAction.Destroy || main.stopAction == ParticleSystemStopAction.Disable)
                    main.stopAction = ParticleSystemStopAction.None;
            }
            // Effects never need shadows
            foreach (var r in go.GetComponentsInChildren<Renderer>(true))
            {
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                r.receiveShadows = false;
            }
            return inst;
        }

        // Returns an instance to its pool. Safe on null and on objects the pool didn't spawn.
        public static void Release(GameObject go)
        {
            if (go == null) return;
            var inst = go.GetComponent<VfxInstance>();
            if (inst == null) { Object.Destroy(go); return; }
            ReleaseInstance(inst);
        }

        // Release on the next frame. Use while the parent is being deactivated.
        public static void ReleaseLater(GameObject go)
        {
            if (go == null) return;
            var inst = go.GetComponent<VfxInstance>();
            if (inst != null && !pending.Contains(inst)) pending.Add(inst);
        }

        private static void ReleaseInstance(VfxInstance inst)
        {
            // Already free = inactive under the pool root; a hidden instance still parented elsewhere is released
            if (inst == null || !inst.gameObject.activeSelf && inst.transform.parent == root) return;
            if (inst.InUse) { inst.InUse = false; inst.Stat.In(); }
            inst.gameObject.SetActive(false);
            inst.transform.SetParent(root, false);
            var key = (inst.Prefab, inst.Tint, inst.Colorize);
            if (!free.TryGetValue(key, out var stack)) free[key] = stack = new Stack<VfxInstance>();
            stack.Push(inst);
        }

        internal static void Tick()
        {
            for (int i = 0; i < pending.Count; i++) ReleaseInstance(pending[i]);
            pending.Clear();

            float now = Time.time;
            for (int i = timed.Count - 1; i >= 0; i--)
            {
                var inst = timed[i];
                if (inst == null) { timed.RemoveAt(i); continue; }
                if (inst.ReleaseAt <= 0f || now < inst.ReleaseAt) continue;
                inst.Timed = false;
                timed[i] = timed[timed.Count - 1];
                timed.RemoveAt(timed.Count - 1);
                ReleaseInstance(inst);
            }
        }

        private static void EnsureRoot()
        {
            if (root != null) return;
            var go = new GameObject("[VfxPool]");
            Object.DontDestroyOnLoad(go);
            go.AddComponent<VfxPoolRunner>();
            root = go.transform;
        }
    }
}
