using System.Collections;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Combat.AI;

namespace Combat.Runs
{
    // Map runs: loads a map from the run settings' pool into this scene when a run starts, puts the player at one of its starts (picked at random),
    // and unloads it when the run ends. A death respawns at the nearest safe respawn point.
    [RequireComponent(typeof(RunManager))]
    public class RunMaps : MonoBehaviour, IRunSpace
    {
        [Tooltip("Dungeon objects hidden while a map is loaded, such as the test arena.")]
        [SerializeField] private GameObject[] hideDuringMaps = new GameObject[0];

        [Header("Safe respawn")]
        [Tooltip("No living enemy may be this close to a respawn point (m).")]
        [Min(0f)] [SerializeField] private float safeRadius = 20f;
        [Tooltip("Enemies this close to a respawn point are checked for line of sight to it (m).")]
        [Min(0f)] [SerializeField] private float sightRange = 80f;
        [Tooltip("What blocks sight between enemies and respawn points.")]
        [SerializeField] private LayerMask sightBlockers = ~0;

        private const float EyeHeight = 1.6f;
        // Least distance from the player to the reward chest (m)
        private const float RewardGap = 3f;

        private struct SavedLook
        {
            public Material Skybox;
            public AmbientMode Mode;
            public Color Ambient;
            public Color SunColor;
            public float SunIntensity;
        }

        private RunManager run;
        private MapBoss boss;
        private RunMap current;
        // The start picked for this run; also where a death comes back when no respawn point is safe.
        private PlayerStartMarker start;
        private Transform player;
        private Vector3 hubPosition;
        private Quaternion hubRotation;
        private bool ready;
        private bool[] hiddenWasActive;
        private bool lookApplied;
        private SavedLook savedLook;

        public RunMap Current => current;
        public bool Ready => ready;
        public EnemyBrain Boss => boss != null ? boss.Boss : null;

        public bool TryGetBossWaypoint(out Vector3 at)
        {
            at = Vector3.zero;
            return boss != null && boss.TryGetWaypoint(out at);
        }

        private void Awake()
        {
            run = GetComponent<RunManager>();
            if (GetComponent<WaveDirector>() == null) gameObject.AddComponent<WaveDirector>();
            boss = GetComponent<MapBoss>();
            if (boss == null) boss = gameObject.AddComponent<MapBoss>();
        }

        private void OnEnable() => run.Ended += HandleEnded;
        private void OnDisable() => run.Ended -= HandleEnded;

        public IEnumerator Prepare(RunManager r)
        {
            ready = false;
            return Load(r);
        }

        private IEnumerator Load(RunManager r)
        {
            Unload();
            var map = RunLaunch.TakeMap();
            if (map == null && r.Settings != null) map = r.Settings.PickMap();
            if (map == null) { Debug.LogError("[RunMaps] No map with a scene in the run settings' map pool."); yield break; }

            player = PlayerTeleport.FindPlayer();
            if (player != null) { hubPosition = player.position; hubRotation = player.rotation; }

            yield return SceneLoader.LoadMap(map.scenePath, scene => Arrive(map, scene));
            if (current == null) yield break;
            // Sent back to idle while loading
            if (r.Current != RunManager.State.Loading) { Unload(); yield break; }
            ready = true;
        }

        // Runs while the screen is still black.
        private void Arrive(MapSO map, Scene scene)
        {
            if (!scene.IsValid() || !scene.isLoaded) { Debug.LogError($"[RunMaps] Map '{map.Label}' didn't load."); return; }
            var loaded = RunMap.Read(map, scene);
            var picked = loaded.RandomStart();
            if (picked == null)
            {
                Debug.LogError($"[RunMaps] Map '{map.Label}' has no player start; unloading it.");
                SceneLoader.UnloadMap(scene);
                return;
            }
            current = loaded;
            start = picked;
            Hide(true);
            ApplyLook(map.look);
            PlayerTeleport.Feet(player, start.transform.position, start.Facing);
            Debug.Log($"[RunMaps] Loaded {map.Label} at {start.name}: {current.Summary}.");
        }

        private void HandleEnded(RunManager r)
        {
            if (current == null) return;
            Unload();
            if (player != null) PlayerTeleport.To(player, hubPosition, hubRotation);
        }

        private void Unload()
        {
            if (current == null) return;
            RestoreLook();
            Hide(false);
            SceneLoader.UnloadMap(current.Scene);
            current = null;
            start = null;
            ready = false;
        }

        // Hides the Dungeon's own objects while a map is loaded, and shows them again after.
        private void Hide(bool hide)
        {
            if (hideDuringMaps == null) return;
            if (hide) hiddenWasActive = new bool[hideDuringMaps.Length];
            for (int i = 0; i < hideDuringMaps.Length; i++)
            {
                var go = hideDuringMaps[i];
                if (go == null) continue;
                if (hide) { hiddenWasActive[i] = go.activeSelf; go.SetActive(false); }
                else if (hiddenWasActive != null && i < hiddenWasActive.Length) go.SetActive(hiddenWasActive[i]);
            }
            if (!hide) hiddenWasActive = null;
        }

        private void ApplyLook(MapLook look)
        {
            if (look == null || !look.apply) return;
            var sun = RenderSettings.sun;
            savedLook = new SavedLook
            {
                Skybox = RenderSettings.skybox,
                Mode = RenderSettings.ambientMode,
                Ambient = RenderSettings.ambientLight,
                SunColor = sun != null ? sun.color : Color.white,
                SunIntensity = sun != null ? sun.intensity : 1f
            };
            lookApplied = true;
            if (look.skybox != null) RenderSettings.skybox = look.skybox;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = look.ambient;
            if (sun != null) { sun.color = look.sunColor; sun.intensity = look.sunIntensity; }
            DynamicGI.UpdateEnvironment();
        }

        private void RestoreLook()
        {
            if (!lookApplied) return;
            lookApplied = false;
            RenderSettings.skybox = savedLook.Skybox;
            RenderSettings.ambientMode = savedLook.Mode;
            RenderSettings.ambientLight = savedLook.Ambient;
            var sun = RenderSettings.sun;
            if (sun != null) { sun.color = savedLook.SunColor; sun.intensity = savedLook.SunIntensity; }
            DynamicGI.UpdateEnvironment();
        }

        // Inside the boss area once it has sealed; else the nearest safe respawn point to where the player died, or this run's start when none is safe.
        public bool TryGetRespawn(Vector3 from, out Vector3 feet, out Quaternion facing)
        {
            feet = Vector3.zero;
            facing = Quaternion.identity;
            if (current == null) return false;
            if (boss.Fought && boss.TryGetSpotInside(out feet, out facing)) return true;

            MapMarker best = null;
            float bestDistance = float.MaxValue;
            foreach (var p in current.Respawns)
            {
                if (p == null || !p.isActiveAndEnabled) continue;
                float d = (p.transform.position - from).sqrMagnitude;
                if (d >= bestDistance || !IsSafe(p.transform.position)) continue;
                best = p;
                bestDistance = d;
            }
            if (best == null) best = start != null ? start : current.PlayerStart;
            if (best == null) return false;
            feet = best.transform.position;
            facing = best.Facing;
            return true;
        }

        // No living enemy within the safe radius, and none in sight range with a clear line to the point.
        public bool IsSafe(Vector3 point)
        {
            Vector3 eye = point + Vector3.up * EyeHeight;
            float near = safeRadius * safeRadius;
            float far = sightRange * sightRange;
            foreach (var b in EnemyBrain.Active)
            {
                if (b == null || !b.isActiveAndEnabled) continue;
                Vector3 e = b.transform.position;
                float d = (e - point).sqrMagnitude;
                if (d < near) return false;
                if (d <= far && Sees(e + Vector3.up * EyeHeight, eye)) return false;
            }
            return true;
        }

        // A hit on an enemy or the player doesn't block sight.
        private bool Sees(Vector3 from, Vector3 to)
        {
            if (!Physics.Linecast(from, to, out var hit, sightBlockers, QueryTriggerInteraction.Ignore)) return true;
            return hit.collider.GetComponentInParent<EnemyBrain>() != null || hit.collider.GetComponentInParent<PlayerMovement>() != null;
        }

        // At the boss point with the exit on the far side from the player; in front of the player when they aren't in the boss area.
        public bool TryGetRewardSpot(float exitInset, float chestGap, out Transform parent, out Vector3 chest, out Vector3 exit)
        {
            parent = null;
            chest = exit = Vector3.zero;
            if (current == null || player == null) return false;
            Vector3 f = player.forward;
            f.y = 0f;
            if (f.sqrMagnitude < 0.0001f) f = Vector3.forward;
            Vector3 feet = AITargets.FeetOf(player);
            Vector3 at = player.position + f.normalized * RewardGap;
            if (boss.Point != null && boss.Point.Contains(feet))
            {
                Vector3 to = boss.Point.transform.position - feet;
                to.y = 0f;
                // Standing on the point: the spot in front of them will do
                if (to.magnitude >= RewardGap) { at = boss.Point.transform.position; f = to; }
            }
            if (NavMesh.SamplePosition(at, out var hit, 3f, NavMesh.AllAreas)) at = hit.position;

            var holder = new GameObject("Run Rewards");
            SceneManager.MoveGameObjectToScene(holder, current.Scene);
            holder.transform.SetPositionAndRotation(at, Quaternion.LookRotation(f));
            parent = holder.transform;
            chest = new Vector3(0f, 0.05f, 0f);
            exit = new Vector3(0f, 0.05f, chestGap);
            return true;
        }

        public bool SkipToBoss() => boss != null && boss.Skip(player);
    }
}
