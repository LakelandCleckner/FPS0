using UnityEditor;
using UnityEngine;

namespace Combat.Progression.EditorTools
{
    // Colours and drawing helpers shared by the progression labs.
    internal static class LabGui
    {
        public static readonly Color Good = new Color(0.35f, 0.75f, 0.4f, 1f);
        public static readonly Color Warn = new Color(0.9f, 0.75f, 0.3f, 1f);
        public static readonly Color Bad = new Color(0.9f, 0.35f, 0.3f, 1f);

        // Common to Mythic.
        public static readonly Color[] RarityColors =
        {
            new Color(0.72f, 0.76f, 0.8f), new Color(0.42f, 0.82f, 0.45f), new Color(0.38f, 0.62f, 1f),
            new Color(0.72f, 0.45f, 1f), new Color(1f, 0.85f, 0.35f)
        };

        // From, to and step fields on one row.
        public static void Range(string label, ref int from, ref int to, ref int step)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.PrefixLabel(label);
                from = Mathf.Max(1, EditorGUILayout.IntField(from, GUILayout.Width(50)));
                GUILayout.Label("to", GUILayout.Width(18));
                to = Mathf.Max(from, EditorGUILayout.IntField(to, GUILayout.Width(50)));
                GUILayout.Label("step", GUILayout.Width(30));
                step = Mathf.Max(1, EditorGUILayout.IntField(step, GUILayout.Width(40)));
            }
        }

        public static string Short(float v)
        {
            if (v >= 1000000f) return (v / 1000000f).ToString("0.#") + "m";
            if (v >= 1000f) return (v / 1000f).ToString("0.#") + "k";
            if (v >= 100f) return v.ToString("0");
            if (v >= 10f) return v.ToString("0.#");
            return v.ToString("0.##");
        }

        public static void Swatch(Color c, string text)
        {
            var r = GUILayoutUtility.GetRect(12, 12, GUILayout.Width(12), GUILayout.Height(12));
            r.y += 3;
            EditorGUI.DrawRect(r, c);
            GUILayout.Label(text, GUILayout.ExpandWidth(false));
        }

        public static void ColoredLabel(string text, Color color, GUIStyle style, float width)
        {
            var old = GUI.contentColor;
            GUI.contentColor = color;
            GUILayout.Label(text, style, GUILayout.Width(width));
            GUI.contentColor = old;
        }

        // A count as a bar against the largest; expected < 0 = no expected column.
        public static void Bar(string label, int count, int most, int total, float expected)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label(label, GUILayout.Width(80));
                var r = GUILayoutUtility.GetRect(100, 16, GUILayout.ExpandWidth(true));
                EditorGUI.DrawRect(new Rect(r.x, r.y + 2, r.width * count / most, r.height - 4), new Color(0.4f, 0.6f, 0.9f, 0.6f));
                GUILayout.Label($"{count} ({100f * count / Mathf.Max(1, total):0.#}%)", GUILayout.Width(90));
                if (expected >= 0f) GUILayout.Label($"{expected * 100f:0.#}%", EditorStyles.miniLabel, GUILayout.Width(50));
            }
        }
    }
}
