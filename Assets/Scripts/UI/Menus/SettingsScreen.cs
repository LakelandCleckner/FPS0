using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Combat.Runs;

namespace Combat.UI
{
    // Every player setting by tab, with search, a filter for what the player changed, a note on each, and reset.
    // Changes work right away but are only kept with Apply; closing puts the others back.
    // Any full-screen menu can open it: rows come from GameSettings.All, and the menu calls Tick while it is open.
    public sealed class SettingsScreen
    {
        private const float Side = 60f;
        private const float HeaderHeight = 60f;
        private const float TabsHeight = 54f;
        private const float FooterHeight = 50f;
        // Share of the width the rows take; the note on the picked setting has the rest
        private const float RowsShare = 0.68f;
        // How many unapplied settings the warning names
        private const int NamesInWarning = 5;
        // More choices than this are only counted in the note
        private const int ChoicesInNote = 8;
        private const float PreviewHeight = 200f;
        // How dark the game behind is, and how dark while the picked setting changes the picture
        private const float ShadeAlpha = 0.97f;
        private const float PictureShadeAlpha = 0.45f;
        private static float NormalShade => GameSettings.SolidMenuBackground.Value ? 1f : ShadeAlpha;
        private const float ShadeFadePerSecond = 4f;
        // A new display that isn't kept goes back after this long, in case the player can't see it
        private const float DisplayTrySeconds = 15f;

        private UIStyleSO style;
        private PlayerInputRouter input;
        private Action onClosed;

        private RectTransform root;
        private CanvasGroup page;
        private Image shade;
        private RectTransform rowsArea, help, hints;
        private readonly MenuDialog dialog = new MenuDialog();
        private readonly KeyListener listener = new KeyListener();
        private readonly ColorPicker picker = new ColorPicker();
        private readonly ChoiceList choices = new ChoiceList();
        private readonly List<SettingRow> rows = new List<SettingRow>();
        private readonly List<UITile> tabTiles = new List<UITile>();
        private readonly List<TMP_Text> tabTexts = new List<TMP_Text>();
        private SettingsTab[] tabs;
        private UITile onlyChangedTile, resetTile, applyTile, backTile;
        private CanvasGroup applyFade;
        private TMP_Text onlyChangedText, unappliedText;
        private TMP_InputField search;
        private SettingRow picked;

        private SettingsTab tab = SettingsTab.Gameplay;
        private bool onlyChanged;
        private bool wasTyping;
        // What the note on the picked setting was written for
        private bool helpApplied;
        // Trying out a new display
        private bool tryingDisplay;
        private float displayTryLeft;

        public bool IsOpen => root != null;
        // Search and the changed-only filter list settings from every tab.
        private bool AllTabs => onlyChanged || !string.IsNullOrWhiteSpace(search.text);
        private bool Typing => search.isFocused || rows.Any(r => r.Typing);

        // ------------------------------------------------------------------ open and close

        public void Open(RectTransform parent, UIStyleSO style, PlayerInputRouter input, Action onClosed)
        {
            if (IsOpen) return;
            this.style = style;
            this.input = input;
            this.onClosed = onClosed;
            onlyChanged = false;
            wasTyping = false;
            tabs = GameSettings.All.Select(s => s.Tab).Distinct().ToArray();
            if (Array.IndexOf(tabs, tab) < 0) tab = tabs[0];
            GameSettings.HoldChanges();
            Build(parent);
            Fill();
            ShowUnapplied();
            foreach (var s in GameSettings.All) s.Changed += SettingChanged;
            foreach (var k in GameSettings.Keys) k.Changed += KeyChanged;
            foreach (var b in GameSettings.Buttons) b.Changed += KeyChanged;
            GameSettings.ButtonNaming.Changed += NamesChanged;
            ActiveDevice.Changed += NamesChanged;
            MenuParts.Focus(rows[0]);
        }

        // Changes that weren't applied are put back. The player leaves through AskLeave, which warns first.
        public void Close()
        {
            if (!IsOpen) return;
            foreach (var s in GameSettings.All) s.Changed -= SettingChanged;
            foreach (var k in GameSettings.Keys) k.Changed -= KeyChanged;
            foreach (var b in GameSettings.Buttons) b.Changed -= KeyChanged;
            GameSettings.ButtonNaming.Changed -= NamesChanged;
            ActiveDevice.Changed -= NamesChanged;
            GameSettings.StopHoldingChanges();
            if (tryingDisplay) DisplaySettings.Show();
            tryingDisplay = false;
            listener.Close();
            choices.Close();
            picker.Close();
            dialog.Close();
            MenuParts.ClearFocus();
            rows.Clear();
            tabTiles.Clear();
            tabTexts.Clear();
            picked = null;
            root.gameObject.SetActive(false);
            UIKit.Destroy(root.gameObject);
            root = null;
            onClosed?.Invoke();
        }

        // ------------------------------------------------------------------ input

        // The menu that opened it calls this every frame.
        public void Tick()
        {
            FadeShade();
            if (tryingDisplay) CountDownDisplay();
            if (!IsOpen) return;
            if (listener.IsOpen) { listener.Tick(); return; }
            if (picker.IsOpen) { picker.Tick(input); return; }
            if (choices.IsOpen) { choices.Tick(input); return; }
            // A text field may end its own typing before this runs, so the last frame counts too
            bool typing = Typing;
            bool keysTaken = typing || wasTyping;
            wasTyping = typing;

            var ui = input.UI;
            if (keysTaken)
            {
                if (ui.Cancel.WasPressedThisFrame()) StopTyping();
                return;
            }
            if (ui.Cancel.WasPressedThisFrame())
            {
                if (dialog.IsOpen) dialog.Cancel();
                else AskLeave();
                return;
            }
            if (dialog.IsOpen) { MenuParts.KeepFocus(input, dialog.First); return; }

            if (ui.PrevTab.WasPressedThisFrame()) ShowTab(-1);
            else if (ui.NextTab.WasPressedThisFrame()) ShowTab(1);
            else if (ui.Store.WasPressedThisFrame()) ToggleOnlyChanged();
            else if (ui.Delete.WasPressedThisFrame() && picked != null) picked.Setting.Reset();
            else if (ui.Compare.WasPressedThisFrame()) Apply(null);
            MenuParts.KeepFocus(input, picked != null ? (Component)picked : backTile);
        }

        private void StopTyping()
        {
            if (search.isFocused) search.DeactivateInputField();
            foreach (var r in rows) r.EndTyping();
            MenuParts.ClearFocus();
        }

        private void ShowTab(int by)
        {
            int at = Array.IndexOf(tabs, tab);
            // From a search, the first press goes back to the tab that was open
            ShowTab(AllTabs ? tab : tabs[(at + by + tabs.Length) % tabs.Length]);
        }

        private void ShowTab(SettingsTab next)
        {
            tab = next;
            onlyChanged = false;
            search.SetTextWithoutNotify("");
            Fill();
            if (rows.Count > 0) MenuParts.Focus(rows[0]);
        }

        private void ToggleOnlyChanged()
        {
            onlyChanged = !onlyChanged;
            Fill();
            MenuParts.Focus(rows.Count > 0 ? (Component)rows[0] : backTile);
        }

        private void AskReset(UITile from)
        {
            dialog.Show(root, page, style, $"Reset {TabName(tab)}?", "Every setting on this tab goes back to its default. Apply afterwards to keep it that way.", "Reset", style.accent,
                        () => GameSettings.ResetTab(tab), from);
        }

        // ------------------------------------------------------------------ apply

        // Every tab at once. A new display is tried out first. Then runs once nothing is left to ask.
        private void Apply(Action then)
        {
            if (DisplaySettings.Waiting) TryDisplay(then);
            else FinishApply(then);
        }

        private void FinishApply(Action then)
        {
            bool newSystem = !GameSettings.GraphicsSystem.IsApplied;
            GameSettings.ApplyChanges();
            foreach (var r in rows) r.Refresh();
            ShowUnapplied();
            if (picked != null) ShowHelp(picked.Setting);
            if (newSystem && GraphicsApiSetting.CanRestart && GraphicsApiSetting.NeedsRestart) AskRestart(then);
            else then?.Invoke();
        }

        private void TryDisplay(Action then)
        {
            DisplaySettings.Show();
            tryingDisplay = true;
            displayTryLeft = DisplayTrySeconds;
            dialog.Show(root, page, style, "Keep this display?", DisplayTryText(), "Keep", style.accent, () => EndDisplayTry(true, then),
                        ReturnTo, "Go back", onCancel: () => EndDisplayTry(false, then));
        }

        // Runs while the question is up; no answer means the player may not see it.
        private void CountDownDisplay()
        {
            // Switching the display can freeze a frame for seconds, which shouldn't count
            displayTryLeft -= Mathf.Min(Time.unscaledDeltaTime, 0.25f);
            if (displayTryLeft > 0f) dialog.Body = DisplayTryText();
            else dialog.Cancel();
        }

        private string DisplayTryText() => $"It goes back to how it was in {Mathf.CeilToInt(displayTryLeft)} seconds.";

        private void EndDisplayTry(bool keep, Action then)
        {
            tryingDisplay = false;
            if (!keep) DisplaySettings.GoBack();
            // The other changes are applied either way, but after going back the player stays here
            FinishApply(keep ? then : null);
        }

        private void AskRestart(Action then)
        {
            var run = RunManager.Active;
            string lost = run != null && run.InRun ? " This run ends and can't be continued, but you keep the items and Gold you picked up." : "";
            dialog.Show(root, page, style, "Restart the game now?", $"{GameSettings.GraphicsSystem.ShownLabel} is used from the next start.{lost}", "Restart", style.accent,
                        GraphicsApiSetting.Restart, ReturnTo, "Later", onCancel: then);
        }

        private Component ReturnTo => picked != null ? (Component)picked : backTile;

        private void AskLeave()
        {
            var names = GameSettings.Unapplied.Select(s => s.Name).ToList();
            if (names.Count == 0) { Close(); return; }
            string list = string.Join(", ", names.Take(NamesInWarning));
            if (names.Count > NamesInWarning) list += $" and {names.Count - NamesInWarning} more";
            dialog.Show(root, page, style, "Apply your changes?", $"Not applied yet: {list}. Discard puts everything back to how it was.", "Apply", style.accent,
                        () => Apply(Close), ReturnTo, "Keep editing", "Discard", Close);
        }

        private void SettingChanged()
        {
            ShowUnapplied();
            if (picked != null && (picked.Setting.IsApplied != helpApplied || ColorSets.Uses(picked.Setting))) ShowHelp(picked.Setting);
        }

        private void ShowUnapplied()
        {
            int n = GameSettings.Unapplied.Count();
            unappliedText.text = n == 0 ? "" : n == 1 ? "1 change not applied" : $"{n} changes not applied";
            applyFade.alpha = n > 0 ? 1f : 0.4f;
            if (applyTile.interactable == n > 0) return;
            applyTile.interactable = n > 0;
            LinkRows();
        }

        // ------------------------------------------------------------------ rows

        private void Fill()
        {
            bool all = AllTabs;
            for (int i = 0; i < tabs.Length; i++)
            {
                bool on = !all && tabs[i] == tab;
                tabTiles[i].SetSelected(on);
                tabTexts[i].color = on ? style.text : style.textMuted;
            }
            onlyChangedText.text = onlyChanged ? "Showing only what I changed" : "Show only what I changed";
            onlyChangedText.color = onlyChanged ? style.accent : style.textMuted;
            resetTile.gameObject.SetActive(!all);

            rows.Clear();
            picked = null;
            Clear(rowsArea);
            var list = UIKit.Scroll(rowsArea, 4f, UIKit.Pad(0f, 14f, 0f, 0f));

            string heading = null;
            foreach (var s in GameSettings.All)
            {
                if (!Shows(s, all)) continue;
                string next = all ? $"{TabName(s.Tab)}, {s.Group}" : s.Group;
                if (next != heading)
                {
                    if (heading != null) UIKit.Size(UIKit.Node(list, "Gap"), height: 14f);
                    var h = UIKit.Text(list, "Heading_" + next, style, next, MenuParts.SmallSize, style.accent, heading: true);
                    UIKit.Size(h, height: 34f);
                    heading = next;
                }
                var row = SettingRow.Make(list, style, s);
                row.HoverChanged += (t, on) => { if (on) Pick((SettingRow)t); };
                row.KeyPicked += (r, slot) => listener.Open(root, page, r, slot);
                row.ListAsked += OpenChoices;
                rows.Add(row);
            }
            if (rows.Count == 0)
                UIKit.Text(list, "None", style, !string.IsNullOrWhiteSpace(search.text) ? "No setting matches." : "You have not changed any settings.",
                           MenuParts.TextSize, style.textMuted);
            LinkRows();
            // Laid out now, so focusing a row doesn't scroll to where it was before layout
            LayoutRebuilder.ForceRebuildLayoutImmediate(list);
            if (rows.Count > 0) Pick(rows[0]);
            else Clear(help);
        }

        // A color setting's list ends with the way to the color picker.
        private void OpenChoices(SettingRow row)
        {
            Action pickColor = null;
            if (row.Setting is ColorSetting) pickColor = () => picker.Open(rowsArea, page, style, row, () => ShowHelp(row.Setting));
            choices.Open(root, style, row, pickColor);
        }

        private bool Shows(GameSetting s, bool all)
        {
            if (!all) return s.Tab == tab;
            if (onlyChanged && s.IsDefault) return false;
            string words = search.text.Trim();
            return words.Length == 0 || $"{s.Name} {s.Group} {TabName(s.Tab)}".IndexOf(words, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        // Up and down go through the rows, then to the buttons under them.
        private void LinkRows()
        {
            Selectable under = resetTile.gameObject.activeSelf ? resetTile : backTile;
            for (int i = 0; i < rows.Count; i++)
                Link(rows[i], up: i > 0 ? rows[i - 1] : null, down: i < rows.Count - 1 ? rows[i + 1] : under);
            var last = rows.Count > 0 ? rows[rows.Count - 1] : null;
            var reset = resetTile.gameObject.activeSelf ? resetTile : null;
            var apply = applyTile.interactable ? applyTile : null;
            Link(resetTile, up: last, right: apply != null ? apply : backTile);
            Link(applyTile, up: last, left: reset, right: backTile);
            Link(backTile, up: last, left: apply != null ? apply : reset);
        }

        internal static void Link(Selectable s, Selectable up = null, Selectable down = null, Selectable left = null, Selectable right = null)
            => s.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnUp = up, selectOnDown = down, selectOnLeft = left, selectOnRight = right };

        private void Pick(SettingRow row)
        {
            // The pointer took over, so the row the keys were on goes dark
            if (!Typing) MenuParts.ClearFocusUnless(row);
            if (picked == row) return;
            picked = row;
            ShowHelp(row.Setting);
        }

        // Clears the view of the game while the picked setting changes how it looks.
        private void FadeShade()
        {
            bool picture = picked != null && ChangesGame(picked.Setting);
            var color = shade.color;
            float step = GameSettings.MenuAnimations.Value ? ShadeFadePerSecond * Time.unscaledDeltaTime : 1f;
            color.a = Mathf.MoveTowards(color.a, picture ? PictureShadeAlpha : NormalShade, step);
            shade.color = color;
        }

        // The crosshair and the color sets have a preview instead.
        private static bool ChangesGame(GameSetting s) =>
            s.Tab == SettingsTab.Graphics && s.Group != GameSettings.DisplayGroup ||
            s.Tab == SettingsTab.Interface && s != GameSettings.MenuSize && !CrosshairLook.InPreview(s) ||
            s == GameSettings.WorldFilter || s == GameSettings.WorldFilterStrength || s == GameSettings.EnemyOutline;

        private void ShowHelp(GameSetting s)
        {
            Clear(help);
            help.anchoredPosition = Vector2.zero;
            helpApplied = s.IsApplied;
            UIKit.Text(help, "Name", style, s.Name, 30f, style.text, wrap: true, role: TextRole.Title);
            if (s.Note.Length > 0) UIKit.Text(help, "Note", style, s.Note, MenuParts.TextSize, style.text, wrap: true);
            if (s is KeySetting key) KeyHelp(key);
            if (s is ButtonSetting button) ButtonHelp(button);
            if (s is ColorSetting) ColorHelp();
            if (CrosshairLook.InPreview(s)) CrosshairLook.Preview(help, PreviewHeight);
            if (ColorSets.Uses(s)) ColorPreview.Show(help, style, ColorSets.IsCustomColor(s));
            UIKit.Size(UIKit.Node(help, "Gap"), height: 8f);
            if (!helpApplied) MenuParts.StatRow(help, style, "Before this change", s.AppliedLabel);
            MenuParts.StatRow(help, style, "Default", s.DefaultLabel);
            if (s is NumberSetting n) MenuParts.StatRow(help, style, "Range", n.RangeLabel);
            if (!(s is IChoiceSetting c)) return;
            UIKit.Size(UIKit.Node(help, "Gap"), height: 8f);
            if (c.Labels.Count > ChoicesInNote) { MenuParts.StatRow(help, style, "Choices", c.Labels.Count.ToString()); return; }
            UIKit.Text(help, "Choices", style, "Choices", MenuParts.SmallSize, style.textMuted);
            foreach (var label in c.Labels) UIKit.Text(help, "Choice_" + label, style, label, MenuParts.TextSize, style.text);
        }

        private void KeyHelp(KeySetting key)
        {
            UIKit.Text(help, "HowTo", style, "Pick a box, then press the new key or mouse button. The second box is for a spare key. Delete or a right click clears a box, and Escape cancels.",
                       MenuParts.TextSize, style.textMuted, wrap: true);
            for (int slot = 0; slot < KeySetting.Slots; slot++)
            {
                string path = key.ShownValue[slot];
                var others = key.AlsoUsedBy(path);
                if (others.Count > 0)
                    UIKit.Text(help, "Clash_" + slot, style, $"{KeyNames.Of(path)} is also used for: {string.Join(", ", others)}.", MenuParts.TextSize, style.negative, wrap: true);
            }
        }

        private void ButtonHelp(ButtonSetting button)
        {
            string pick = ActiveDevice.UsingController ? ButtonNames.Of(input.UI.Submit) : "Enter";
            UIKit.Text(help, "HowTo", style, $"Press {pick} or click the box, then press the new controller button. Without one it stays as it was after a few seconds. On a keyboard, Delete clears it and Escape cancels.",
                       MenuParts.TextSize, style.textMuted, wrap: true);
            var others = button.AlsoUsed();
            if (others.Count > 0)
                UIKit.Text(help, "Clash", style, $"{button.ShownLabel} is also used for: {string.Join(", ", others)}.", MenuParts.TextSize, style.negative, wrap: true);
        }

        private void ColorHelp()
        {
            UIKit.Text(help, "HowTo", style, $"The list has the named colors. {ChoiceList.OtherColor} at its end is for any other one.",
                       MenuParts.TextSize, style.textMuted, wrap: true);
        }

        private void KeyChanged()
        {
            FillHints();
            if (picked != null && (picked.Setting is KeySetting || picked.Setting is ButtonSetting)) ShowHelp(picked.Setting);
        }

        // Another device, or other names for the controller's buttons.
        private void NamesChanged()
        {
            foreach (var r in rows) r.Refresh();
            KeyChanged();
        }

        private void FillHints()
        {
            Clear(hints);
            var ui = input.UI;
            MenuParts.Hint(hints, style, KeyNames.Of(ui.PrevTab, "Q") + " / " + KeyNames.Of(ui.NextTab, "E"), "Tabs");
            MenuParts.Hint(hints, style, KeyNames.Of(ui.Delete, "X"), "Reset setting");
            MenuParts.Hint(hints, style, KeyNames.Of(ui.Store, "V"), "Only what I changed");
            MenuParts.Hint(hints, style, KeyNames.Of(ui.Compare, "C"), "Apply");
            MenuParts.Hint(hints, style, KeyNames.Of(ui.Cancel, "Escape"), "Back");
        }

        // ------------------------------------------------------------------ building

        private void Build(RectTransform parent)
        {
            var s = style;
            root = UIKit.Stretch(UIKit.Node(parent, "Settings"));
            shade = UIKit.Solid(root, "Shade", new Color(s.backdrop.r, s.backdrop.g, s.backdrop.b, NormalShade));
            shade.raycastTarget = true;
            UIKit.Stretch(shade.rectTransform);
            var body = UIKit.Stretch(UIKit.Node(root, "Page"), Side, 40f, Side, 28f);
            page = body.gameObject.AddComponent<CanvasGroup>();

            var header = Strip(body, "Header", 0f, HeaderHeight);
            UIKit.HStack(header, 18f);
            UIKit.Text(header, "Title", s, "Settings", MenuParts.TitleSize, s.text, role: TextRole.Title);
            UIKit.Spacer(header);
            onlyChangedTile = Flat(header, "OnlyChanged", 340f, MenuParts.TextSize, false, out onlyChangedText);
            onlyChangedTile.LeftClick += _ => ToggleOnlyChanged();
            search = MenuParts.Field(header, s, "Search settings", TextAlignmentOptions.MidlineLeft);
            // The field asks for room to fit its text, so this has to outrank it
            UIKit.Size(search, 340f, 46f).layoutPriority = 2;
            search.onValueChanged.AddListener(_ => Fill());

            var bar = Strip(body, "Tabs", HeaderHeight + 14f, TabsHeight);
            UIKit.HStack(bar, 6f);
            var line = UIKit.Solid(bar, "Line", s.divider);
            UIKit.Anchor(line.rectTransform, Vector2.zero, new Vector2(1f, 0f), Vector2.zero, new Vector2(0f, 1f));
            UIKit.Ignore(line);
            foreach (var t in tabs)
            {
                var target = t;
                var tile = Flat(bar, "Tab_" + t, -1f, MenuParts.TextSize, true, out var text);
                text.text = TabName(t);
                tile.LeftClick += _ => ShowTab(target);
                tabTiles.Add(tile);
                tabTexts.Add(text);
            }

            float top = HeaderHeight + 14f + TabsHeight + 22f, bottom = FooterHeight + 22f;
            rowsArea = UIKit.Node(body, "Rows");
            UIKit.Anchor(rowsArea, Vector2.zero, new Vector2(RowsShare, 1f), new Vector2(0f, bottom), new Vector2(0f, -top));

            var box = UIKit.Box(body, "Help", s, s.panel, true, s.panelBorder);
            UIKit.Anchor(box.rectTransform, new Vector2(RowsShare, 0f), Vector2.one, new Vector2(28f, bottom), new Vector2(0f, -top));
            // Scrolls, because a long note at a large text size doesn't fit
            help = UIKit.Scroll(UIKit.Stretch(UIKit.Node(box.transform, "Text"), 30f, 28f, 30f, 28f), 10f);

            var foot = UIKit.Node(body, "Foot");
            UIKit.Anchor(foot, Vector2.zero, new Vector2(1f, 0f), Vector2.zero, new Vector2(0f, FooterHeight));
            UIKit.HStack(foot, 26f);
            hints = UIKit.Node(foot, "Hints");
            UIKit.HStack(hints, 26f);
            FillHints();
            UIKit.Spacer(foot);
            unappliedText = UIKit.Text(foot, "Unapplied", s, "", MenuParts.SmallSize, s.accent);
            resetTile = MenuParts.Button(foot, s, "Reset this tab", false);
            resetTile.LeftClick += AskReset;
            applyTile = MenuParts.Button(foot, s, "Apply", true);
            applyTile.LeftClick += _ => Apply(null);
            applyFade = applyTile.gameObject.AddComponent<CanvasGroup>();
            backTile = MenuParts.Button(foot, s, "Back", false);
            backTile.LeftClick += _ => AskLeave();
        }

        // Full-width strip hanging from the top.
        private static RectTransform Strip(RectTransform parent, string name, float top, float height)
        {
            var rt = UIKit.Node(parent, name);
            return UIKit.Anchor(rt, new Vector2(0f, 1f), Vector2.one, new Vector2(0f, -top - height), new Vector2(0f, -top));
        }

        // Text the mouse can click, with a line under it while selected. Keys reach it through its own shortcut.
        private UITile Flat(Transform parent, string name, float width, float size, bool heading, out TMP_Text text)
        {
            var s = style;
            var fill = UIKit.Solid(parent, name, Color.clear);
            UIKit.HStack(fill, 0f, UIKit.Pad(20f, 20f, 8f, 8f), TextAnchor.MiddleCenter);
            UIKit.Size(fill, width, 46f);
            text = UIKit.Text(fill.transform, "Text", s, "", size, heading ? s.text : s.textMuted, TextAlignmentOptions.Center, role: heading ? TextRole.Title : TextRole.Body);
            var mark = UIKit.Solid(fill.transform, "Mark", s.accent);
            UIKit.Anchor(mark.rectTransform, Vector2.zero, new Vector2(1f, 0f), Vector2.zero, new Vector2(0f, 3f));
            UIKit.Ignore(mark);
            var tile = fill.gameObject.AddComponent<UITile>();
            tile.Setup(fill, null, mark, Color.clear, new Color(1f, 1f, 1f, 0.05f), Color.clear, s.accent);
            tile.navigation = new Navigation { mode = Navigation.Mode.None };
            return tile;
        }

        private static void Clear(Transform parent) => MenuParts.Clear(parent);

        private static string TabName(SettingsTab t) => t == SettingsTab.KeyBindings ? "Key Bindings" : t.ToString();
    }
}
