using TMPro;
using UnityEngine;
using Combat.Core;
using Combat.Enemies;
using Combat.Perks;

namespace Combat.UI
{
    // Every color a color set changes, next to the setting being picked.
    public static class ColorPreview
    {
        private const float IconSize = 30f;
        private const float CellHeight = 60f;

        // The custom colors are shown even while another color set is on, so they can be picked first.
        public static void Show(Transform parent, UIStyleSO style, bool custom)
        {
            if (custom) ColorSets.WithCustom(() => Fill(parent, style));
            else Fill(parent, style);
        }

        private static void Fill(Transform parent, UIStyleSO style)
        {
            var row = Row(parent, style, "Rarity");
            foreach (Rarity r in System.Enum.GetValues(typeof(Rarity))) Cell(row, style, r.ToString(), null, style.RarityColor(r));

            // Only the damage types the game has loaded, which is all of them once a level is open
            if (DamageTypeSO.Loaded.Count > 0)
            {
                row = Row(parent, style, "Damage");
                foreach (var type in DamageTypeSO.Loaded)
                    if (type != null && type.icon != null) Cell(row, style, type.displayName, type.icon, type.color);
            }

            row = Row(parent, style, "Enemies");
            foreach (EnemyRank r in System.Enum.GetValues(typeof(EnemyRank))) Cell(row, style, r.ToString(), style.RankIcon(r), style.RankColor(r));

            row = Row(parent, style, "Stats");
            Cell(row, style, "Better", null, style.positive);
            Cell(row, style, "Worse", null, style.negative);
        }

        private static RectTransform Row(Transform parent, UIStyleSO style, string label)
        {
            UIKit.Text(parent, "Label_" + label, style, label, MenuParts.SmallSize, style.textMuted);
            var row = UIKit.Node(parent, "Row_" + label);
            UIKit.Size(row, height: CellHeight);
            UIKit.HStack(row, 6f).childForceExpandWidth = true;
            return row;
        }

        // The icon, or a block of the color without one, over the name.
        private static void Cell(Transform row, UIStyleSO style, string name, Sprite icon, Color color)
        {
            var cell = UIKit.Node(row, name);
            UIKit.Size(cell, width: 0f, height: CellHeight, flexWidth: 1f);
            var mark = UIKit.Solid(cell, "Mark", color);
            mark.sprite = icon;
            mark.preserveAspect = icon != null;
            UIKit.Anchor(mark.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(-IconSize * 0.5f, -IconSize), new Vector2(IconSize * 0.5f, 0f));
            var text = UIKit.Text(cell, "Name", style, name, MenuParts.SmallSize, color, TextAlignmentOptions.Center);
            UIKit.Anchor(text.rectTransform, Vector2.zero, new Vector2(1f, 0f), Vector2.zero, new Vector2(0f, CellHeight - IconSize - 4f));
        }
    }
}
