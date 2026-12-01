using Unity.AI.Navigation;
using UnityEngine;

namespace Combat.Encounters
{
    // A generated room: remembers how it was made and rebuilds the NavMesh on start (from colliders) so its walls and cover count.
    // Runs before other Starts so scene rooms have a NavMesh before the spawner prewarms.
    [DefaultExecutionOrder(-100)]
    public class EncounterRoom : MonoBehaviour
    {
        public EncounterRoomSettingsSO settings;
        public int seed;
        // Inner size, set by the generator
        public float width;
        public float depth;

        private static int builtFrame = -1;

        private void Start() => RebuildNavMesh(gameObject);

        // Rebuild the scene-wide NavMesh surfaces; with none, the room builds its own, so each room has one
        public static void RebuildNavMesh(GameObject room)
        {
            var shared = NavMeshSurface.activeSurfaces.FindAll(s => s != null && s.collectObjects != CollectObjects.Children);
            if (shared.Count == 0)
            {
                var own = room.GetComponent<NavMeshSurface>();
                if (own == null)
                {
                    own = room.AddComponent<NavMeshSurface>();
                    own.collectObjects = CollectObjects.Children;
                }
                Build(own);
                return;
            }

            // Several rooms starting together share one rebuild
            if (builtFrame == Time.frameCount) return;
            builtFrame = Time.frameCount;
            foreach (var s in shared) Build(s);
        }

        // From colliders (no mesh read access needed, matches what blocks movement), never the player
        private static void Build(NavMeshSurface s)
        {
            s.useGeometry = UnityEngine.AI.NavMeshCollectGeometry.PhysicsColliders;
            int player = LayerMask.NameToLayer("Player");
            if (player >= 0) s.layerMask &= ~(1 << player);
            s.BuildNavMesh();
        }
    }
}
