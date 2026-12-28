using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Combat.Saving;

namespace Combat.UI
{
    public enum ProfileAction { Play, Rename, Copy, Delete }

    // One profile in the list: name, progress, when it was last played, and what can be done with it.
    public sealed class ProfileRow : ListRow, IPointerClickHandler
    {
        private UIStyleSO style;
        private Func<int, ProfileFacts> read;
        private Action<int, ProfileAction> act;
        private Image fill, border;
        private TMP_Text title, progress, lastPlayed, playTime;
        private GameObject rename, copy;

        public static ProfileRow Make(Transform parent, UIStyleSO s, Func<int, ProfileFacts> read, Action<int, ProfileAction> act)
        {
            var box = UIKit.Box(parent, "Profile", s, s.panel);
            box.raycastTarget = true;
            var row = box.gameObject.AddComponent<ProfileRow>();
            row.style = s;
            row.read = read;
            row.act = act;
            row.fill = box;
            row.border = UIKit.Outline(box.rectTransform, s, s.panelBorder);
            UIKit.HStack(box, 24f, UIKit.Pad(30f, 16f, 8f, 8f));

            var left = Column(box.transform, "Left");
            UIKit.Size(left, flexWidth: 1f);
            row.title = UIKit.Text(left, "Name", s, "", 26f, s.text, role: TextRole.Title);
            row.progress = UIKit.Text(left, "Progress", s, "", MenuParts.TextSize, s.textMuted);
            // Names are what the player typed, so nothing in them is formatting
            row.title.richText = false;

            var right = Column(box.transform, "Right");
            UIKit.Size(right, width: 330f);
            row.lastPlayed = UIKit.Text(right, "Last played", s, "", MenuParts.SmallSize, s.textMuted, TextAlignmentOptions.MidlineRight);
            row.playTime = UIKit.Text(right, "Play time", s, "", MenuParts.SmallSize, s.textMuted, TextAlignmentOptions.MidlineRight);

            var actions = UIKit.Node(box.transform, "Actions");
            UIKit.HStack(actions, 0f, align: TextAnchor.MiddleRight);
            UIKit.Size(actions, width: 270f);
            row.rename = row.Link(actions, "Rename", ProfileAction.Rename);
            row.copy = row.Link(actions, "Copy", ProfileAction.Copy);
            row.Link(actions, "Delete", ProfileAction.Delete);
            return row;
        }

        public override void Show(int index, bool picked)
        {
            var s = style;
            var p = read(index);
            fill.color = picked ? s.tileHover : s.panel;
            border.color = picked ? s.accent : s.panelBorder;
            title.text = p.Name;
            progress.text = p.Progress;
            progress.color = p.Playable ? s.textMuted : s.negative;
            lastPlayed.text = p.Playable ? "Last played " + WhenText(p.LastPlayed) : "";
            // Saves from before play time was counted show none
            playTime.text = p.Playable && p.PlaySeconds > 0 ? TimeText(p.PlaySeconds) + " played" : "";
            rename.SetActive(p.Playable);
            copy.SetActive(p.Playable);
        }

        public void OnPointerClick(PointerEventData e)
        {
            if (e.button == PointerEventData.InputButton.Left) act(Index, ProfileAction.Play);
        }

        private static RectTransform Column(Transform parent, string name)
        {
            var column = UIKit.Node(parent, name);
            UIKit.VStack(column, 2f);
            return column;
        }

        private GameObject Link(Transform parent, string label, ProfileAction action)
        {
            var hit = UIKit.Solid(parent, label, Color.clear);
            UIKit.HStack(hit, 0f, UIKit.Pad(12f, 12f, 10f, 10f), TextAnchor.MiddleCenter);
            var text = UIKit.Text(hit.transform, "Text", style, label, MenuParts.SmallSize, style.textMuted, TextAlignmentOptions.Center);
            var tile = hit.gameObject.AddComponent<UITile>();
            tile.Setup(hit, null, null, Color.clear, Color.clear, Color.clear, style.accent);
            // Keys have their own shortcuts for these
            tile.navigation = new Navigation { mode = Navigation.Mode.None };
            tile.HoverChanged += (_, on) => text.color = on ? style.accent : style.textMuted;
            tile.LeftClick += _ => act(Index, action);
            return hit.gameObject;
        }

        // ------------------------------------------------------------------ text

        private static string WhenText(DateTime time)
        {
            var english = System.Globalization.CultureInfo.InvariantCulture;
            var today = DateTime.Today;
            if (time.Date == today) return "today, " + time.ToString("h:mm tt", english);
            if (time.Date == today.AddDays(-1)) return "yesterday, " + time.ToString("h:mm tt", english);
            return time.ToString(time.Year == today.Year ? "MMMM d" : "MMMM d, yyyy", english);
        }

        private static string TimeText(double seconds)
        {
            int minutes = (int)(seconds / 60);
            return minutes < 60 ? $"{minutes} min" : $"{minutes / 60} h {minutes % 60} min";
        }
    }
}
