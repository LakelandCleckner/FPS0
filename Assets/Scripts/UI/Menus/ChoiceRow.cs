using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Combat.UI
{
    // One choice in the list. The current one has a line at its left.
    public sealed class ChoiceRow : ListRow, IPointerClickHandler
    {
        private UIStyleSO style;
        private ColorSetting colors;
        private Func<int, (string label, bool current)> read;
        private Action<int> choose;
        private Image fill, mark, swatch;
        private TMP_Text text;

        // colors = the setting the labels are colors of, or null.
        public static ChoiceRow Make(Transform parent, UIStyleSO s, ColorSetting colors, Func<int, (string label, bool current)> read, Action<int> choose)
        {
            var fill = UIKit.Solid(parent, "Choice", Color.clear);
            fill.raycastTarget = true;
            var row = fill.gameObject.AddComponent<ChoiceRow>();
            row.style = s;
            row.colors = colors;
            row.read = read;
            row.choose = choose;
            row.fill = fill;
            row.mark = UIKit.Solid(fill.transform, "Mark", s.accent);
            UIKit.Anchor(row.mark.rectTransform, Vector2.zero, new Vector2(0f, 1f), Vector2.zero, new Vector2(3f, 0f));

            // In line with the text in the box
            float left = 10f;
            if (colors != null)
            {
                row.swatch = SettingRow.Swatch(fill.transform, s, left);
                left += SettingRow.SwatchSize + 12f;
            }
            row.text = UIKit.Text(fill.transform, "Text", s, "", MenuParts.TextSize, s.text);
            UIKit.Stretch(row.text.rectTransform, left, 0f, 8f);
            return row;
        }

        public override void Show(int index, bool picked)
        {
            var (label, current) = read(index);
            fill.color = picked ? style.tileHover : Color.clear;
            mark.enabled = current;
            text.text = label;
            text.color = current ? style.accent : style.text;
            if (swatch == null) return;
            bool isColor = label != ColorSetting.Off && label != ChoiceList.OtherColor;
            swatch.transform.parent.gameObject.SetActive(isColor);
            if (isColor) swatch.color = colors.ColorOf(label);
        }

        public void OnPointerClick(PointerEventData e)
        {
            if (e.button == PointerEventData.InputButton.Left) choose(Index);
        }
    }
}
