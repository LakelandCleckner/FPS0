using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using Combat.Affixes;
using Combat.Armor;
using Combat.Economy;
using Combat.Perks;
using Combat.Progression;
using Combat.Runs;
using Combat.Weapons;

namespace Combat.UI
{
    // Bench tab: the picked item's level now and next, what changes, the cost against the wallet, and Upgrade / Upgrade max.
    public class UpgradePanel : InventoryPanel
    {
        protected override void Build(InventoryScreen screen, RectTransform root)
        {
            var s = screen.Style;
            Surface(root, s);
            var area = UIKit.Stretch(UIKit.Node(root, "Area"));
            var body = UIKit.Scroll(area, s.gap, UIKit.Pad(s.padding + 4f, s.padding + 4f, s.padding, s.padding));

            var item = screen.Picked;
            if (screen.BenchMode == BenchMode.Rarity) { BuildRarity(screen, root, body, item); return; }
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

            Collect(screen, item, level, level + 1);
            ChangeRows(body, s, level + 1);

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
                Collect(screen, item, p.from, p.to);
                var card = UIDialog.Confirm(root, s, "Upgrade to level " + p.to + "?",
                                            ItemText.Name(item) + " goes from level " + p.from + " to " + p.to + " for " + ItemUpgrade.Describe(p, db) + ".\n" + ChangeText(),
                                            "Upgrade", s.accent, screen.ConfirmUpgrade, screen.CancelUpgrade);
                card.anchoredPosition = new Vector2(0f, -s.padding * 4f);
            }
        }

        // ------------------------------------------------------------------ rarity tab

        // Rarity now and next, then keep and raise or reroll, each with what it changes and its own price.
        private void BuildRarity(InventoryScreen screen, RectTransform root, RectTransform body, object item)
        {
            var s = screen.Style;
            var cap = ItemUpgrade.RarityCap();
            if (!ItemUpgrade.Read(item, out var rarity, out _))
            {
                Heading(body, s, "Rarity");
                UIKit.Text(body, "Hint", s, "Select an item to see what raising its rarity costs.", s.smallSize, s.textMuted, wrap: true);
                UIKit.Text(body, "Cap", s, RarityCapNote(cap), s.smallSize, s.textFaint, wrap: true);
                return;
            }

            Banner(body, screen, item);

            bool mythic = !ItemUpgrade.CanRaise(item);
            bool top = !mythic && rarity >= Rarity.Legendary;
            bool capped = !mythic && !top && rarity >= cap;
            Heading(body, s, "Rarity");
            var row = UIKit.Node(body, "Rarities");
            UIKit.HStack(row, 14f);
            UIKit.Size(row, height: s.titleSize + 8f);
            UIKit.Text(row, "Now", s, rarity.ToString(), s.titleSize - 6f, s.RarityColor(rarity), role: TextRole.Title);
            if (!mythic && !top && !capped)
            {
                UIKit.Text(row, "Arrow", s, "->", s.titleSize - 8f, s.textMuted);
                UIKit.Text(row, "Next", s, (rarity + 1).ToString(), s.titleSize - 6f, s.RarityColor(rarity + 1), role: TextRole.Title);
            }
            UIKit.Spacer(row);
            string note = mythic ? "Mythic items are unique and can't change rarity."
                : top ? "Legendary is the highest rarity the bench gives."
                : RarityCapNote(cap);
            UIKit.Text(body, "Cap", s, note, s.smallSize, capped ? s.negative : s.textFaint, wrap: true);
            if (mythic || top || capped) return;

            var eco = screen.Economy;
            if (eco == null || eco.currencies == null)
            {
                UIKit.Text(body, "Off", s, "Upgrades are off: the wallet has no economy settings.", s.smallSize, s.negative, wrap: true);
                return;
            }

            var keep = screen.RarityPlan(item, true);
            var reroll = screen.RarityPlan(item, false);
            var next = rarity + 1;
            CollectRaise(item, rarity, next);

            Heading(body, s, "Keep and raise");
            UIKit.Text(body, "About", s, "Keeps every roll. At " + next + ":", s.smallSize, s.textMuted, wrap: true);
            RaiseRows(body, screen, item);
            Option(body, screen, keep, item);

            Heading(body, s, "Reroll");
            UIKit.Text(body, "About", s, "Every perk and affix rerolls. At " + next + " it gets:", s.smallSize, s.textMuted, wrap: true);
            foreach (var line in RerollLines(item, next)) UIKit.Text(body, "Gets", s, line, s.smallSize, s.text, wrap: true);
            Option(body, screen, reroll, item);
            UIKit.Text(body, "Keep", s, "Item level and its progress are kept either way.", s.smallSize, s.textFaint, wrap: true);

            if (screen.PendingRarity.HasValue)
            {
                var p = screen.PendingRarity.Value;
                string what = p.keep ? ", keeping its rolls" : ", with every perk and affix rerolled";
                string lines = p.keep ? RaiseText() : string.Join("\n", RerollLines(item, p.to));
                var card = UIDialog.Confirm(root, s, "Raise to " + p.to + "?",
                                            ItemText.Name(item) + " becomes " + p.to + what + ", for " + ItemUpgrade.Describe(p, eco.currencies) + ". This can't be undone.\n" + lines,
                                            p.keep ? "Raise" : "Reroll", s.RarityColor(p.to), screen.ConfirmRarity, screen.CancelUpgrade);
                card.anchoredPosition = new Vector2(0f, -s.padding * 4f);
            }
        }

        // One way to raise rarity: its price against the wallet and its button.
        private static void Option(RectTransform body, InventoryScreen screen, ItemUpgrade.RarityPlan p, object item)
        {
            var s = screen.Style;
            var db = screen.Economy.currencies;
            string title = p.keep ? "Keep" : "Reroll";
            CostRow(body, s, db.gold, p.gold, screen.Wallet);
            if (p.coin != null && p.coins > 0) CostRow(body, s, p.coin, p.coins, screen.Wallet);
            var buttons = UIKit.Node(body, "Buttons_" + title);
            UIKit.HStack(buttons, s.gap, null, TextAnchor.MiddleLeft);
            UIKit.Size(buttons, height: s.chipSize + 10f);
            bool keep = p.keep;
            Button(buttons, s, keep ? "Raise to " + p.to : "Reroll at " + p.to, screen.CanAfford(p), () => screen.AskRarity(item, keep));
            UIKit.Spacer(buttons);
        }

        private static string RarityCapNote(Rarity cap)
        {
            if (cap <= Rarity.Common) return "Nothing above Common drops at your highest cleared tier yet, so the bench can't raise rarity.";
            return "Raises go up to " + cap + ", the best rarity that drops at your highest cleared tier.";
        }

        private readonly List<PerkRoll.Step> steps = new List<PerkRoll.Step>();
        private readonly List<KeyValuePair<AffixGroup, int>> slots = new List<KeyValuePair<AffixGroup, int>>();
        private readonly List<KeyValuePair<AffixGroup, int>> freshSlots = new List<KeyValuePair<AffixGroup, int>>();
        private static readonly string[] Numerals = { "I", "II", "III", "IV", "V" };

        // Keep and raise: perk tier ups and new columns, new affix slots, and affix values that follow rarity.
        private void CollectRaise(object item, Rarity from, Rarity to)
        {
            changes.Clear();
            ItemUpgrade.PerkSteps(item, to, steps);
            ItemUpgrade.AffixSlots(item, to, true, slots);
            if (item is WeaponInstance w) AffixChanges(w.Affixes, from, to, w.ItemLevel, w.ItemLevel);
            else if (item is ArmorInstance a) AffixChanges(a.Affixes, from, to, a.ItemLevel, a.ItemLevel);
        }

        private bool RaiseChangesNothing => steps.Count == 0 && slots.Count == 0 && changes.Count == 0;

        // Perk rows hover with the perk's description, like the chips.
        private void RaiseRows(RectTransform body, InventoryScreen screen, object item)
        {
            var s = screen.Style;
            if (RaiseChangesNothing)
            {
                UIKit.Text(body, "NoChange", s, "Nothing changes except the rarity.", s.smallSize, s.textFaint, wrap: true);
                return;
            }
            var ctx = screen.ContextFor(item);
            foreach (var st in steps)
            {
                if (st.from == null) { Row(body, s, st.label, "", "new perk (random)", true); continue; }
                Row(body, s, st.label, ItemText.PerkName(st.from), ItemText.PerkName(st.to), true, out var now, out var next);
                InfoHover.Attach(now, screen, ItemText.PerkName(st.from), s.accent, st.from, ctx);
                InfoHover.Attach(next, screen, ItemText.PerkName(st.to), s.accent, st.to, ctx);
            }
            foreach (var g in slots) Row(body, s, g.Key + " affixes", "", "+" + g.Value + " (random)", true);
            foreach (var c in changes) Row(body, s, c.label, c.now, c.next, c.good);
        }

        // The keep and raise rows as lines, for the confirm card.
        private string RaiseText()
        {
            if (RaiseChangesNothing) return "Nothing changes except the rarity.";
            var sb = new System.Text.StringBuilder();
            foreach (var st in steps)
            {
                sb.Append('\n').Append(st.label).Append("  ");
                if (st.from == null) sb.Append("new perk (random)");
                else sb.Append(ItemText.PerkName(st.from)).Append(" -> ").Append(ItemText.PerkName(st.to));
            }
            foreach (var g in slots) sb.Append('\n').Append(g.Key).Append(" affixes  +").Append(g.Value).Append(" (random)");
            foreach (var c in changes) sb.Append('\n').Append(c.label).Append("  ").Append(c.now).Append(" -> ").Append(c.next);
            return sb.ToString().TrimStart('\n');
        }

        // What a reroll gives at the new rarity: perk columns and their tier, then affixes per group.
        private List<string> RerollLines(object item, Rarity to)
        {
            var lines = new List<string>();
            int columns = ItemUpgrade.OpenColumns(item, to);
            int tier = Mathf.Clamp((int)to, 0, Numerals.Length - 1);
            if (columns > 0) lines.Add(columns + (columns == 1 ? " perk" : " perks") + " at tier " + Numerals[tier] + ", all random");
            ItemUpgrade.AffixSlots(item, to, false, freshSlots);
            if (freshSlots.Count > 0)
            {
                var sb = new System.Text.StringBuilder("Affixes: ");
                for (int i = 0; i < freshSlots.Count; i++) sb.Append(i > 0 ? ", " : "").Append(freshSlots[i].Key).Append(' ').Append(freshSlots[i].Value);
                lines.Add(sb.ToString());
            }
            if (lines.Count == 0) lines.Add("No perks or affixes roll on this item.");
            return lines;
        }

        // ------------------------------------------------------------------ changes

        private struct Change
        {
            public string label, now, next;
            public bool good;
        }

        private readonly List<Change> changes = new List<Change>();

        // Weapon stat-sheet rows and affix values that differ between the two levels.
        private void Collect(InventoryScreen screen, object item, int from, int to)
        {
            changes.Clear();
            if (item is WeaponInstance w)
            {
                var sheet = screen.WeaponStatSheet;
                var now = screen.PreviewFor(w);
                var next = screen.LevelPreviewFor(w, to);
                if (sheet != null && now.IsBuilt && next.IsBuilt)
                    foreach (var g in sheet.groups)
                        foreach (var e in g.entries)
                        {
                            if (e == null || e.stat == null) continue;
                            float v0 = now.Get(e.stat).Final, v1 = next.Get(e.stat).Final;
                            string t0 = StatFormat.Value(e, v0), t1 = StatFormat.Value(e, v1);
                            if (t0 == t1) continue;
                            changes.Add(new Change { label = e.Label, now = t0, next = t1, good = v1 > v0 != e.LowerIsBetter });
                        }
                AffixChanges(w.Affixes, w.Rarity, w.Rarity, from, to);
            }
            else if (item is ArmorInstance piece) AffixChanges(piece.Affixes, piece.Rarity, piece.Rarity, from, to);
        }

        // Affix values that differ between two rarities or item levels.
        private void AffixChanges(IReadOnlyList<AffixRoll> rolls, Rarity r0, Rarity r1, int from, int to)
        {
            if (rolls == null) return;
            foreach (var roll in rolls)
            {
                if (roll == null || roll.affix == null) continue;
                var e0 = roll.affix.Entry(roll.Value(r0, from));
                var e1 = roll.affix.Entry(roll.Value(r1, to));
                string t0 = ItemText.Amount(e0), t1 = ItemText.Amount(e1);
                if (t0 == t1 || e1 == null || e1.stat == null) continue;
                changes.Add(new Change { label = ItemText.StatName(e1.stat) + " (affix)", now = t0, next = t1, good = e1.value > e0.value != e1.stat.lowerIsBetter });
            }
        }

        private void ChangeRows(RectTransform body, UIStyleSO s, int to)
        {
            Heading(body, s, "At level " + to);
            if (changes.Count == 0)
            {
                UIKit.Text(body, "NoChange", s, "Nothing on this item scales with item level.", s.smallSize, s.textFaint, wrap: true);
                return;
            }
            foreach (var c in changes) Row(body, s, c.label, c.now, c.next, c.good);
        }

        // Label, then now -> next; with no now, just the next value.
        private static void Row(RectTransform body, UIStyleSO s, string label, string now, string next, bool good)
            => Row(body, s, label, now, next, good, out _, out _);

        private static void Row(RectTransform body, UIStyleSO s, string label, string now, string next, bool good, out TMP_Text nowText, out TMP_Text nextText)
        {
            nowText = null;
            var row = UIKit.Node(body, "Change_" + label);
            UIKit.HStack(row, 10f);
            UIKit.Size(row, height: s.bodySize + 6f);
            UIKit.Size(UIKit.Text(row, "Label", s, label, s.smallSize, s.textMuted), flexWidth: 1f);
            if (!string.IsNullOrEmpty(now))
            {
                nowText = UIKit.Text(row, "Now", s, now, s.bodySize - 1f, s.textMuted, TextAlignmentOptions.MidlineRight, role: TextRole.Number);
                UIKit.Text(row, "Arrow", s, "->", s.smallSize, s.textFaint);
            }
            nextText = UIKit.Text(row, "Next", s, next, s.bodySize - 1f, good ? s.positive : s.negative, TextAlignmentOptions.MidlineRight, role: TextRole.Number);
        }

        // One line per change, for the confirm card.
        private string ChangeText()
        {
            if (changes.Count == 0) return "Nothing on this item scales with item level.";
            var sb = new System.Text.StringBuilder();
            foreach (var c in changes) sb.Append('\n').Append(c.label).Append("  ").Append(c.now).Append(" -> ").Append(c.next);
            return sb.ToString().TrimStart('\n');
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
