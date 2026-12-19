using TMPro;
using UnityEngine;
using Combat.Economy;

namespace Combat.UI
{
    // Title, tabs and loadout state along the top of the screen.
    public class InventoryHeader : InventoryPanel
    {
        protected override void Build(InventoryScreen screen, RectTransform root)
        {
            var s = screen.Style;
            UIKit.HStack(root, s.sectionGap, UIKit.Pad(0f, 0f, 0f, 0f), TextAnchor.MiddleLeft);

            var titleBlock = UIKit.Node(root, "TitleBlock");
            UIKit.VStack(titleBlock, 2f, null, TextAnchor.MiddleLeft);
            if (screen.View.IsPreview) UIKit.Label(titleBlock, "Eyebrow", s, "Edit-mode preview", s.accent);
            bool bench = screen.Tab == InventoryTab.Bench;
            UIKit.Text(titleBlock, "Title", s, bench ? "Upgrade bench" : "Inventory", s.titleSize, s.text, role: TextRole.Title);

            var rule = UIKit.Solid(root, "Rule", s.divider);
            UIKit.Size(rule, width: 1f, height: s.titleSize + 18f);

            // The bench has its own tabs instead of the menu's.
            if (bench)
            {
                Plate(root, s, "Item level", screen.BenchMode == BenchMode.Level, () => screen.SetBenchMode(BenchMode.Level));
                Plate(root, s, "Rarity", screen.BenchMode == BenchMode.Rarity, () => screen.SetBenchMode(BenchMode.Rarity));
            }
            else
            {
                Plate(root, s, "Loadout", screen.Tab == InventoryTab.Loadout, () => screen.SetTab(InventoryTab.Loadout));
                Plate(root, s, "Character", screen.Tab == InventoryTab.Character, () => screen.SetTab(InventoryTab.Character));
                Plate(root, s, "Vault", screen.Tab == InventoryTab.Vault, () => screen.SetTab(InventoryTab.Vault));
            }

            UIKit.Spacer(root);
            Currencies(root, screen);

            if (screen.View.Locked)
            {
                var badge = UIKit.Box(root, "Locked", s, new Color(s.negative.r, s.negative.g, s.negative.b, 0.14f), true, s.negative, small: true);
                UIKit.HStack(badge, 0f, UIKit.Pad(14f, 14f, 6f, 6f), TextAnchor.MiddleCenter);
                UIKit.Text(badge.transform, "Text", s, "Loadout locked", s.labelSize + 1f, s.negative, TextAlignmentOptions.Center, heading: true);
            }
        }

        // Gold always, then each other currency the player has, as a colour mark and amount.
        private static void Currencies(RectTransform row, InventoryScreen screen)
        {
            var wallet = screen.Wallet;
            var db = wallet != null ? wallet.Database : null;
            if (db == null) return;
            var s = screen.Style;

            var node = UIKit.Node(row, "Currencies");
            UIKit.HStack(node, s.gap * 1.6f, null, TextAnchor.MiddleRight);
            foreach (var c in db.Sorted())
            {
                int amount = wallet.Amount(c);
                if (amount <= 0 && c != db.gold) continue;

                var chip = UIKit.Node(node, "Currency_" + c.DisplayName);
                UIKit.HStack(chip, 6f, null, TextAnchor.MiddleLeft);
                var mark = UIKit.Box(chip, "Mark", s, c.color, small: true);
                if (c.icon != null) { mark.sprite = c.icon; mark.type = UnityEngine.UI.Image.Type.Simple; mark.preserveAspect = true; }
                UIKit.Size(mark, 12f, 12f);
                UIKit.Text(chip, "Amount", s, PlayerWallet.Abbreviate(amount), s.headingSize + 2f, amount > 0 ? s.text : s.textMuted, role: TextRole.Number);
            }
        }

        // Tab plate: the active one is filled and outlined in the accent.
        private static void Plate(RectTransform row, UIStyleSO s, string label, bool active, System.Action onClick)
        {
            var node = UIKit.Node(row, "Tab_" + label);
            UIKit.VStack(node, 0f, UIKit.Pad(20f, 20f, 9f, 9f), TextAnchor.MiddleCenter);
            var hit = node.gameObject.AddComponent<UnityEngine.UI.Image>();
            hit.sprite = s.SmallFill;
            hit.type = UnityEngine.UI.Image.Type.Sliced;
            hit.color = active ? new Color(s.accent.r, s.accent.g, s.accent.b, 0.14f) : new Color(0f, 0f, 0f, 0f);
            if (active) UIKit.Outline(node, s, new Color(s.accent.r, s.accent.g, s.accent.b, 0.6f), small: true);

            var text = UIKit.Text(node, "Text", s, label, s.headingSize + 2f, active ? s.accent : s.textMuted, TextAlignmentOptions.Center, heading: true);

            var tile = node.gameObject.AddComponent<UITile>();
            tile.Setup(hit, null, null, hit.color, active ? hit.color : new Color(1f, 0.95f, 0.85f, 0.04f), Color.clear, s.accent);
            tile.LeftClick += _ => onClick();
            tile.HoverChanged += (_, on) => { if (!active && text != null) text.color = on ? s.text : s.textMuted; };
        }
    }
}
