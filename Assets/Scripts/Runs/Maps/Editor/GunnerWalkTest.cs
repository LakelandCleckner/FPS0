using System.Collections.Generic;
using CrashKonijn.Agent.Runtime;
using CrashKonijn.Goap.Runtime;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;
using Combat.AI;
using Combat.Enemies;
using Combat.Spawning;

namespace Combat.Runs.EditorTools
{
    // Animation check for the Map Lab: a rifleman and a pistoler face the player and move in all 8 directions, over and over.
    // Their own planning is off. The text over each head says which way it should be moving.
    // MapEnemyTest runs it and protects the player.
    internal static class GunnerWalkTest
    {
        private static readonly (string Name, string Path)[] Gunners =
        {
            ("Rifleman", "Assets/GameData/Enemies/Ranged/Rifleman_Archetype.asset"),
            ("Pistoler", "Assets/GameData/Enemies/Ranged/Pistoler_Archetype.asset"),
        };

        // Opposites in pairs, so they end up about where they started. X = their right, Y = toward the player.
        private static readonly (string Name, Vector2 Way)[] Directions =
        {
            ("Backward", new Vector2(0f, -1f)),
            ("Forward", new Vector2(0f, 1f)),
            ("Left", new Vector2(-1f, 0f)),
            ("Right", new Vector2(1f, 0f)),
            ("Backward left", new Vector2(-1f, -1f)),
            ("Forward right", new Vector2(1f, 1f)),
            ("Backward right", new Vector2(1f, -1f)),
            ("Forward left", new Vector2(-1f, 1f)),
        };

        // The speeds the walk and run clips are made for (m/s)
        private static readonly (string Name, float Speed, bool Aim)[] Passes =
        {
            ("Walking, gun raised", 1.92f, true),
            ("Walking, gun down", 1.92f, false),
            ("Running, gun down", 4.8f, false),
        };

        private const float LegTime = 2.5f;
        private const float StartDistance = 9f;
        private const float Spacing = 5f;
        private const float Ahead = 3f;
        private const float SteerInterval = 0.25f;
        private const float Reach = 2f;
        private const float LabelHeight = 2.3f;

        private class Walker
        {
            public string Name;
            public EnemyBrain Brain;
            public EnemyMover Mover;
            public EnemyRangedAttack Ranged;
            public AgentBehaviour Agent;
            public GoapActionProvider Provider;
            public CombatantHealth Health;
            public EnemyPoolAdapter Adapter;
            public TextMesh Label;
            public bool Blocked;
        }

        private static readonly object Owner = new object();
        private static readonly List<Walker> walkers = new List<Walker>();
        private static int leg;
        private static float legEnds, nextSteer;

        public static int Count => walkers.Count;

        // What they are doing now, for the window
        public static string Now => walkers.Count == 0 ? "" : $"{Passes[leg / Directions.Length].Name}: {Directions[leg % Directions.Length].Name}";

        public static void Begin(EnemySpawner spawner)
        {
            Clear();
            var player = AITargets.Player;
            if (player == null) { Debug.LogWarning("[Map Lab] No player, so no walk test."); return; }

            Vector3 forward = player.forward;
            forward.y = 0f;
            forward = forward.sqrMagnitude > 0.01f ? forward.normalized : Vector3.forward;
            Vector3 side = Vector3.Cross(Vector3.up, forward);
            Vector3 middle = AITargets.FeetOf(player) + forward * StartDistance;

            for (int i = 0; i < Gunners.Length; i++)
            {
                var archetype = AssetDatabase.LoadAssetAtPath<EnemyArchetypeSO>(Gunners[i].Path);
                if (archetype == null) { Debug.LogWarning("[Map Lab] No enemy at " + Gunners[i].Path + "."); continue; }
                Vector3 spot = middle + side * ((i - (Gunners.Length - 1) * 0.5f) * Spacing);
                if (!NavMesh.SamplePosition(spot, out var hit, Reach, NavMesh.AllAreas))
                {
                    Debug.LogWarning($"[Map Lab] No room for the {Gunners[i].Name} in front of you. Face open ground and try again.");
                    continue;
                }
                var h = spawner.Spawn(archetype, hit.position, Quaternion.LookRotation(-forward));
                if (h != null) Take(Gunners[i].Name, h.GameObject);
            }
            leg = 0;
            legEnds = Time.time + LegTime;
            nextSteer = 0f;
        }

        // Switches off the enemy's own planning, so only this test moves it
        private static void Take(string name, GameObject go)
        {
            var w = new Walker
            {
                Name = name,
                Brain = go.GetComponent<EnemyBrain>(),
                Mover = go.GetComponent<EnemyMover>(),
                Ranged = go.GetComponent<EnemyRangedAttack>(),
                Agent = go.GetComponent<AgentBehaviour>(),
                Provider = go.GetComponent<GoapActionProvider>(),
                Health = go.GetComponent<CombatantHealth>(),
                Adapter = go.GetComponent<EnemyPoolAdapter>(),
            };
            if (w.Brain == null || w.Mover == null || w.Ranged == null || w.Agent == null || w.Provider == null || w.Adapter == null)
            {
                Debug.LogWarning($"[Map Lab] The {name} is missing a part the walk test needs.");
                if (w.Adapter != null) w.Adapter.Release();
                return;
            }
            SetPlanning(w, false);
            if (w.Health != null) w.Health.Invulnerable = true;
            w.Label = MakeLabel(name);
            walkers.Add(w);
        }

        private static void SetPlanning(Walker w, bool on)
        {
            w.Provider.enabled = on;
            w.Agent.enabled = on;
            w.Brain.enabled = on;
        }

        public static void Tick()
        {
            if (walkers.Count == 0 || !AITargets.PlayerAlive) return;

            if (Time.time >= legEnds)
            {
                leg = (leg + 1) % (Directions.Length * Passes.Length);
                legEnds = Time.time + LegTime;
                nextSteer = 0f;
            }
            bool steer = Time.time >= nextSteer;
            if (steer) nextSteer = Time.time + SteerInterval;

            var camera = Camera.main;
            for (int i = walkers.Count - 1; i >= 0; i--)
            {
                var w = walkers[i];
                if (w.Brain == null || !w.Brain.gameObject.activeInHierarchy)
                {
                    if (w.Label != null) Object.Destroy(w.Label.gameObject);
                    walkers.RemoveAt(i);
                    continue;
                }
                if (steer) Steer(w);
                ShowLabel(w, camera);
            }
        }

        private static void Steer(Walker w)
        {
            // A plan that was already on its way when planning went off
            if (w.Agent.ActionState.Action != null) w.Agent.StopAction(false);

            var pass = Passes[leg / Directions.Length];
            Vector2 way = Directions[leg % Directions.Length].Way.normalized;
            Vector3 from = w.Mover.transform.position;
            Vector3 feet = AITargets.FeetOf(AITargets.Player);
            Vector3 toPlayer = feet - from;
            toPlayer.y = 0f;
            if (toPlayer.sqrMagnitude < 0.01f) return;
            toPlayer.Normalize();
            Vector3 goal = from + (Vector3.Cross(Vector3.up, toPlayer) * way.x + toPlayer * way.y) * Ahead;

            // Something in the way makes it walk around, so the direction no longer fits the text
            w.Blocked = NavMesh.Raycast(from, goal, out _, NavMesh.AllAreas);
            w.Mover.RequestLook(Owner, AITargets.Player);
            w.Mover.RequestFace(Owner);
            w.Mover.RequestSpeed(Owner, pass.Speed / Mathf.Max(0.1f, w.Mover.BaseMoveSpeed));
            w.Mover.RequestPoint(Owner, goal);

            if (w.Brain.Perception != null) w.Brain.Perception.ShareContact(feet);
            if (pass.Aim) w.Ranged.Engage();
            else w.Ranged.Disengage();
            if (w.Ranged.NeedsReload) w.Ranged.StartReload();
        }

        private static TextMesh MakeLabel(string name)
        {
            var go = new GameObject("Walk test label (" + name + ")");
            var text = go.AddComponent<TextMesh>();
            var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.font = font;
            go.GetComponent<MeshRenderer>().sharedMaterial = font.material;
            text.fontSize = 48;
            text.characterSize = 0.04f;
            text.anchor = TextAnchor.LowerCenter;
            text.alignment = TextAlignment.Center;
            return text;
        }

        private static void ShowLabel(Walker w, Camera camera)
        {
            if (w.Label == null) return;
            w.Label.transform.position = w.Mover.transform.position + Vector3.up * LabelHeight;
            if (camera != null) w.Label.transform.rotation = camera.transform.rotation;
            w.Label.text = $"{w.Name}\n{Passes[leg / Directions.Length].Name}\n{Directions[leg % Directions.Length].Name}{(w.Blocked ? " (blocked)" : "")}";
            w.Label.color = w.Blocked ? Color.red : Color.yellow;
        }

        // Puts them back in their pools the way they came out
        public static void Clear()
        {
            foreach (var w in walkers)
            {
                if (w.Label != null) Object.Destroy(w.Label.gameObject);
                if (w.Brain == null) continue;
                if (w.Health != null) w.Health.Invulnerable = false;
                w.Ranged.Disengage();
                w.Mover.ReleasePoint(Owner);
                w.Mover.ReleaseFace(Owner);
                w.Mover.ReleaseLook(Owner);
                w.Mover.ReleaseSpeed(Owner);
                SetPlanning(w, true);
                if (w.Brain.gameObject.activeInHierarchy) w.Adapter.Release();
            }
            walkers.Clear();
        }

        // The scene is going away, so there is nothing to put back
        public static void Forget() => walkers.Clear();
    }
}
