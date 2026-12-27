using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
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

        // Framed button; strong = the accent one.
        public static UITile Button(Transform parent, UIStyleSO s, string label, bool strong)
        {
            var a = s.accent;
            var normal = strong ? new Color(a.r, a.g, a.b, 0.16f) : s.tile;
            var fill = UIKit.Box(parent, "Button_" + label, s, normal, small: true);
            var border = UIKit.Outline(fill.rectTransform, s, strong ? a : s.tileBorder, small: true);
            UIKit.HStack(fill, 0f, UIKit.Pad(28f, 28f, 8f, 8f), TextAnchor.MiddleCenter);
            UIKit.Size(fill, height: 46f);
            UIKit.Text(fill.transform, "Text", s, label, SmallSize, strong ? a : s.text, TextAlignmentOptions.Center, role: TextRole.Title);
            var tile = fill.gameObject.AddComponent<UITile>();
            tile.Setup(fill, border, null, normal, strong ? new Color(a.r, a.g, a.b, 0.3f) : s.tileHover, border.color, a);
            return tile;
        }

        // Single-line text field. Its own text object has to exist before it wakes, so it is built switched off.
        public static TMP_InputField Field(Transform parent, UIStyleSO s, string hint, TextAlignmentOptions align)
        {
            var back = UIKit.Solid(parent, "Field", s.tile);
            back.raycastTarget = true;
            back.gameObject.SetActive(false);
            var area = UIKit.Stretch(UIKit.Node(back.transform, "TextArea"), 12f, 2f, 12f, 2f);
            area.gameObject.AddComponent<RectMask2D>();
            var placeholder = UIKit.Text(area, "Placeholder", s, hint, TextSize, s.textMuted, align);
            UIKit.Stretch(placeholder.rectTransform);
            var text = UIKit.Text(area, "Text", s, "", TextSize, s.text, align);
            text.enableAutoSizing = false;
            text.fontSize = text.fontSizeMax;
            text.overflowMode = TextOverflowModes.Overflow;
            UIKit.Stretch(text.rectTransform);

            var field = back.gameObject.AddComponent<TMP_InputField>();
            field.textViewport = area;
            field.textComponent = text;
            field.placeholder = placeholder;
            field.targetGraphic = back;
            field.lineType = TMP_InputField.LineType.SingleLine;
            field.navigation = new Navigation { mode = Navigation.Mode.None };
            back.gameObject.SetActive(true);
            return field;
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

        public static void ClearFocusUnless(Component target)
        {
            var es = EventSystem.current;
            if (es != null && es.currentSelectedGameObject != target.gameObject) ClearFocus();
        }

        // A mouse click drops the focus, so the first move key after it goes back to 'first'. A controller always has something in focus.
        public static void KeepFocus(PlayerInputRouter input, Component first)
        {
            var es = EventSystem.current;
            if (es == null || !ActiveDevice.UsingController && !input.UI.Navigate.WasPerformedThisFrame()) return;
            var current = es.currentSelectedGameObject;
            if (current == null || !current.activeInHierarchy) Focus(first);
        }

        // Empties a part of a menu to fill it again.
        public static void Clear(Transform parent)
        {
            for (int i = parent.childCount - 1; i >= 0; i--)
            {
                var old = parent.GetChild(i).gameObject;
                old.SetActive(false);
                UIKit.Destroy(old);
            }
        }
    }
}
