using System;
using TMPro;
using UnityEngine;
using Combat.Armor;
using Combat.Economy;
using Combat.Progression;
using Combat.Runs;
using Combat.Weapons;

namespace Combat.UI
{
    // Bench tab: the picked item's level now and next, the cost against the wallet, and Upgrade / Upgrade max.
    public class UpgradePanel : InventoryPanel
    {
        protected override void Build(InventoryScreen screen, RectTransform root)
        {
            var s = screen.Style;
            Surface(root, s);
            var area = UIKit.Stretch(UIKit.Node(root, "Area"));
            var body = UIKit.Scroll(area, s.gap, UIKit.Pad(s.padding + 4f, s.padding + 4f, s.padding, s.padding));

            var item = screen.Picked;
            int cap = ItemUpgrade.Cap();
            if (!ItemUpgrade.Read(item, out _, out int level))
            {
                Heading(body, s, "Upgrade");
                UIKit.Text(body, "Hint", s, "Select an item to see what raising its level costs.", s.smallSize, s.textMuted, wrap: true);
                UIKit.Text(body, "Cap", s, CapNote(cap), s.smallSize, s.textFaint, wrap: true);
                return;
            }

            Banner(body, screen, item);

            bool max = level >= ItemScaling.MaxLevel;
            bool capped = !max && level >= cap;
            Heading(body, s, "Item level");
            var row = UIKit.Node(body, "Levels");
            UIKit.HStack(row, 14f);
            UIKit.Size(row, height: s.titleSize + 8f);
            UIKit.Text(row, "Now", s, level.ToString(), s.titleSize, s.text, role: TextRole.Number);
            if (!max && !capped)
            {
                UIKit.Text(row, "Arrow", s, "->", s.titleSize - 8f, s.textMuted);
                UIKit.Text(row, "Next", s, (level + 1).ToString(), s.titleSize, s.accent, role: TextRole.Number);
            }
            UIKit.Spacer(row);
            UIKit.Text(body, "Cap", s, max ? "Max level." : CapNote(cap), s.smallSize, capped ? s.negative : s.textFaint, wrap: true);
            if (max || capped) return;

            var eco = screen.Economy;
            if (eco == null || eco.currencies == null)
            {
                UIKit.Text(body, "Off", s, "Upgrades are off: the wallet has no economy settings.", s.smallSize, s.negative, wrap: true);
                return;
            }

            var db = eco.currencies;
            var one = screen.UpgradePlan(item, false);
            var most = screen.UpgradePlan(item, true);
            bool can = most.Levels > 0;

            Heading(body, s, "Cost");
            CostRow(body, s, db.gold, one.gold, screen.Wallet);
            if (one.coin != null && one.coins > 0) CostRow(body, s, one.coin, one.coins, screen.Wallet);
            UIKit.Text(body, "Keep", s, "Progress toward the next level is kept.", s.smallSize, s.textFaint, wrap: true);

            var buttons = UIKit.Node(body, "Buttons");
            UIKit.HStack(buttons, s.gap, null, TextAnchor.MiddleLeft);
            UIKit.Size(buttons, height: s.chipSize + 10f);
            Button(buttons, s, "Upgrade", can, () => screen.Upgrade(item));
            Button(buttons, s, most.Levels > 1 ? "Upgrade max (+" + most.Levels + ")" : "Upgrade max", can, () => screen.AskUpgradeMax(item));
            UIKit.Spacer(buttons);
            UIKit.Text(body, "MaxNote", s, can ? "Upgrade max: level " + most.to + " for " + ItemUpgrade.Describe(most, db) + "." : "Not enough to upgrade it.",
                       s.smallSize, can ? s.textMuted : s.negative, wrap: true);

            if (screen.PendingUpgrade.HasValue)
            {
                var p = screen.PendingUpgrade.Value;
                var card = UIDialog.Confirm(root, s, "Upgrade to level " + p.to + "?",
                                            ItemText.Name(item) + " goes from level " + p.from + " to " + p.to + " for " + ItemUpgrade.Describe(p, db) + ".",
                                            "Upgrade", s.accent, screen.ConfirmUpgrade, screen.CancelUpgrade);
                card.anchoredPosition = new Vector2(0f, -s.padding * 4f);
            }
        }

        // The detail panel's title banner and item XP bar.
        private static void Banner(RectTransform body, InventoryScreen screen, object item)
        {
            var s = screen.Style;
            if (item is WeaponInstance w)
            {
                var type = ItemText.ElementType(w);
                ItemDetailPanel.Title(body, s, w, ItemText.Kind(w), ItemText.Element(w), ItemText.ElementColor(w, s.accent), type != null ? type.icon : null);
                ItemDetailPanel.ItemXp(body, screen, w.ItemLevel, w.ItemXp);
            }
            else if (item is ArmorInstance a)
            {
                ItemDetailPanel.Title(body, s, a, ItemText.Kind(a), null);
                ItemDetailPanel.ItemXp(body, screen, a.ItemLevel, a.ItemXp);
            }
        }

        private static string CapNote(int cap)
        {
            var run = RunManager.Active;
            if (run != null && run.HighestCleared < 1) return "Clear a tier to start upgrading: item level can't pass the highest tier cleared.";
            return "Upgrades go up to level " + cap + ", the highest tier cleared.";
        }

        // Mark, amount (red when short) and what the wallet holds.
        private static void CostRow(Transform body, UIStyleSO s, CurrencySO c, int amount, PlayerWallet wallet)
        {
            if (c == null) return;
            int have = wallet != null ? wallet.Amount(c) : 0;
            var row = UIKit.Node(body, "Cost_" + c.DisplayName);
            UIKit.HStack(row, 10f);
            UIKit.Size(row, height: s.bodySize + 6f);
            UIKit.Size(UIKit.Box(row, "Mark", s, c.color, small: true), 10f, 10f);
            UIKit.Size(UIKit.Text(row, "Amount", s, PlayerWallet.Abbreviate(amount) + " " + c.DisplayName, s.bodySize, have < amount ? s.negative : s.text,
                                  role: TextRole.Number), flexWidth: 1f);
            UIKit.Text(row, "Have", s, "have " + PlayerWallet.Abbreviate(have), s.smallSize, s.textMuted, TextAlignmentOptions.MidlineRight, role: TextRole.Number);
        }

        // Accent button; greyed and inert when off.
        private static void Button(Transform row, UIStyleSO s, string label, bool on, Action onClick)
        {
            var c = on ? s.accent : s.textFaint;
            var fill = UIKit.Box(row, "Button_" + label, s, on ? new Color(c.r, c.g, c.b, 0.2f) : s.tileEmpty, small: true);
            var border = UIKit.Outline(fill.rectTransform, s, on ? c : s.tileBorder, small: true);
            UIKit.HStack(fill, 0f, UIKit.Pad(16f, 16f, 5f, 5f), TextAnchor.MiddleCenter);
            UIKit.Size(fill, height: s.chipSize + 6f);
            var t = UIKit.Text(fill.transform, "Text", s, label, s.labelSize + 1f, c, TextAlignmentOptions.Center, heading: true);
            t.characterSpacing = 1f;
            if (!on) return;

            var tile = fill.gameObject.AddComponent<UITile>();
            tile.Setup(fill, border, null, fill.color, s.tileHover, border.color, s.accent);
            tile.LeftClick += _ => onClick?.Invoke();
        }
    }
}
