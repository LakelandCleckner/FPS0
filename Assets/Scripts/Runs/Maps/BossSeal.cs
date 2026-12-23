using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

namespace Combat.Runs
{
    // The wall that closes a boss area: stops movement, shots and sight both ways until it is removed.
    public class BossSeal : MonoBehaviour
    {
        private const float Thickness = 0.6f;
        // Reaches under uneven ground and past the area's top, so nobody slips under or jumps over
        private const float Below = 4f;
        private const float Above = 6f;

        public static BossSeal Create(Scene scene, BossPointMarker point, Material material)
        {
            var go = new GameObject("Boss Seal");
            SceneManager.MoveGameObjectToScene(go, scene);
            go.transform.SetPositionAndRotation(point.transform.position, point.Facing);

            Vector3 size = point.AreaSize;
            float height = size.y + Below + Above;
            float y = (size.y + Above - Below) * 0.5f;
            float x = (size.x + Thickness) * 0.5f;
            float z = (size.z + Thickness) * 0.5f;
            float across = size.x + Thickness * 2f;
            Wall(go.transform, "Wall Front", new Vector3(0f, y, z), new Vector3(across, height, Thickness), material);
            Wall(go.transform, "Wall Back", new Vector3(0f, y, -z), new Vector3(across, height, Thickness), material);
            Wall(go.transform, "Wall Right", new Vector3(x, y, 0f), new Vector3(Thickness, height, size.z), material);
            Wall(go.transform, "Wall Left", new Vector3(-x, y, 0f), new Vector3(Thickness, height, size.z), material);
            return go.AddComponent<BossSeal>();
        }

        private static void Wall(Transform parent, string name, Vector3 position, Vector3 size, Material material)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = position;
            go.transform.localScale = size;
            var r = go.GetComponent<MeshRenderer>();
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            if (material != null) r.sharedMaterial = material;

            var blocker = go.AddComponent<NavMeshObstacle>();
            blocker.shape = NavMeshObstacleShape.Box;
            blocker.center = Vector3.zero;
            blocker.size = Vector3.one;
            blocker.carveOnlyStationary = false;
            blocker.carving = true;
        }
    }
}
