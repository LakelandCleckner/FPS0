using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Combat.UI
{
    // One setting on the settings screen: name, control and reset. Left and right move a slider; Enter turns a switch or opens what the setting is picked with.
    public class SettingRow : UITile, ISubmitHandler
    {
        private const float Height = 56f;
        // Share of the row the control takes, so it still fits at a large menu size
        private const float ControlShare = 0.45f;
        private const float ControlHeight = 44f;
        private const float ResetWidth = 84f;
        private const float FieldWidth = 128f;
        private const float KnobWidth = 14f;
        internal const float SwatchSize = 24f;
        private const float TrackWidth = 54f;
        private const float TrackHeight = 26f;

        internal static readonly Color Dark = new Color(0.043f, 0.043f, 0.047f, 1f);

        private UIStyleSO style;
        private GameObject reset;
        private TMP_Text nameText, shown;
        private RectTransform filled, knob;
        private TMP_InputField field;
        // Key settings: a box for the key and one for the spare. Button settings: one box
        private readonly UITile[] boxes = new UITile[KeySetting.Slots];
        private readonly TMP_Text[] boxTexts = new TMP_Text[KeySetting.Slots];
        private int slot, listening = -1;
        private readonly HeldSteps steps = new HeldSteps();
        // Choices: the box the list opens from, and the color of a color setting
        private UITile box;
        private Image swatch;
        // Switches
        private Image track;
        private bool lit;

        // A box of a key or button setting was picked to be changed.
        public event Action<SettingRow, int> KeyPicked;
        // The list of a choice was asked for.
        public event Action<SettingRow> ListAsked;

        public GameSetting Setting { get; private set; }
        public bool Typing => field != null && field.isFocused;

        // Where the list of a choice opens, and whether it is open.
        public RectTransform ListBox => (RectTransform)box.transform;
        public bool ListOpen { set => box.SetSelected(value); }

        // The box waiting for a key or button, or -1.
        public int Listening
        {
            set { listening = value; Refresh(); }
        }

        public static SettingRow Make(Transform parent, UIStyleSO s, GameSetting setting)
        {
            var fill = UIKit.Solid(parent, "Setting_" + setting.Id, s.tile);
            UIKit.Size(fill, height: Height);
            var mark = UIKit.Solid(fill.transform, "Mark", s.accent);
            UIKit.Anchor(mark.rectTransform, Vector2.zero, new Vector2(0f, 1f), Vector2.zero, new Vector2(3f, 0f));

            var row = fill.gameObject.AddComponent<SettingRow>();
            row.style = s;
            row.Setting = setting;
            row.Setup(fill, null, mark, s.tile, s.tileHover, s.accent, s.accent);
            row.HoverChanged += (t, on) =>
            {
                t.SetSelected(on);
                row.lit = on;
                row.ShowSlot();
            };
            row.Build();
            row.Refresh();
            row.Watch(true);
            return row;
        }

        protected override void OnDestroy()
        {
            if (Setting != null) Watch(false);
            base.OnDestroy();
        }

        // Another key or button changing can start or end a clash with this one.
        private void Watch(bool on)
        {
            IEnumerable<GameSetting> watched = Setting is KeySetting ? GameSettings.Keys
                                             : Setting is ButtonSetting ? GameSettings.Buttons
                                             : (IEnumerable<GameSetting>)new[] { Setting };
            foreach (var s in watched)
            {
                if (on) s.Changed += Refresh;
                else s.Changed -= Refresh;
            }
        }

        // ------------------------------------------------------------------ input

        public override void OnMove(AxisEventData e)
        {
            if (e.moveDir == MoveDirection.Left) Step(-1);
            else if (e.moveDir == MoveDirection.Right) Step(1);
            else base.OnMove(e);
        }

        public new void OnSubmit(BaseEventData e)
        {
            if (Setting is KeySetting || Setting is ButtonSetting) KeyPicked?.Invoke(this, slot);
            else if (Setting is SwitchSetting) Switch();
            else if (Setting is IChoiceSetting) ListAsked?.Invoke(this);
        }

        private void Switch()
        {
            var w = (SwitchSetting)Setting;
            w.Value = !w.ShownValue;
        }

        public void EndTyping()
        {
            if (field != null) field.DeactivateInputField();
        }

        private void Step(int by)
        {
            switch (Setting)
            {
                case NumberSetting n: n.Value = n.Stepped(by * steps.Next()); break;
                case KeySetting _: slot = by < 0 ? 0 : 1; ShowSlot(); break;
            }
        }

        // Takes "1.5", "1,5" and "1.5 s"; anything else puts the old number back.
        private void Typed(string text)
        {
            var n = (NumberSetting)Setting;
            var match = Regex.Match(text.Replace(',', '.'), @"-?\d*\.?\d+");
            if (match.Success && float.TryParse(match.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out float value)) n.Value = value;
            Refresh();
        }

        // ------------------------------------------------------------------ building

        private void Build()
        {
            var s = style;
            nameText = UIKit.Text(transform, "Name", s, Setting.Name, MenuParts.TextSize, s.text);
            UIKit.Anchor(nameText.rectTransform, Vector2.zero, new Vector2(1f - ControlShare, 1f), new Vector2(20f, 0f), new Vector2(-ResetWidth - 16f, 0f));

            var control = UIKit.Node(transform, "Control");
            UIKit.Anchor(control, new Vector2(1f - ControlShare, 0.5f), new Vector2(1f, 0.5f), new Vector2(-ResetWidth, -ControlHeight * 0.5f), new Vector2(-ResetWidth, ControlHeight * 0.5f));
            if (Setting is NumberSetting) Number(control);
            else if (Setting is KeySetting) Boxes(control, KeySetting.Slots);
            else if (Setting is ButtonSetting) Boxes(control, 1);
            else if (Setting is SwitchSetting) Toggle(control);
            else Pick(control);

            var undo = Small(transform, "Reset", "Reset", s.accent, () => Setting.Reset(), out _);
            UIKit.Anchor(undo, new Vector2(1f, 0f), Vector2.one, new Vector2(-ResetWidth + 6f, 6f), new Vector2(-6f, -6f));
            reset = undo.gameObject;
        }

        private void Number(RectTransform control)
        {
            var s = style;
            var hit = UIKit.Solid(control, "Bar", Color.clear);
            hit.raycastTarget = true;
            var bar = UIKit.Stretch(hit.rectTransform, KnobWidth * 0.5f, 0f, FieldWidth + 18f + KnobWidth * 0.5f);
            var track = UIKit.Solid(bar, "Track", s.barTrack);
            UIKit.Anchor(track.rectTransform, new Vector2(0f, 0.5f), new Vector2(1f, 0.5f), new Vector2(0f, -4f), new Vector2(0f, 4f));
            filled = UIKit.Solid(bar, "Filled", s.accent).rectTransform;
            UIKit.Anchor(filled, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, -4f), new Vector2(0f, 4f));
            knob = UIKit.Solid(bar, "Knob", s.text).rectTransform;
            UIKit.Anchor(knob, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(-KnobWidth * 0.5f, -14f), new Vector2(KnobWidth * 0.5f, 14f));

            var n = (NumberSetting)Setting;
            hit.gameObject.AddComponent<DragBar>().Moved += t => n.Value = n.Snap(Mathf.Lerp(n.Low, n.High, t));

            field = MenuParts.Field(control, s, "", TextAlignmentOptions.Center);
            UIKit.Anchor((RectTransform)field.transform, new Vector2(1f, 0f), Vector2.one, new Vector2(-FieldWidth, 0f), Vector2.zero);
            field.onEndEdit.AddListener(Typed);
        }

        // Shows the choice; the list to pick from opens over the screen.
        private void Pick(RectTransform control)
        {
            var s = style;
            var fill = UIKit.Box(control, "Value", s, Dark, small: true);
            var border = UIKit.Outline(fill.rectTransform, s, s.textFaint, small: true);
            UIKit.Stretch(fill.rectTransform);
            box = fill.gameObject.AddComponent<UITile>();
            box.Setup(fill, border, null, Dark, s.tileHover, s.textFaint, s.accent);
            box.navigation = new Navigation { mode = Navigation.Mode.None };
            box.LeftClick += _ => ListAsked?.Invoke(this);

            float left = 14f;
            if (Setting is ColorSetting)
            {
                swatch = Swatch(fill.transform, s, left);
                left += SwatchSize + 12f;
            }
            shown = UIKit.Text(fill.transform, "Text", s, "", MenuParts.TextSize, s.text);
            UIKit.Stretch(shown.rectTransform, left, 0f, 40f);

            // Two short lines make the arrow that points down
            var arrow = UIKit.Node(fill.transform, "Arrow");
            UIKit.Anchor(arrow, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-21f, 0f), new Vector2(-21f, 0f));
            for (int side = -1; side <= 1; side += 2)
            {
                var line = UIKit.Solid(arrow, "Line", s.accent).rectTransform;
                line.sizeDelta = new Vector2(10f, 2f);
                line.anchoredPosition = new Vector2(side * 3f, 0f);
                line.localRotation = Quaternion.Euler(0f, 0f, side * 45f);
            }
        }

        private void Toggle(RectTransform control)
        {
            var s = style;
            Small(control, "Switch", "", s.text, Switch, out shown);
            shown.fontSizeMax = MenuParts.TextSize * MenuText.Scale(transform);
            shown.alignment = TextAlignmentOptions.MidlineLeft;
            var hit = (RectTransform)shown.transform.parent;
            UIKit.Stretch(hit);
            UIKit.Stretch(shown.rectTransform, TrackWidth + 16f);
            track = UIKit.Solid(hit, "Track", s.textFaint);
            UIKit.Anchor(track.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, -TrackHeight * 0.5f), new Vector2(TrackWidth, TrackHeight * 0.5f));
            knob = UIKit.Solid(track.transform, "Knob", s.text).rectTransform;
        }

        // A color with an edge around it, at the left of a box.
        internal static Image Swatch(Transform parent, UIStyleSO s, float left)
        {
            var edge = UIKit.Solid(parent, "Swatch", s.textFaint);
            UIKit.Anchor(edge.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(left, -SwatchSize * 0.5f), new Vector2(left + SwatchSize, SwatchSize * 0.5f));
            var color = UIKit.Solid(edge.transform, "Color", Color.white);
            UIKit.Stretch(color.rectTransform, 1f, 1f, 1f, 1f);
            return color;
        }

        private void Boxes(RectTransform control, int count)
        {
            for (int i = 0; i < count; i++)
            {
                int at = i;
                var fill = UIKit.Solid(control, "Key_" + i, Dark);
                UIKit.Anchor(fill.rectTransform, new Vector2((float)i / count, 0f), new Vector2((i + 1f) / count, 1f), new Vector2(i * 6f, 0f), new Vector2((i + 1 - count) * 6f, 0f));
                boxTexts[i] = UIKit.Text(fill.transform, "Text", style, "", MenuParts.TextSize, style.text, TextAlignmentOptions.Center);
                UIKit.Stretch(boxTexts[i].rectTransform, 12f, 0f, 12f);
                var mark = UIKit.Solid(fill.transform, "Mark", style.accent);
                UIKit.Anchor(mark.rectTransform, Vector2.zero, new Vector2(1f, 0f), Vector2.zero, new Vector2(0f, 2f));
                var tile = fill.gameObject.AddComponent<UITile>();
                tile.Setup(fill, null, mark, Dark, style.tileHover, Color.clear, style.accent);
                tile.navigation = new Navigation { mode = Navigation.Mode.None };
                tile.HoverChanged += (_, on) => { if (on) { slot = at; ShowSlot(); } };
                tile.LeftClick += _ => KeyPicked?.Invoke(this, at);
                tile.RightClick += _ => Clear(at);
                boxes[i] = tile;
            }
        }

        private void Clear(int at)
        {
            if (Setting is KeySetting key) key.ClearKey(at);
            else if (Setting is ButtonSetting button) button.Value = "";
        }

        // Which box Enter would change.
        private void ShowSlot()
        {
            for (int i = 0; i < boxes.Length; i++)
                if (boxes[i] != null) boxes[i].SetSelected(listening == i || listening < 0 && lit && slot == i);
        }

        private void RefreshKeys(KeySetting key)
        {
            for (int i = 0; i < KeySetting.Slots; i++)
            {
                string path = key.ShownValue[i];
                boxTexts[i].text = listening == i ? "Press a key" : KeyNames.Of(path);
                boxTexts[i].color = listening == i ? style.accent : path.Length == 0 ? style.textMuted : key.AlsoUsedBy(path).Count > 0 ? style.negative : style.text;
            }
            ShowSlot();
        }

        private void RefreshButton(ButtonSetting button)
        {
            boxTexts[0].text = listening == 0 ? "Press a button" : button.ShownLabel;
            boxTexts[0].color = listening == 0 ? style.accent : button.ShownValue.Length == 0 ? style.textMuted : button.AlsoUsed().Count > 0 ? style.negative : style.text;
            ShowSlot();
        }

        // Mouse only; the row itself takes the keys.
        private RectTransform Small(Transform parent, string name, string label, Color color, Action onClick, out TMP_Text text)
        {
            var fill = UIKit.Solid(parent, name, Color.clear);
            text = UIKit.Text(fill.transform, "Text", style, label, MenuParts.SmallSize, color, TextAlignmentOptions.Center);
            UIKit.Stretch(text.rectTransform);
            var tile = fill.gameObject.AddComponent<UITile>();
            tile.Setup(fill, null, null, Color.clear, new Color(1f, 1f, 1f, 0.06f), Color.clear, color);
            tile.navigation = new Navigation { mode = Navigation.Mode.None };
            tile.LeftClick += _ => onClick();
            return fill.rectTransform;
        }

        public void Refresh()
        {
            reset.SetActive(!Setting.IsDefault);
            nameText.color = Setting.IsApplied ? style.text : style.accent;
            if (shown != null) shown.text = Setting.ShownLabel;
            if (Setting is ColorSetting color)
            {
                swatch.transform.parent.gameObject.SetActive(color.ShownValue != ColorSetting.Off);
                swatch.color = color.ShownColor;
            }
            if (Setting is SwitchSetting toggle)
            {
                bool on = toggle.ShownValue;
                track.color = on ? style.accent : style.textFaint;
                float left = on ? TrackWidth - TrackHeight + 3f : 3f, size = TrackHeight - 6f;
                UIKit.Anchor(knob, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(left, -size * 0.5f), new Vector2(left + size, size * 0.5f));
            }
            if (Setting is KeySetting key) RefreshKeys(key);
            if (Setting is ButtonSetting button) RefreshButton(button);
            if (!(Setting is NumberSetting n)) return;
            float t = Mathf.InverseLerp(n.Low, n.High, n.ShownValue);
            filled.anchorMax = new Vector2(t, 0.5f);
            knob.anchorMin = knob.anchorMax = new Vector2(t, 0.5f);
            if (!Typing) field.SetTextWithoutNotify(n.ShownLabel);
        }
    }
}
