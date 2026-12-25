using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Combat.UI
{
    // Pieces the full-screen menus share, at their fixed text sizes.
    public static class MenuParts
    {
        public const float TitleSize = 54f;
        public const float ButtonSize = 32f;
        public const float TextSize = 21f;
        public const float SmallSize = 18f;

        // The keyboard key's name for an action, or the fallback.
        public static string KeyName(InputAction action, string fallback)
        {
            string k = action != null && action.bindings.Count > 0 ? action.GetBindingDisplayString(0) : "";
            return string.IsNullOrEmpty(k) ? fallback : k;
        }

        // Key cap with what it does.
        public static void Hint(Transform parent, UIStyleSO s, string key, string action)
        {
            var row = UIKit.Node(parent, "Hint_" + action);
            UIKit.HStack(row, 10f);
            var cap = UIKit.Box(row, "Key", s, s.tileHover, true, small: true);
            UIKit.HStack(cap, 0f, UIKit.Pad(12f, 12f, 4f, 4f), TextAnchor.MiddleCenter);
            UIKit.Text(cap.transform, "Text", s, key, SmallSize, s.text, TextAlignmentOptions.Center);
            UIKit.Text(row, "Action", s, action, SmallSize, s.textMuted);
        }

        // Label on the left, value on the right, with a line under it.
        public static void StatRow(Transform parent, UIStyleSO s, string label, string value)
        {
            var row = UIKit.Node(parent, "Row_" + label);
            UIKit.HStack(row, 20f);
            UIKit.Size(row, height: 48f);
            UIKit.Text(row, "Label", s, label, TextSize, s.textMuted);
            UIKit.Spacer(row);
            UIKit.Text(row, "Value", s, value, TextSize, s.text, TextAlignmentOptions.MidlineRight, role: TextRole.Number);
            var line = UIKit.Solid(row, "Line", s.divider);
            UIKit.Anchor(line.rectTransform, Vector2.zero, new Vector2(1f, 0f), Vector2.zero, new Vector2(0f, 1f));
            UIKit.Ignore(line);
        }

        // Keyboard and gamepad focus.
        public static void Focus(Component target)
        {
            var es = EventSystem.current;
            if (es != null && target != null && !es.alreadySelecting) es.SetSelectedGameObject(target.gameObject);
        }

        public static void ClearFocus()
        {
            var es = EventSystem.current;
            if (es != null && !es.alreadySelecting) es.SetSelectedGameObject(null);
        }

        // A mouse click drops the focus, so the first move key after it goes back to 'first'.
        public static void KeepFocus(PlayerInputRouter input, Component first)
        {
            var es = EventSystem.current;
            if (es == null || !input.UI.Navigate.WasPerformedThisFrame()) return;
            var current = es.currentSelectedGameObject;
            if (current == null || !current.activeInHierarchy) Focus(first);
        }
    }
}
