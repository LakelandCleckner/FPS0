using System.Collections.Generic;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using Combat.AI;

namespace Combat.Runs.EditorTools
{
    // The Map Lab's Boss section: which boss point test runs use, a check of every boss area, and fights at any point while playing.
    [System.Serializable]
    public class BossPointView
    {
        // Rays go down this far inside the wall (m), this far apart
        private const float RimInset = 1f;
        private const float RimStep = 2f;
        // Ground this close under the wall's top may be enough to get over it (m)
        private const float JumpRoom = 3f;
        private const float RayRoom = 60f;
        private const float NavMeshReach = 1.5f;
        // Fewer open respawn spots than this gets a warning, out of 25
        private const int FewSpots = 4;

        // Empty = random, as in a normal run
        [SerializeField] private string testPoint = "";
        [SerializeField] private bool showWalls;

        [System.NonSerialized] private List<BossPointMarker> points;
        [System.NonSerialized] private int sceneHandle;
        [System.NonSerialized] private Dictionary<BossPointMarker, List<string>> results;

        public bool ShowWalls => showWalls;

        // Reads the points again next time and keeps the check results.
        public void Reread() => points = null;

        // Drops everything read from the scene.
        public void Forget()
        {
            points = null;
            results = null;
        }

        public void Draw(MapSO map, Scene scene)
        {
            Apply(map);
            if (!scene.IsValid()) { EditorGUILayout.HelpBox("Open the map's scene, or start a run on it, to see its boss points.", MessageType.None); return; }
            Read(map, scene);
            if (points.Count == 0) { EditorGUILayout.HelpBox("No boss point.", MessageType.Warning); return; }

            Picker();
            var boss = Running(map);
            if (boss != null) EditorGUILayout.LabelField("This run", State(boss));

            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Check every area"))
                {
                    CheckAll(scene);
                    // The rows below change height
                    GUIUtility.ExitGUI();
                }
                bool walls = GUILayout.Toggle(showWalls, "Show walls in the Scene view", GUILayout.Width(190));
                if (walls != showWalls) { showWalls = walls; SceneView.RepaintAll(); }
            }
            foreach (var p in points) Row(p, boss);
            if (boss != null) GUILayout.Label("Fight fills the bar, moves the boss there and puts you inside. It also works during a fight.", EditorStyles.miniLabel);
        }

        // Hands the picked point to the running map; called a few times a second too, so it holds with the section closed.
        public void Apply(MapSO map)
        {
            var boss = Running(map);
            if (boss != null) boss.TestPoint = testPoint;
        }

        // The boss of the run going on this map, else null.
        private static MapBoss Running(MapSO map)
        {
            var run = Application.isPlaying ? RunManager.Active : null;
            if (run == null || !run.InRun || !(run.Space is RunMaps maps) || maps.Current == null || maps.Current.Map != map) return null;
            return run.GetComponent<MapBoss>();
        }

        private void Read(MapSO map, Scene scene)
        {
            if (points != null && sceneHandle == scene.handle && !points.Exists(p => p == null)) return;
            if (sceneHandle != scene.handle) results = null;
            sceneHandle = scene.handle;
            points = RunMap.Read(map, scene, includeInactive: true).BossPoints;
            points.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
        }

        private void Picker()
        {
            var labels = new List<string> { "Random" };
            int at = 0;
            foreach (var p in points)
            {
                if (p.name == testPoint) at = labels.Count;
                labels.Add(p.name);
            }
            int picked = EditorGUILayout.Popup(new GUIContent("Boss point in runs", "Used by every run on this map while the Map Lab is open."), at, labels.ToArray());
            if (picked != at)
            {
                testPoint = picked == 0 ? "" : points[picked - 1].name;
                GUIUtility.ExitGUI();
            }
            if (testPoint != "") EditorGUILayout.HelpBox("Every run on this map uses this point while the Map Lab is open. Set it back to Random when done.", MessageType.Info);
        }

        private static string State(MapBoss boss)
        {
            if (boss.Point == null || boss.Boss == null) return "no boss yet";
            return (boss.Fought ? "fighting at " : "waiting at ") + boss.Point.name;
        }

        private void Row(BossPointMarker p, MapBoss boss)
        {
            List<string> problems = null;
            bool isChecked = results != null && results.TryGetValue(p, out problems);
            using (new EditorGUILayout.HorizontalScope())
            {
                string result = !isChecked ? "not checked" : problems.Count == 0 ? "no problems" : problems.Count == 1 ? "1 problem" : problems.Count + " problems";
                GUILayout.Label(new GUIContent(p.name, p.name), GUILayout.MinWidth(60));
                GUILayout.FlexibleSpace();
                GUILayout.Label($"{p.AreaSize.x:0} x {p.AreaSize.z:0} m, {result}", EditorStyles.miniLabel);
                if (GUILayout.Button("Show", GUILayout.Width(50))) Focus(p.gameObject);
                using (new EditorGUI.DisabledScope(boss == null || !p.isActiveAndEnabled))
                    if (GUILayout.Button("Fight", GUILayout.Width(50)) && !boss.FightAt(p)) Debug.LogWarning($"[Map Lab] Couldn't start the fight at {p.name}.", p);
            }
            if (!isChecked) return;
            foreach (var text in problems) EditorGUILayout.HelpBox(text, MessageType.Warning);
        }

        private static void Focus(GameObject go)
        {
            Selection.activeGameObject = go;
            EditorGUIUtility.PingObject(go);
            if (SceneView.lastActiveSceneView != null) SceneView.lastActiveSceneView.FrameSelected();
        }

        // The walls as they will stand, taller than the area itself.
        public void DrawScene()
        {
            if (points == null || Event.current.type != EventType.Repaint) return;
            var oldMatrix = Handles.matrix;
            var oldColor = Handles.color;
            foreach (var p in points)
            {
                if (p == null) continue;
                bool bad = results != null && results.TryGetValue(p, out var problems) && problems.Count > 0;
                Handles.color = bad ? new Color(1f, 0.25f, 0.2f) : new Color(1f, 0.6f, 0.2f);
                Handles.matrix = Matrix4x4.TRS(p.transform.position, p.Facing, Vector3.one);
                float height = p.AreaSize.y + BossSeal.Below + BossSeal.Above;
                Handles.DrawWireCube(Vector3.up * (height * 0.5f - BossSeal.Below), new Vector3(p.AreaSize.x, height, p.AreaSize.z));
                Handles.Label(Vector3.up * (p.AreaSize.y + BossSeal.Above), p.name);
            }
            Handles.matrix = oldMatrix;
            Handles.color = oldColor;
        }

        // ---- checks ----

        private void CheckAll(Scene scene)
        {
            results = new Dictionary<BossPointMarker, List<string>>();
            foreach (var p in points) results[p] = Check(p, scene);
            SceneView.RepaintAll();
        }

        // What could go wrong in a fight at this point; empty when nothing was found. Needs the scene's NavMesh and colliders.
        public static List<string> Check(BossPointMarker p, Scene scene)
        {
            var problems = new List<string>();
            if (!NavMesh.SamplePosition(p.transform.position, out var hit, NavMeshReach, NavMesh.AllAreas))
            {
                problems.Add($"The point is not on the NavMesh (nothing within {NavMeshReach} m), so the boss can't move.");
                return problems;
            }

            var spots = new List<Vector3>();
            MapBoss.OpenSpots(p, hit.position, spots);
            if (spots.Count == 0) problems.Add("Nowhere inside to come back after a death.");
            else if (spots.Count < FewSpots) problems.Add($"Only {spots.Count} open spots inside to come back after a death.");

            CheckRim(p, problems);
            int links = LinksOut(p, scene);
            if (links > 0) problems.Add($"{links} enemy links lead out through the wall, so enemies may climb out.");
            return problems;
        }

        // Looks for ground near the wall that is high enough to get over it, or low enough to get under it.
        private static void CheckRim(BossPointMarker p, List<string> problems)
        {
            int mask = LayerMask.GetMask("Default", "Ground");
            float baseY = p.transform.position.y;
            float top = baseY + p.AreaSize.y + BossSeal.Above;
            float bottom = baseY - BossSeal.Below;
            int over = 0, under = 0;
            foreach (var local in Rim(p.AreaSize * 0.5f - new Vector3(RimInset, 0f, RimInset)))
            {
                Vector3 from = p.transform.position + p.Facing * local;
                from.y = top + RayRoom;
                if (!Physics.Raycast(from, Vector3.down, out var hit, RayRoom * 2f + top - bottom, mask, QueryTriggerInteraction.Ignore)) continue;
                if (hit.point.y > top - JumpRoom) over++;
                else if (hit.point.y < bottom) under++;
            }
            if (over > 0) problems.Add($"{over} places by the wall are within {JumpRoom:0} m of its top or above it, so you may get over if you can climb there.");
            if (under > 0) problems.Add($"{under} places by the wall are below its bottom edge, so there may be a gap under it.");
        }

        private static IEnumerable<Vector3> Rim(Vector3 half)
        {
            for (float x = -half.x; x <= half.x; x += RimStep)
            {
                yield return new Vector3(x, 0f, -half.z);
                yield return new Vector3(x, 0f, half.z);
            }
            for (float z = -half.z; z <= half.z; z += RimStep)
            {
                yield return new Vector3(-half.x, 0f, z);
                yield return new Vector3(half.x, 0f, z);
            }
        }

        // Climb and drop links that lead from inside the walls to outside them.
        private static int LinksOut(BossPointMarker p, Scene scene)
        {
            int n = 0;
            foreach (var root in scene.GetRootGameObjects())
                foreach (var traversal in root.GetComponentsInChildren<TraversalLink>())
                {
                    var link = traversal.GetComponent<NavMeshLink>();
                    if (link == null || !link.isActiveAndEnabled) continue;
                    Vector3 a = MapEnemyTest.End(link, link.startTransform, link.startPoint);
                    Vector3 b = MapEnemyTest.End(link, link.endTransform, link.endPoint);
                    bool fromIn = InsideWalls(p, a), toIn = InsideWalls(p, b);
                    // A one-way link runs from its start to its end
                    if (fromIn != toIn && (fromIn || link.bidirectional)) n++;
                }
            return n;
        }

        // The walls reach further up and down than the area itself.
        private static bool InsideWalls(BossPointMarker p, Vector3 point)
        {
            Vector3 local = Quaternion.Inverse(p.Facing) * (point - p.transform.position);
            return Mathf.Abs(local.x) <= p.AreaSize.x * 0.5f && Mathf.Abs(local.z) <= p.AreaSize.z * 0.5f
                   && local.y >= -BossSeal.Below && local.y <= p.AreaSize.y + BossSeal.Above;
        }
    }
}
