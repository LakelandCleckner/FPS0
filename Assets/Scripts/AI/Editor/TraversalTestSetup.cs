using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Combat.Testing;

namespace Combat.AI.EditorTools
{
    // One-off: builds a traversal test course far off in the open scene (use a scene where enemies already work,
    // such as EncounterTest). Drop platforms 2, 4 and 8 m tall with one-way drop links and an enemy on each top;
    // two-way walls 4, 6 and 8 m tall to the west with three enemies on each (4 and 8 m climb down, 6 m drops);
    // climb blocks 1.5 and 2.5 m tall with up-links in front and a ramp behind for the player, enemies below them.
    // Those are zombies: they chase into melee, so they take the links by themselves.
    // Shooter walls 2.5, 4 and 6 m tall to the east with a rifleman and a pistoler on each. Shooters stop and shoot from
    // where they stand, so TraversalTestCourse keeps sending them to the other end of their wall (4 m climbs down, the rest drop).
    // Moves the Player-tagged object onto the course. Don't save the scene; delete this file, TraversalTestCourse.cs and the course after.
    public static class TraversalTestSetup
    {
        private const string Zombie = "Assets/Prefabs/Enemies/EnemyRoot_ZombieAlien_Base.prefab";
        private const string Rifleman = "Assets/Prefabs/Enemies/EnemyRoot_Rifleman_Base.prefab";
        private const string Pistoler = "Assets/Prefabs/Enemies/EnemyRoot_Pistoler_Base.prefab";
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
            // Without it the NavMesh, and every enemy on it, floats a little above the floor
            surface.buildHeightMesh = true;
            var course = root.AddComponent<TraversalTestCourse>();

            Box(root, "Ground", new Vector3(0f, -0.5f, 0f), new Vector3(110f, 1f, 70f), Quaternion.identity);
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

            // Two-way walls: west of the start, front face east toward it, ramp down the back for the player
            float[] wallHeights = { 4f, 6f, 8f };
            for (int i = 0; i < wallHeights.Length; i++)
            {
                float h = wallHeights[i], z = (i - 1) * 16f, front = -25f + Size / 2f, back = -25f - Size / 2f;
                bool climbDown = h != 6f;
                Box(root, $"Wall {h} m", new Vector3(-25f, h / 2f, z), new Vector3(Size, h, Size), Quaternion.identity);
                float run = h * 2.5f;
                float len = Mathf.Sqrt(h * h + run * run), angle = Mathf.Atan2(h, run) * Mathf.Rad2Deg;
                Box(root, $"Wall Ramp {h} m", new Vector3(back - run / 2f, h / 2f - 0.2f, z), new Vector3(len, 0.4f, 3f), Quaternion.Euler(0f, 0f, angle));
                var link = Link(root, $"Two-way Link {h} m", new Vector3(front + LinkOut, 0f, z), new Vector3(front - LinkIn, h, z));
                link.gameObject.AddComponent<TraversalLink>()
                    .Set(TraversalDirection.Both, climbDown ? GoingDownMove.ClimbDown : GoingDownMove.Drop);
                // Three, to see them share the link
                for (int j = -1; j <= 1; j++)
                    enemies.Add(Enemy(enemyRoot, Zombie, new Vector3(front - 1.5f, h, z + j * 1.4f), 90f));
            }

            // Shooter walls: east of the start, front face west toward it, ramp down the back for the player.
            // Within pistol range of the start (22 m), except the low one, where they only walk and climb
            var shooters = new System.Collections.Generic.List<(GameObject enemy, Vector3 top, Vector3 bottom, bool startsOnTop)>();
            float[] shooterHeights = { 4f, 6f, 2.5f }, shooterZ = { 2f, -8f, -18f };
            for (int i = 0; i < shooterHeights.Length; i++)
            {
                float h = shooterHeights[i], z = shooterZ[i], front = 22f - Size / 2f, back = 22f + Size / 2f;
                Box(root, $"Shooter Wall {h} m", new Vector3(22f, h / 2f, z), new Vector3(Size, h, Size), Quaternion.identity);
                float run = h * 2.5f;
                float len = Mathf.Sqrt(h * h + run * run), angle = Mathf.Atan2(h, run) * Mathf.Rad2Deg;
                Box(root, $"Shooter Ramp {h} m", new Vector3(back + run / 2f, h / 2f - 0.2f, z), new Vector3(len, 0.4f, 3f), Quaternion.Euler(0f, 0f, -angle));
                var link = Link(root, $"Shooter Link {h} m", new Vector3(front - LinkOut, 0f, z), new Vector3(front + LinkIn, h, z));
                link.gameObject.AddComponent<TraversalLink>()
                    .Set(TraversalDirection.Both, h == 4f ? GoingDownMove.ClimbDown : GoingDownMove.Drop);
                Vector3 top = new Vector3(22f, h, z), bottom = new Vector3(front - 4f, 0f, z);
                var rifleman = Enemy(enemyRoot, Rifleman, top, 270f);
                var pistoler = Enemy(enemyRoot, Pistoler, bottom, 270f);
                enemies.Add(rifleman);
                enemies.Add(pistoler);
                shooters.Add((rifleman, top, bottom, true));
                shooters.Add((pistoler, top, bottom, false));
            }

            var so = new SerializedObject(course);
            so.FindProperty("surface").objectReferenceValue = surface;
            var list = so.FindProperty("enemies");
            list.arraySize = enemies.Count;
            for (int i = 0; i < enemies.Count; i++) list.GetArrayElementAtIndex(i).objectReferenceValue = enemies[i];
            var shooterList = so.FindProperty("shooters");
            shooterList.arraySize = shooters.Count;
            for (int i = 0; i < shooters.Count; i++)
            {
                var entry = shooterList.GetArrayElementAtIndex(i);
                entry.FindPropertyRelative("enemy").objectReferenceValue = shooters[i].enemy;
                entry.FindPropertyRelative("top").vector3Value = shooters[i].top;
                entry.FindPropertyRelative("bottom").vector3Value = shooters[i].bottom;
                entry.FindPropertyRelative("onTop").boolValue = shooters[i].startsOnTop;
            }
            so.FindProperty("zoneSize").floatValue = Size;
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

        private static NavMeshLink Link(GameObject root, string name, Vector3 start, Vector3 end)
        {
            var go = new GameObject(name);
            go.transform.SetParent(root.transform, false);
            var link = go.AddComponent<NavMeshLink>();
            link.startPoint = start;
            link.endPoint = end;
            link.width = 2f;
            link.bidirectional = false;
            return link;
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
