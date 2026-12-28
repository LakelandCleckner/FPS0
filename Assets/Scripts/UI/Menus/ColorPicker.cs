using System;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Combat.UI
{
    // Any color for a color setting, as a hex value or with sliders. Sits over the rows, so the preview next to them stays in view.
    public sealed class ColorPicker
    {
        // Share of the rows' width left free on each side
        private const float SideShare = 0.08f;
        private const float DimAlpha = 0.55f;
        private const string Example = "#FF8800";
        // Not the style's red, which can be one of the colors being picked
        private static readonly Color WrongField = new Color(0.5f, 0.1f, 0.09f);
        private static readonly Color WrongText = new Color(1f, 0.5f, 0.45f);
        private static readonly Color[] Hues = Enumerable.Range(0, 7).Select(i => Color.HSVToRGB(i / 6f, 1f, 1f)).ToArray();

        private UIStyleSO style;
        private CanvasGroup page;
        private SettingRow row;
        private ColorSetting setting;
        private Action putBack, onClosed;
        // What the setting was when this opened, and the hex value of it; empty for off
        private string openedValue, openedHex;

        private GameObject cover;
        private Image swatch, fieldBack;
        private UITile hexTile;
        private TMP_InputField field;
        private TMP_Text hint;
        private ColorBar hueBar, saturationBar, brightnessBar;
        // Kept apart from the color, because gray has no hue and black has no saturation
        private float hue, saturation, brightness;
        private bool wasTyping;
        private int typingFrame, endedFrame;

        public bool IsOpen => cover != null;
        private bool IsOff => setting.ShownValue == ColorSetting.Off;
        private string ShownHex => IsOff ? "" : ColorSetting.HexOf(setting.ShownColor);

        // area = the rows it covers.
        public void Open(RectTransform area, CanvasGroup page, UIStyleSO style, SettingRow row, Action onClosed)
        {
            if (IsOpen) return;
            this.style = style;
            this.page = page;
            this.row = row;
            this.onClosed = onClosed;
            setting = (ColorSetting)row.Setting;
            putBack = setting.Remember();
            openedValue = setting.ShownValue;
            openedHex = ShownHex;
            hue = saturation = 0f;
            wasTyping = false;
            typingFrame = endedFrame = -10;
            page.interactable = false;
            Build(area);
            ReadColor();
            Refresh();
            MenuParts.Focus(hueBar);
        }

        public void Cancel()
        {
            putBack();
            Close();
        }

        // Leaves the color as it is now.
        public void Close()
        {
            if (!IsOpen) return;
            var old = cover;
            cover = null;
            MenuParts.ClearFocus();
            old.SetActive(false);
            UIKit.Destroy(old);
            if (page != null) page.interactable = true;
            MenuParts.Focus(row);
            onClosed?.Invoke();
        }

        public void Tick(PlayerInputRouter input)
        {
            // The field may end its own typing before this runs, so the last frame counts too
            bool typing = field.isFocused, keysTaken = typing || wasTyping;
            wasTyping = typing;
            bool cancel = input.UI.Cancel.WasPressedThisFrame();
            if (keysTaken)
            {
                if (cancel) field.DeactivateInputField();
                // Enter and Escape leave the field in focus, where no key could move on from it
                if (!field.isFocused && EventSystem.current.currentSelectedGameObject == field.gameObject) MenuParts.Focus(hexTile);
                return;
            }
            if (cancel) Cancel();
            else MenuParts.KeepFocus(input, hueBar);
        }

        // ------------------------------------------------------------------ color

        private void Set(string hex)
        {
            if (hex == ShownHex) return;
            // Back at the color it had, so a named one gets its name back
            ColorSets.Pick(setting, hex == openedHex ? openedValue : hex);
        }

        private void SetFromBars()
        {
            Set(ColorSetting.HexOf(Color.HSVToRGB(Mathf.Repeat(hue / 360f, 1f), saturation / 100f, brightness / 100f)));
            Refresh();
        }

        private void ReadColor()
        {
            Color.RGBToHSV(setting.ShownColor, out float h, out float s, out float v);
            if (v > 0f && s > 0f) hue = h * 360f;
            if (v > 0f) saturation = s * 100f;
            brightness = v * 100f;
        }

        private void Refresh()
        {
            swatch.color = IsOff ? style.tile : setting.ShownColor;
            float h = Mathf.Repeat(hue / 360f, 1f), s = saturation / 100f, v = brightness / 100f;
            hueBar.Show(hue, Hues);
            saturationBar.Show(saturation, Color.HSVToRGB(h, 0f, v), Color.HSVToRGB(h, 1f, v));
            brightnessBar.Show(brightness, Color.black, Color.HSVToRGB(h, s, 1f));
            if (field.isFocused) return;
            field.SetTextWithoutNotify(ShownHex);
            ShowWrong(false);
        }

        // ------------------------------------------------------------------ typing

        private void StartTyping()
        {
            // The Enter that ended typing doesn't start it again
            if (Time.frameCount <= endedFrame + 2) return;
            typingFrame = Time.frameCount;
            field.ActivateInputField();
        }

        // Six digits show right away. Three could be the start of six, so they wait for the end.
        private void Typed(string text)
        {
            if (!IsOpen) return;
            string digits = Digits(text);
            ShowWrong(digits.Length > 6 || !digits.All(Uri.IsHexDigit));
            if (digits.Length == 6) TrySet(text);
        }

        private void Ended(string text)
        {
            if (!IsOpen) return;
            // The Enter that started typing doesn't end it
            if (Time.frameCount <= typingFrame + 1) { field.ActivateInputField(); return; }
            endedFrame = Time.frameCount;
            if (TrySet(text)) Refresh();
            else ShowWrong(true);
        }

        private bool TrySet(string text)
        {
            // An empty field stands for off, if that's what it was
            if (Digits(text).Length == 0 && openedHex.Length == 0) Set("");
            else if (ColorSetting.TryHex(text, out string hex)) Set(hex);
            else return false;
            ReadColor();
            Refresh();
            return true;
        }

        private static string Digits(string text)
        {
            text = text.Trim();
            return text.StartsWith("#") ? text.Substring(1) : text;
        }

        private void ShowWrong(bool wrong)
        {
            fieldBack.color = wrong ? WrongField : style.tileHover;
            hint.text = wrong ? $"Not a color. It takes values like {Example} or F80." : $"A hex value like {Example} or F80";
            hint.color = wrong ? WrongText : style.textMuted;
        }

        // ------------------------------------------------------------------ building

        private void Build(RectTransform area)
        {
            var s = style;
            var dim = UIKit.Solid(area.parent, "ColorPicker", new Color(0f, 0f, 0f, DimAlpha));
            dim.raycastTarget = true;
            UIKit.Anchor(dim.rectTransform, area.anchorMin, area.anchorMax, area.offsetMin, area.offsetMax);
            // Works while the page around it is off
            dim.gameObject.AddComponent<CanvasGroup>().ignoreParentGroups = true;
            cover = dim.gameObject;

            var card = UIKit.Box(dim.transform, "Card", s, s.panel, true, s.panelBorder);
            var rt = card.rectTransform;
            UIKit.Anchor(rt, new Vector2(SideShare, 0.5f), new Vector2(1f - SideShare, 0.5f), Vector2.zero, Vector2.zero);
            UIKit.VStack(card, 8f, UIKit.Pad(26f, 26f, 20f, 22f));
            card.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            UIKit.Text(rt, "Title", s, setting.Name, 28f, s.text, role: TextRole.Title);
            swatch = UIKit.Solid(rt, "Swatch", Color.white);
            UIKit.Size(swatch, height: 44f);
            HexRow(rt);

            hueBar = Bar(rt, "Hue", 360f, "", Hues.Length - 1, v => hue = v, true);
            saturationBar = Bar(rt, "Saturation", 100f, " %", 1, v => saturation = v);
            brightnessBar = Bar(rt, "Brightness", 100f, " %", 1, v => brightness = v);

            var buttons = UIKit.Node(rt, "Buttons");
            UIKit.HStack(buttons, 14f, UIKit.Pad(0f, 0f, 8f, 0f));
            UIKit.Spacer(buttons);
            var cancel = MenuParts.Button(buttons, s, "Cancel", false);
            cancel.LeftClick += _ => Cancel();
            var done = MenuParts.Button(buttons, s, "Done", true);
            done.LeftClick += _ => Close();

            SettingsScreen.Link(hexTile, down: hueBar);
            SettingsScreen.Link(hueBar, up: hexTile, down: saturationBar);
            SettingsScreen.Link(saturationBar, up: hueBar, down: brightnessBar);
            SettingsScreen.Link(brightnessBar, up: saturationBar, down: done);
            SettingsScreen.Link(cancel, up: brightnessBar, right: done);
            SettingsScreen.Link(done, up: brightnessBar, left: cancel);
            LayoutRebuilder.ForceRebuildLayoutImmediate(rt);
        }

        private void HexRow(Transform parent)
        {
            var s = style;
            var fill = UIKit.Solid(parent, "Hex", s.tile);
            UIKit.Size(fill, height: ColorBar.Height);
            var mark = UIKit.Solid(fill.transform, "Mark", s.accent);
            UIKit.Anchor(mark.rectTransform, Vector2.zero, new Vector2(0f, 1f), Vector2.zero, new Vector2(3f, 0f));
            var name = UIKit.Text(fill.transform, "Name", s, "Hex value", MenuParts.TextSize, s.text);
            UIKit.Anchor(name.rectTransform, Vector2.zero, new Vector2(ColorBar.LabelShare, 1f), new Vector2(20f, 0f), Vector2.zero);

            hexTile = fill.gameObject.AddComponent<UITile>();
            hexTile.Setup(fill, null, mark, s.tile, s.tileHover, s.accent, s.accent);
            hexTile.LeftClick += _ => StartTyping();
            Light(hexTile);

            field = MenuParts.Field(fill.transform, s, openedHex.Length == 0 ? ColorSetting.Off : Example, TextAlignmentOptions.MidlineLeft);
            field.richText = false;
            UIKit.Anchor((RectTransform)field.transform, new Vector2(ColorBar.LabelShare, 0f), Vector2.one, new Vector2(10f, 5f), new Vector2(-10f, -5f));
            fieldBack = field.GetComponent<Image>();
            field.onValueChanged.AddListener(Typed);
            field.onEndEdit.AddListener(Ended);

            hint = UIKit.Text(parent, "Hint", s, "", MenuParts.SmallSize, s.textMuted);
            UIKit.Size(hint, height: 30f);
        }

        private ColorBar Bar(Transform parent, string label, float max, string unit, int parts, Action<float> set, bool wraps = false)
        {
            var bar = ColorBar.Make(parent, style, label, max, unit, parts, wraps);
            bar.Moved += v => { set(v); SetFromBars(); };
            Light(bar);
            return bar;
        }

        // Only one row is lit: the pointer takes over from the keys.
        private void Light(UITile tile) => tile.HoverChanged += (t, on) =>
        {
            t.SetSelected(on);
            if (on && !field.isFocused) MenuParts.ClearFocusUnless(t);
        };
    }
}
