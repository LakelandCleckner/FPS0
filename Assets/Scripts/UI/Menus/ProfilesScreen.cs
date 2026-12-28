using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Combat.Saving;

namespace Combat.UI
{
    // Every profile, last played first: play, rename, copy, delete, search and new. The main menu opens it and calls Tick while it is open.
    public sealed class ProfilesScreen
    {
        public const int LongestName = 24;

        private const float Side = 120f;
        private const float Width = 1280f;
        private const float HeaderHeight = 60f;
        private const float NewHeight = 64f;
        private const float RowHeight = 92f;
        private const float RowGap = 10f;
        private const string CopySuffix = " copy";

        private UIStyleSO style;
        private PlayerInputRouter input;
        private Action onClosed;
        private Action<int> play;

        private RectTransform root;
        private CanvasGroup page;
        private ProfileList profiles;
        private readonly List<ProfileFacts> shown = new List<ProfileFacts>();
        private readonly MenuDialog dialog = new MenuDialog();
        private RowList list;
        private RectTransform hints;
        private UITile newTile;
        private TMP_InputField search;
        private TMP_Text note;
        private bool wasTyping;
        // The frame a dialog was last up, whose key press must not also reach the list
        private int dialogFrame;

        public bool IsOpen => root != null;
        private ProfileFacts Picked => list.Picked >= 0 ? shown[list.Picked] : null;

        // ------------------------------------------------------------------ open and close

        // play gets the slot to start; the screen stays open until the scene changes.
        public void Open(RectTransform parent, UIStyleSO style, PlayerInputRouter input, Action<int> play, Action onClosed)
        {
            if (IsOpen) return;
            this.style = style;
            this.input = input;
            this.play = play;
            this.onClosed = onClosed;
            wasTyping = false;
            dialogFrame = -1;
            profiles = new ProfileList();
            profiles.Begin();
            Build(parent);
            Fill(0);
            ActiveDevice.Changed += FillHints;
            MenuParts.Focus(SaveFiles.LastPlayed() > 0 ? (Component)list : newTile);
        }

        public void Close()
        {
            if (!IsOpen) return;
            ActiveDevice.Changed -= FillHints;
            profiles.Stop();
            dialog.Close();
            MenuParts.ClearFocus();
            shown.Clear();
            root.gameObject.SetActive(false);
            UIKit.Destroy(root.gameObject);
            root = null;
            onClosed?.Invoke();
        }

        // ------------------------------------------------------------------ input

        public void Tick()
        {
            if (profiles.Update()) FillKeeping(Picked);
            if (dialog.IsOpen)
            {
                dialogFrame = Time.frameCount;
                if (input.UI.Cancel.WasPressedThisFrame()) dialog.Cancel();
                else MenuParts.KeepFocus(input, dialog.First);
                return;
            }
            // The field may end its own typing before this runs, so the last frame counts too
            bool keysTaken = search.isFocused || wasTyping;
            wasTyping = search.isFocused;
            var ui = input.UI;
            if (keysTaken)
            {
                if (!ui.Cancel.WasPressedThisFrame()) return;
                search.DeactivateInputField();
                MenuParts.Focus(list);
                return;
            }
            if (ui.Cancel.WasPressedThisFrame()) { Close(); return; }

            list.Tick();
            if (list.Picked >= 0 && list.ShowPicked)
            {
                if (ui.Store.WasPressedThisFrame()) Act(list.Picked, ProfileAction.Rename);
                else if (ui.Compare.WasPressedThisFrame()) Act(list.Picked, ProfileAction.Copy);
                else if (ui.Delete.WasPressedThisFrame()) Act(list.Picked, ProfileAction.Delete);
            }
            MenuParts.KeepFocus(input, list);
        }

        // ------------------------------------------------------------------ actions

        private void Act(int index, ProfileAction action)
        {
            if (index < 0 || index >= shown.Count || dialog.IsOpen || dialogFrame == Time.frameCount) return;
            list.Pick(index, show: false);
            var p = shown[index];
            if (action == ProfileAction.Delete) { AskDelete(p); return; }
            if (!p.Playable) return;
            if (action == ProfileAction.Play) play(p.Slot);
            else if (action == ProfileAction.Rename) AskRename(p);
            else Copy(p);
        }

        private void AskNew()
        {
            if (dialog.IsOpen || dialogFrame == Time.frameCount) return;
            int slot = SaveFiles.NextNumber();
            dialog.ShowName(root, page, style, "New profile", profiles.FreeName(slot), LongestName, Allowed, "Start", newTile, name =>
            {
                SaveFiles.StartNew(slot, name);
                play(slot);
            });
        }

        private void AskRename(ProfileFacts p)
        {
            dialog.ShowName(root, page, style, "Rename profile", p.Name, LongestName, Allowed, "Rename", list, name =>
            {
                if (name == p.Name) return;
                if (!SaveFiles.Rename(p.Slot, name)) { Say("The profile couldn't be renamed."); return; }
                Changed(p.Slot);
            });
        }

        private void Copy(ProfileFacts p)
        {
            string name = p.Name;
            if (name.Length + CopySuffix.Length > LongestName) name = name.Substring(0, LongestName - CopySuffix.Length).TrimEnd();
            int slot = SaveFiles.NextNumber();
            if (!SaveFiles.Copy(p.Slot, slot, name + CopySuffix)) { Say("The profile couldn't be copied."); return; }
            Changed(slot);
        }

        private void AskDelete(ProfileFacts p)
        {
            dialog.Show(root, page, style, "Delete this profile?", $"{p.Name} leaves this list. Its save is kept in the Deleted folder, next to the other saves.",
                "Delete", style.negative, () =>
                {
                    int at = list.Picked;
                    if (!SaveFiles.Delete(p.Slot)) { Say("The profile couldn't be deleted."); return; }
                    profiles.Refresh(p.Slot);
                    Fill(at);
                }, list);
        }

        // Shows a slot that was changed or made, and picks it.
        private void Changed(int slot)
        {
            profiles.Refresh(slot);
            Filter();
            list.Fill(shown.Count, 0);
            int at = shown.FindIndex(p => p.Slot == slot);
            if (at >= 0) list.Pick(at);
            ShowNote();
        }

        // ------------------------------------------------------------------ list

        private void Filter()
        {
            string words = search.text.Trim();
            shown.Clear();
            foreach (var p in profiles.All)
                if (words.Length == 0 || p.Name.IndexOf(words, StringComparison.OrdinalIgnoreCase) >= 0) shown.Add(p);
        }

        private void Fill(int picked)
        {
            Filter();
            list.Fill(shown.Count, picked);
            ShowNote();
        }

        // Profiles still coming in don't move the choice to another one. The first row stays the first until the player moves.
        private void FillKeeping(ProfileFacts before)
        {
            bool first = list.Picked <= 0;
            Filter();
            list.Fill(shown.Count, first ? 0 : Mathf.Max(0, shown.IndexOf(before)));
            ShowNote();
        }

        private void ShowNote()
        {
            int all = profiles.All.Count;
            note.color = style.textMuted;
            note.text = profiles.Reading ? "Reading saves"
                      : all == 0 ? "No profiles yet"
                      : shown.Count == 0 ? "No profile has that name"
                      : shown.Count < all ? $"{shown.Count} of {all} profiles"
                      : all == 1 ? "1 profile" : $"{all} profiles";
        }

        private void Say(string problem)
        {
            note.text = problem;
            note.color = style.negative;
        }

        // The fonts are fixed sets of characters, and < and > would be read as formatting.
        private bool Allowed(char c) => c != '<' && c != '>' && c >= ' ' && style.TitleFont.HasCharacter(c) && style.BodyFont.HasCharacter(c);

        // ------------------------------------------------------------------ building

        private void Build(RectTransform parent)
        {
            var s = style;
            root = UIKit.Stretch(UIKit.Node(parent, "Profiles"));
            var body = UIKit.Stretch(UIKit.Node(root, "Page"));
            page = body.gameObject.AddComponent<CanvasGroup>();

            float top = 70f;
            var header = Strip(body, "Header", top, HeaderHeight);
            UIKit.HStack(header, 24f);
            UIKit.Text(header, "Title", s, "Profiles", MenuParts.TitleSize, s.text, role: TextRole.Title);
            UIKit.Spacer(header);
            note = UIKit.Text(header, "Note", s, "", MenuParts.SmallSize, s.textMuted, TextAlignmentOptions.MidlineRight);
            search = MenuParts.Field(header, s, "Search profiles", TextAlignmentOptions.MidlineLeft);
            // The field asks for room to fit its text, so this has to outrank it
            UIKit.Size(search, 340f, 46f).layoutPriority = 2;
            search.onValueChanged.AddListener(_ => Fill(0));
            search.onSubmit.AddListener(_ => MenuParts.Focus(list));
            top += HeaderHeight + 22f;

            var fill = UIKit.Box(Strip(body, "New", top, NewHeight), "Tile", s, s.panel);
            UIKit.Stretch(fill.rectTransform);
            var border = UIKit.Outline(fill.rectTransform, s, s.panelBorder);
            var label = UIKit.Text(fill.transform, "Text", s, "New profile", 26f, s.accent, role: TextRole.Title);
            UIKit.Stretch(label.rectTransform, left: 30f, right: 30f);
            newTile = fill.gameObject.AddComponent<UITile>();
            newTile.Setup(fill, border, null, s.panel, s.tileHover, s.panelBorder, s.accent);
            newTile.HoverChanged += (t, on) =>
            {
                t.SetSelected(on);
                // Only one thing is lit, and the keys work on that
                if (list != null) list.ShowPicked = !on;
            };
            newTile.LeftClick += _ => AskNew();
            top += NewHeight + 14f;

            var area = UIKit.Node(body, "List");
            UIKit.Anchor(area, Vector2.zero, new Vector2(0f, 1f), new Vector2(Side, 96f), new Vector2(Side + Width, -top));
            list = RowList.Make(area, s, RowHeight, RowGap, p => ProfileRow.Make(p, s, i => shown[i], Act));
            list.Submitted += i => Act(i, ProfileAction.Play);

            // Not while typing, which the focus would end
            list.Pointed += () => { if (!search.isFocused) MenuParts.Focus(list); };

            // Nothing leads out of the search field, because letters are also move keys. Enter goes to the list.
            newTile.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnUp = search, selectOnDown = list };
            list.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnUp = newTile };

            hints = UIKit.Node(body, "Foot");
            UIKit.Anchor(hints, Vector2.zero, new Vector2(1f, 0f), new Vector2(Side, 32f), new Vector2(-Side, 68f));
            UIKit.HStack(hints, 34f);
            FillHints();
        }

        private void FillHints()
        {
            MenuParts.Clear(hints);
            var ui = input.UI;
            MenuParts.Hint(hints, style, KeyNames.Of(ui.Submit, "Enter"), "Play");
            MenuParts.Hint(hints, style, KeyNames.Of(ui.Store, "V"), "Rename");
            MenuParts.Hint(hints, style, KeyNames.Of(ui.Compare, "C"), "Copy");
            MenuParts.Hint(hints, style, KeyNames.Of(ui.Delete, "X"), "Delete");
            MenuParts.Hint(hints, style, KeyNames.Of(ui.Cancel, "Escape"), "Back");
        }

        // Hangs from the top at the width of the list.
        private static RectTransform Strip(RectTransform parent, string name, float top, float height)
            => UIKit.Anchor(UIKit.Node(parent, name), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(Side, -top - height), new Vector2(Side + Width, -top));
    }
}
