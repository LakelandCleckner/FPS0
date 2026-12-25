using System;
using System.Globalization;
using System.Text.RegularExpressions;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Combat.UI
{
    // One setting on the settings screen: name, control and reset. Left and right change it, Enter switches it.
    public class SettingRow : UITile, ISubmitHandler
    {
        private const float Height = 56f;
        private const float ControlWidth = 540f;
        private const float ControlHeight = 44f;
        private const float ResetWidth = 84f;
        private const float FieldWidth = 128f;
        private const float KnobWidth = 14f;

        private static readonly Color Dark = new Color(0.043f, 0.043f, 0.047f, 1f);

        private UIStyleSO style;
        private GameObject reset;
        private TMP_Text shown;
        private RectTransform filled, knob;
        private TMP_InputField field;

        public GameSetting Setting { get; private set; }
        public bool Typing => field != null && field.isFocused;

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
            row.HoverChanged += (t, on) => t.SetSelected(on);
            row.Build();
            row.Refresh();
            setting.Changed += row.Refresh;
            return row;
        }

        protected override void OnDestroy()
        {
            if (Setting != null) Setting.Changed -= Refresh;
            base.OnDestroy();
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
            if (!(Setting is NumberSetting)) Step(1);
        }

        public void EndTyping()
        {
            if (field != null) field.DeactivateInputField();
        }

        private void Step(int by)
        {
            switch (Setting)
            {
                case NumberSetting n: n.Value = n.Snap(n.ShownValue + by * n.Step); break;
                case SwitchSetting w: w.Value = !w.ShownValue; break;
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
            var name = UIKit.Text(transform, "Name", s, Setting.Name, MenuParts.TextSize, s.text);
            UIKit.Stretch(name.rectTransform, 20f, 0f, ControlWidth + ResetWidth + 16f);

            var control = UIKit.Node(transform, "Control");
            UIKit.Anchor(control, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-ControlWidth - ResetWidth, -ControlHeight * 0.5f), new Vector2(-ResetWidth, ControlHeight * 0.5f));
            if (Setting is NumberSetting) Number(control);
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
            // A click on the value itself moves on to the next one
            var middle = Small(control, "Value", "", s.text, () => Step(1));
            UIKit.Stretch(middle, 46f, 0f, 46f);
            shown = middle.GetComponentInChildren<TMP_Text>();
            shown.fontSizeMax = MenuParts.TextSize;
            UIKit.Anchor(Small(control, "Previous", "<", s.accent, () => Step(-1)), Vector2.zero, new Vector2(0f, 1f), Vector2.zero, new Vector2(46f, 0f));
            UIKit.Anchor(Small(control, "Next", ">", s.accent, () => Step(1)), new Vector2(1f, 0f), Vector2.one, new Vector2(-46f, 0f), Vector2.zero);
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

        private void Refresh()
        {
            reset.SetActive(!Setting.IsDefault);
            if (shown != null) shown.text = Setting.ShownLabel;
            if (!(Setting is NumberSetting n)) return;
            float t = Mathf.InverseLerp(n.Low, n.High, n.ShownValue);
            filled.anchorMax = new Vector2(t, 0.5f);
            knob.anchorMin = knob.anchorMax = new Vector2(t, 0.5f);
            if (!Typing) field.SetTextWithoutNotify(n.ShownLabel);
        }
    }
}
