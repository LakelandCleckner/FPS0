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
    // One setting on the settings screen: name, control and reset. Left and right change it; Enter switches it or opens what it is picked with.
    public class SettingRow : UITile, ISubmitHandler
    {
        private const float Height = 56f;
        // Share of the row the control takes, so it still fits at a large menu size
        private const float ControlShare = 0.45f;
        private const float ControlHeight = 44f;
        private const float ResetWidth = 84f;
        private const float FieldWidth = 128f;
        private const float KnobWidth = 14f;
        private const float SwatchSize = 24f;

        private static readonly Color Dark = new Color(0.043f, 0.043f, 0.047f, 1f);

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
        // Color settings: the color itself, and the edge around it
        private Image swatch;
        private GameObject swatchEdge;
        private bool lit;

        // A box of a key or button setting was picked to be changed.
        public event Action<SettingRow, int> KeyPicked;
        // The color of a color setting was picked to be changed.
        public event Action<SettingRow> ColorPicked;

        public GameSetting Setting { get; private set; }
        public bool Typing => field != null && field.isFocused;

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
            else if (!(Setting is NumberSetting)) Next();
        }

        // Enter, or a click on the value.
        private void Next()
        {
            if (Setting is ColorSetting) ColorPicked?.Invoke(this);
            else Step(1);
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
                case SwitchSetting w: w.Value = !w.ShownValue; break;
                case KeySetting _: slot = by < 0 ? 0 : 1; ShowSlot(); break;
                case IChoiceSetting c: c.Index = (c.Index + by + c.Labels.Count) % c.Labels.Count; break;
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
            else Pick(control);

            var undo = Small(transform, "Reset", "Reset", s.accent, () => Setting.Reset());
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

        private void Pick(RectTransform control)
        {
            var s = style;
            var back = UIKit.Solid(control, "Back", Dark);
            UIKit.Stretch(back.rectTransform);
            // A click on the value itself moves on to the next one, or opens the color picker
            var middle = Small(control, "Value", "", s.text, Next);
            UIKit.Stretch(middle, 46f, 0f, 46f);
            shown = middle.GetComponentInChildren<TMP_Text>();
            shown.fontSizeMax = MenuParts.TextSize * MenuText.Scale(transform);
            if (Setting is ColorSetting) Swatch(middle);
            UIKit.Anchor(Small(control, "Previous", "<", s.accent, () => Step(-1)), Vector2.zero, new Vector2(0f, 1f), Vector2.zero, new Vector2(46f, 0f));
            UIKit.Anchor(Small(control, "Next", ">", s.accent, () => Step(1)), new Vector2(1f, 0f), Vector2.one, new Vector2(-46f, 0f), Vector2.zero);
        }

        private void Swatch(RectTransform value)
        {
            var edge = UIKit.Solid(value, "Swatch", style.textFaint);
            UIKit.Anchor(edge.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(8f, -SwatchSize * 0.5f), new Vector2(8f + SwatchSize, SwatchSize * 0.5f));
            swatch = UIKit.Solid(edge.transform, "Color", Color.white);
            UIKit.Stretch(swatch.rectTransform, 1f, 1f, 1f, 1f);
            swatchEdge = edge.gameObject;
            // The same room on both sides keeps the name in the middle
            UIKit.Stretch(shown.rectTransform, SwatchSize + 16f, 0f, SwatchSize + 16f);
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
        private RectTransform Small(Transform parent, string name, string label, Color color, Action onClick)
        {
            var fill = UIKit.Solid(parent, name, Color.clear);
            var text = UIKit.Text(fill.transform, "Text", style, label, MenuParts.SmallSize, color, TextAlignmentOptions.Center);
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
                swatchEdge.SetActive(color.ShownValue != ColorSetting.Off);
                swatch.color = color.ShownColor;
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
