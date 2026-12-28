using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace Combat.UI
{
    // The open list of a choice on the settings screen, under its box or above it. Closing it without picking changes nothing.
    public sealed class ChoiceList
    {
        public const string OtherColor = "Other color";

        private const float RowHeight = 42f;
        private const int MostRows = 10;
        private const float Edge = 4f;
        // Between the box and the list, and between the list and the edge of the screen
        private const float Gap = 4f;
        private const float ScreenGap = 16f;

        private SettingRow row;
        private IChoiceSetting choice;
        private Action pickColor;
        private List<string> labels;
        private int current;
        private GameObject cover;
        private RowList list;

        public bool IsOpen => cover != null;

        // pickColor = what the extra entry for any other color does; null leaves the entry out.
        public void Open(RectTransform root, UIStyleSO style, SettingRow row, Action pickColor)
        {
            if (IsOpen) return;
            this.row = row;
            this.pickColor = pickColor;
            choice = (IChoiceSetting)row.Setting;
            labels = choice.Labels.ToList();
            current = choice.Index;
            if (pickColor != null) labels.Add(OtherColor);

            // A row can be clicked while part of it is scrolled away
            UIKit.ScrollIntoView((RectTransform)row.transform);
            Build(root, style);
            list.Fill(labels.Count, current);
            row.ListOpen = true;
            MenuParts.Focus(list);
        }

        public void Close()
        {
            if (!IsOpen) return;
            var old = cover;
            cover = null;
            MenuParts.ClearFocus();
            old.SetActive(false);
            UIKit.Destroy(old);
            row.ListOpen = false;
            MenuParts.Focus(row);
        }

        public void Tick(PlayerInputRouter input)
        {
            if (input.UI.Cancel.WasPressedThisFrame()) { Close(); return; }
            list.Tick();
            MenuParts.KeepFocus(input, list);
        }

        private void Choose(int index)
        {
            if (!IsOpen) return;
            Close();
            if (index >= choice.Labels.Count) pickColor?.Invoke();
            else if (index != current) choice.Index = index;
        }

        // ------------------------------------------------------------------ building

        private void Build(RectTransform root, UIStyleSO s)
        {
            var all = UIKit.Stretch(UIKit.Node(root, "Choices"));
            cover = all.gameObject;

            // A click anywhere else closes the list
            var back = UIKit.Solid(all, "Back", Color.clear);
            UIKit.Stretch(back.rectTransform);
            var outside = back.gameObject.AddComponent<UITile>();
            outside.Setup(back, null, null, Color.clear, Color.clear, Color.clear, Color.clear);
            outside.navigation = new Navigation { mode = Navigation.Mode.None };
            outside.LeftClick += _ => Close();
            outside.RightClick += _ => Close();

            var panel = UIKit.Box(all, "List", s, SettingRow.Dark, true, s.accent, small: true);
            panel.raycastTarget = true;
            Place(panel.rectTransform, root);

            var area = UIKit.Stretch(UIKit.Node(panel.transform, "Rows"), Edge, Edge, Edge, Edge);
            var colors = row.Setting as ColorSetting;
            list = RowList.Make(area, s, RowHeight, 0f, p => ChoiceRow.Make(p, s, colors, Look, Choose));
            list.navigation = new Navigation { mode = Navigation.Mode.None };
            list.Submitted += Choose;
        }

        // Under the box if the whole list fits there, otherwise on the side with more room.
        private void Place(RectTransform panel, RectTransform root)
        {
            var corners = new Vector3[4];
            row.ListBox.GetWorldCorners(corners);
            var screen = root.rect;
            // From the lower left corner of the screen
            Vector2 low = (Vector2)root.InverseTransformPoint(corners[0]) - screen.min;
            Vector2 high = (Vector2)root.InverseTransformPoint(corners[2]) - screen.min;

            float under = low.y - Gap - ScreenGap;
            float over = screen.height - high.y - Gap - ScreenGap;
            float height = Mathf.Min(labels.Count, MostRows) * RowHeight + Edge * 2f;
            bool down = under >= height || under >= over;
            height = Mathf.Min(height, down ? under : over);
            float bottom = down ? low.y - Gap - height : high.y + Gap;
            UIKit.Anchor(panel, Vector2.zero, Vector2.zero, new Vector2(low.x, bottom), new Vector2(high.x, bottom + height));
        }

        private (string label, bool current) Look(int index) => (labels[index], index == current);
    }
}
