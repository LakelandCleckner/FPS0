using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using Combat.AI;

namespace Combat.Runs.EditorTools
{
    // Whether each spot on the running map can take a squad now, counted in the Map Lab and coloured in the Scene view.
    [System.Serializable]
    public class WaveSpotView
    {
        private const double CheckInterval = 0.25;

        private struct Spot
        {
            public SpawnWay Way;
            public WaveDirector.SpotState State;
        }

        private static readonly (WaveDirector.SpotState state, string text, Color color)[] Kinds =
        {
            (WaveDirector.SpotState.Usable, "usable", new Color(0.2f, 0.9f, 0.3f)),
            (WaveDirector.SpotState.Seen, "in view", new Color(1f, 0.25f, 0.2f)),
            (WaveDirector.SpotState.Recent, "in use or just used", new Color(1f, 0.85f, 0.1f)),
            (WaveDirector.SpotState.TooClose, "too close", new Color(0.75f, 0.35f, 1f)),
            (WaveDirector.SpotState.TooFar, "too far", new Color(0.55f, 0.55f, 0.55f))
        };

        [SerializeField] private bool show = true;

        private readonly List<Spot> spots = new List<Spot>();
        [System.NonSerialized] private double nextCheck;
        private static GUIStyle label;

        public bool Show => show;

        public void DrawCounts(WaveDirector director)
        {
            Check(director);
            bool on = EditorGUILayout.ToggleLeft(new GUIContent("Colour spots in the Scene view", "Every spawn point, entry and door, by whether a squad can come in there now."), show);
            if (on != show) { show = on; SceneView.RepaintAll(); }
            foreach (var k in Kinds)
            {
                int n = 0;
                foreach (var s in spots) if (s.State == k.state) n++;
                Rect r = EditorGUILayout.GetControlRect(false, 16f);
                r.xMin += EditorGUIUtility.labelWidth;
                EditorGUI.DrawRect(new Rect(r.x + 2f, r.y + 3f, 10f, 10f), k.color);
                r.xMin += 18f;
                GUI.Label(r, $"{n} {k.text}", EditorStyles.miniLabel);
            }
        }

        public void DrawScene(WaveDirector director)
        {
            Check(director);
            if (Event.current.type != EventType.Repaint) return;
            label ??= new GUIStyle(EditorStyles.boldLabel) { alignment = TextAnchor.UpperCenter };
            var before = Handles.color;
            foreach (var s in spots)
            {
                if (s.Way.At == null || s.State == WaveDirector.SpotState.Off) continue;
                var kind = System.Array.Find(Kinds, k => k.state == s.State);
                Vector3 p = s.Way.At.position + Vector3.up * 0.1f;
                float size = Mathf.Max(1f, HandleUtility.GetHandleSize(p) * 0.15f);
                Handles.color = new Color(kind.color.r, kind.color.g, kind.color.b, 0.6f);
                Handles.DrawSolidDisc(p, Vector3.up, size);
                if (s.Way.IsEntry) Handles.DrawDottedLine(p, s.Way.From, 4f);
                // Far spots stay unlabelled, or they bury the rest
                if (s.State == WaveDirector.SpotState.TooFar) continue;
                label.normal.textColor = kind.color;
                Handles.Label(p, kind.text, label);
            }
            Handles.color = before;
        }

        // A few times a second at most: spots in range cost up to three line casts each.
        private void Check(WaveDirector director)
        {
            if (EditorApplication.timeSinceStartup < nextCheck) return;
            nextCheck = EditorApplication.timeSinceStartup + CheckInterval;
            spots.Clear();
            Vector3 feet = AITargets.FeetOf(AITargets.Player);
            foreach (var w in director.Ways) spots.Add(new Spot { Way = w, State = director.Check(w, feet) });
        }
    }
}
