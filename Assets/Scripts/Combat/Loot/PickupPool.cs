using System.Collections.Generic;
using UnityEngine;
using Combat.Loading;

namespace Combat.Loot
{
    // Pools world pickups per prefab. Free ones wait under an inactive root in the current scene, so a scene unload clears both.
    public static class PickupPool
    {
        private static readonly Dictionary<GameObject, Stack<GameObject>> free = new Dictionary<GameObject, Stack<GameObject>>();
        private static readonly Dictionary<GameObject, GameObject> prefabOf = new Dictionary<GameObject, GameObject>();
        // Prefabs already prewarmed in this scene
        private static readonly HashSet<GameObject> warmed = new HashSet<GameObject>();
        private static readonly Dictionary<GameObject, PoolStat> stats = new Dictionary<GameObject, PoolStat>();
        private static Transform root;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            free.Clear();
            prefabOf.Clear();
            warmed.Clear();
            stats.Clear();
            root = null;
        }

        // Pickups waiting in every pool
        public static int FreeCount
        {
            get
            {
                int n = 0;
                foreach (var s in free.Values) n += s.Count;
                return n;
            }
        }

        // A pooled instance placed and active; Awake runs on its first use
        public static T Get<T>(T prefab, Vector3 position, Quaternion rotation) where T : Component
        {
            if (prefab == null) return null;
            EnsureRoot();
            var stack = StackFor(prefab.gameObject);
            GameObject go = null;
            while (stack.Count > 0 && go == null) go = stack.Pop();
            bool created = go == null;
            if (created) go = Create(prefab.gameObject);
            StatFor(prefab.gameObject).Out(created);

            go.transform.SetPositionAndRotation(position, rotation);
            go.transform.SetParent(null, true);
            return go.GetComponent<T>();
        }

        // Back to its pool; destroyed when the pool didn't make it
        public static void Release(Component c)
        {
            if (c == null) return;
            var go = c.gameObject;
            if (!prefabOf.TryGetValue(go, out var prefab)) { Object.Destroy(go); return; }
            EnsureRoot();
            go.transform.SetParent(root, false);
            StackFor(prefab).Push(go);
            StatFor(prefab).In();
        }

        // Tops this prefab's free instances up to count, once per scene, so later calls never create mid-fight
        public static void Prewarm(Component prefab, int count)
        {
            if (prefab == null || count <= 0) return;
            EnsureRoot();
            if (!warmed.Add(prefab.gameObject)) return;
            var stack = StackFor(prefab.gameObject);
            while (stack.Count < count) stack.Push(Create(prefab.gameObject));
        }

        // Free instances of one prefab, and one more of them, for the loading screen's warm-up
        public static int FreeOf(Component prefab)
        {
            EnsureRoot();
            return StackFor(prefab.gameObject).Count;
        }

        public static void AddFree(Component prefab)
        {
            EnsureRoot();
            StackFor(prefab.gameObject).Push(Create(prefab.gameObject));
        }

        // Made under the inactive root, so nothing runs until it is taken out
        private static GameObject Create(GameObject prefab)
        {
            var go = Object.Instantiate(prefab, root);
            prefabOf[go] = prefab;
            StatFor(prefab).Made();
            return go;
        }

        // Lives as long as this scene's root
        private static PoolStat StatFor(GameObject prefab)
        {
            if (!stats.TryGetValue(prefab, out var s)) stats[prefab] = s = PoolStats.Add("Pickups", prefab.name, root);
            return s;
        }

        private static Stack<GameObject> StackFor(GameObject prefab)
        {
            if (!free.TryGetValue(prefab, out var stack)) free[prefab] = stack = new Stack<GameObject>();
            return stack;
        }

        // A scene unload destroys the root with its pickups; start clean in the new scene
        private static void EnsureRoot()
        {
            if (root != null) return;
            free.Clear();
            prefabOf.Clear();
            warmed.Clear();
            stats.Clear();
            var go = new GameObject("[PickupPool]");
            go.SetActive(false);
            root = go.transform;
        }
    }
}
