using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Combat.UI
{
    // Confirm card in the loot-card style: title, body, and confirm / cancel buttons, with room for one more choice between them. Draws and takes clicks above its panel.
    public static class UIDialog
    {
        public const string CardName = "Dialog";

        // The card's rect, centred on the parent's top edge and hanging below it; the caller can move it.
        public static RectTransform Confirm(RectTransform parent, UIStyleSO s, string title, string body, string confirmLabel,
                                            Color confirmColor, Action onConfirm, Action onCancel, float width = 520f,
                                            string cancelLabel = "Cancel", string otherLabel = null, Action onOther = null)
        {
            var bg = UIKit.Box(parent, CardName, s, s.panel, true, new Color(confirmColor.r, confirmColor.g, confirmColor.b, s.rarityBorderAlpha));
            var rt = bg.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 1f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.sizeDelta = new Vector2(width, 0f);
            UIKit.VStack(bg, s.gap, UIKit.Pad(s.padding));
            bg.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            bg.raycastTarget = true;

            var parentCanvas = parent.GetComponentInParent<Canvas>();
            var canvas = bg.gameObject.AddComponent<Canvas>();
            canvas.overrideSorting = true;
            canvas.sortingOrder = (parentCanvas != null ? parentCanvas.sortingOrder : 0) + 10;
            bg.gameObject.AddComponent<GraphicRaycaster>();

            var bar = UIKit.Solid(rt, "Bar", confirmColor);
            UIKit.Anchor(bar.rectTransform, new Vector2(0f, 1f), Vector2.one, new Vector2(s.EdgeInset, -3f), new Vector2(-s.EdgeInset, 0f));
            UIKit.Ignore(bar);

            UIKit.Text(rt, "Title", s, title, s.bodySize + 2f, s.text, role: TextRole.Title);
            UIKit.Text(rt, "Body", s, body, s.smallSize, s.textMuted, wrap: true);

            var row = UIKit.Node(rt, "Buttons");
            UIKit.HStack(row, s.gap, null, TextAnchor.MiddleRight);
            UIKit.Size(row, height: s.chipSize + 10f);
            UIKit.Spacer(row);
            Button(row, s, cancelLabel, s.textMuted, false, onCancel);
            if (otherLabel != null) Button(row, s, otherLabel, s.textMuted, false, onOther);
            Button(row, s, confirmLabel, confirmColor, true, onConfirm);
            return rt;
        }

        private static void Button(Transform row, UIStyleSO s, string label, Color color, bool strong, Action onClick)
        {
            var fill = UIKit.Box(row, "Button_" + label, s, strong ? new Color(color.r, color.g, color.b, 0.2f) : s.tileEmpty, small: true);
            var border = UIKit.Outline(fill.rectTransform, s, strong ? color : s.tileBorder, small: true);
            UIKit.HStack(fill, 0f, UIKit.Pad(16f, 16f, 5f, 5f), TextAnchor.MiddleCenter);
            UIKit.Size(fill, height: s.chipSize + 6f);
            var t = UIKit.Text(fill.transform, "Text", s, label, s.labelSize + 1f, strong ? color : s.text, TextAlignmentOptions.Center, heading: true);
            t.characterSpacing = 1f;

            var tile = fill.gameObject.AddComponent<UITile>();
            tile.Setup(fill, border, null, fill.color, s.tileHover, border.color, strong ? color : s.accent);
            tile.LeftClick += _ => onClick?.Invoke();
        }
    }
}
