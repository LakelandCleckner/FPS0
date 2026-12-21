using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Combat.Testing;

namespace Combat.AI.EditorTools
{
    // One-off: builds a traversal test course far off in the open scene (use a scene where enemies already work,
    // such as EncounterTest). Drop platforms 2, 4 and 8 m tall with one-way drop links and an enemy on each top;
    // climb blocks 1.5 and 2.5 m tall with up-links in front and a ramp behind for the player, enemies below them.
    // Zombies only: they chase into melee, so they have to take the links (riflemen just shoot from where they stand).
    // Moves the Player-tagged object onto the course. Don't save the scene; delete this file, TraversalTestCourse.cs and the course after.
    public static class TraversalTestSetup
    {
        private const string Zombie = "Assets/Prefabs/Enemies/EnemyRoot_ZombieAlien_Base.prefab";
        private static readonly Vector3 Origin = new Vector3(1000f, 0f, 1000f);
        private const float Size = 6f;
        // Link ends must sit on the baked NavMesh, which stops about an agent radius short of edges and walls
        private const float LinkIn = 2f, LinkOut = 2.5f;

        [MenuItem("FPS0/Enemies/Build Traversal Test Course", priority = 601)]
        public static void Run()
        {
            foreach (var n in new[] { "Traversal Test Course", "Traversal Test Enemies" })
            {
                var old = GameObject.Find(n);
                if (old != null) Undo.DestroyObjectImmediate(old);
            }

            var root = new GameObject("Traversal Test Course");
            Undo.RegisterCreatedObjectUndo(root, "Build Traversal Test Course");
            root.transform.position = Origin;
            var surface = root.AddComponent<NavMeshSurface>();
            surface.collectObjects = CollectObjects.Children;
            surface.useGeometry = UnityEngine.AI.NavMeshCollectGeometry.PhysicsColliders;
            var course = root.AddComponent<TraversalTestCourse>();

            Box(root, "Ground", new Vector3(0f, -0.5f, 0f), new Vector3(70f, 1f, 70f), Quaternion.identity);
            var enemies = new System.Collections.Generic.List<GameObject>();
            // Enemies sit outside the course so the bake never picks up their colliders
            var enemyRoot = new GameObject("Traversal Test Enemies");
            Undo.RegisterCreatedObjectUndo(enemyRoot, "Build Traversal Test Course");
            enemyRoot.transform.position = Origin;

            // Drops: platforms north of the start, front edge facing south
            float[] dropHeights = { 2f, 4f, 8f };
            for (int i = 0; i < dropHeights.Length; i++)
            {
                float h = dropHeights[i], x = (i - 1) * 14f, front = 10f - Size / 2f;
                Box(root, $"Drop {h} m", new Vector3(x, h / 2f, 10f), new Vector3(Size, h, Size), Quaternion.identity);
                Link(root, $"Drop Link {h} m", new Vector3(x, h, front + LinkIn), new Vector3(x, 0f, front - LinkOut));
                enemies.Add(Enemy(enemyRoot, Zombie, new Vector3(x, h, front + 1.5f), 180f)); // near the edge so it can see down
            }

            // Climbs: blocks south of the start, front face north toward it, ramp down the back for the player
            float[] climbHeights = { 1.5f, 2.5f };
            for (int i = 0; i < climbHeights.Length; i++)
            {
                float h = climbHeights[i], x = i == 0 ? -10f : 10f, front = -10f + Size / 2f, back = -10f - Size / 2f;
                Box(root, $"Climb {h} m", new Vector3(x, h / 2f, -10f), new Vector3(Size, h, Size), Quaternion.identity);
                const float run = 10f;
                float len = Mathf.Sqrt(h * h + run * run), angle = Mathf.Atan2(h, run) * Mathf.Rad2Deg;
                Box(root, $"Ramp {h} m", new Vector3(x, h / 2f - 0.2f, back - run / 2f), new Vector3(3f, 0.4f, len), Quaternion.Euler(-angle, 0f, 0f));
                Link(root, $"Climb Link {h} m", new Vector3(x, 0f, front + LinkOut), new Vector3(x, h, front - LinkIn));
                enemies.Add(Enemy(enemyRoot, Zombie, new Vector3(x, 0f, 2f), 180f));
            }

            var so = new SerializedObject(course);
            so.FindProperty("surface").objectReferenceValue = surface;
            var list = so.FindProperty("enemies");
            list.arraySize = enemies.Count;
            for (int i = 0; i < enemies.Count; i++) list.GetArrayElementAtIndex(i).objectReferenceValue = enemies[i];
            so.ApplyModifiedPropertiesWithoutUndo();
            surface.BuildNavMesh();

            var player = GameObject.FindWithTag("Player");
            if (player != null)
            {
                Undo.RecordObject(player.transform, "Move player to course");
                player.transform.SetPositionAndRotation(Origin + new Vector3(0f, 0.1f, 0f), Quaternion.identity);
            }
            else Debug.LogWarning("[TraversalTestSetup] No Player-tagged object: put your player at the course centre.");

            EditorSceneManager.MarkSceneDirty(root.scene);
            Selection.activeGameObject = root;
            if (SceneView.lastActiveSceneView != null) SceneView.lastActiveSceneView.Frame(new Bounds(Origin, Vector3.one * 40f), false);
            Debug.Log("[TraversalTestSetup] Course built at " + Origin + ". Press Play. Don't save the scene.");
        }

        private static void Box(GameObject root, string name, Vector3 local, Vector3 scale, Quaternion rot)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(root.transform, false);
            go.transform.localPosition = local;
            go.transform.localRotation = rot;
            go.transform.localScale = scale;
        }

        private static void Link(GameObject root, string name, Vector3 start, Vector3 end)
        {
            var go = new GameObject(name);
            go.transform.SetParent(root.transform, false);
            var link = go.AddComponent<NavMeshLink>();
            link.startPoint = start;
            link.endPoint = end;
            link.width = 2f;
            link.bidirectional = false;
        }

        private static GameObject Enemy(GameObject root, string path, Vector3 local, float yaw)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (prefab == null) { Debug.LogError("[TraversalTestSetup] No prefab at " + path); return null; }
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, root.transform);
            go.transform.localPosition = local;
            go.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
            go.SetActive(false); // woken on play once the NavMesh is baked
            return go;
        }
    }
}
