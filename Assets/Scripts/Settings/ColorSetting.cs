using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

// A color: one of a few named ones, or any other as #RRGGBB. The file stores the name or the hex value, so names can't change.
public sealed class ColorSetting : GameSetting<string>, IChoiceSetting
{
    public const string Off = "Off";

    private readonly (string name, Color color)[] named;
    private readonly bool canBeOff;
    private readonly string[] names;

    // The last hex value it had, so moving on to a named color doesn't lose it; and that as of the last Apply
    private string lastHex, appliedHex;

    // The color of the text it was last worked out for
    private string colorText;
    private Color color;

    public ColorSetting(string id, SettingsTab tab, string group, string name, string defaultValue,
        (string name, Color color)[] named, string note, bool canBeOff = false)
        : base(id, tab, group, name, defaultValue, note)
    {
        this.named = named;
        this.canBeOff = canBeOff;
        names = (canBeOff ? new[] { Off } : new string[0]).Concat(named.Select(n => n.name)).ToArray();
        if (!IsName(defaultValue)) Debug.LogError($"[Settings] {id} has no color named {defaultValue}.");
        Changed += KeepHex;
    }

    public bool IsOff => canBeOff && Value == Off;

    // What the game draws with; always solid. White while off.
    public Color Color
    {
        get { MarkRead(); return ShownColor; }
    }

    // For settings screens: the same color, without counting as the game reading it.
    public Color ShownColor
    {
        get
        {
            string text = ShownValue;
            if (ReferenceEquals(text, colorText)) return color;
            color = ColorOf(text);
            colorText = text;
            return color;
        }
    }

    // The names alone, and the ones in its list: the last hex value is one more at the end.
    public IReadOnlyList<string> Names => names;
    public IReadOnlyList<string> Labels => lastHex == null ? names : names.Append(lastHex).ToArray();

    public int Index
    {
        get => IsName(ShownValue) ? Array.IndexOf(names, ShownValue) : names.Length;
        set
        {
            var labels = Labels;
            ColorSets.Pick(this, labels[Mathf.Clamp(value, 0, labels.Count - 1)]);
        }
    }

    public static string HexOf(Color color) => "#" + ColorUtility.ToHtmlStringRGB(color);

    // Takes FF8800 and F80, with or without the #. Gives #FF8800.
    public static bool TryHex(string text, out string hex)
    {
        hex = null;
        if (text == null) return false;
        text = text.Trim();
        if (text.StartsWith("#")) text = text.Substring(1);
        if (text.Length != 3 && text.Length != 6 || !text.All(Uri.IsHexDigit)) return false;
        if (text.Length == 3) text = string.Concat(text.Select(c => new string(c, 2)));
        hex = "#" + text.ToUpperInvariant();
        return true;
    }

    // Gives what puts back the color, the last hex value and the color set as they are now.
    public Action Remember()
    {
        string value = ShownValue, hex = lastHex;
        var set = GameSettings.ColorSet.ShownValue;
        return () =>
        {
            lastHex = hex;
            Value = value;
            GameSettings.ColorSet.Value = set;
        };
    }

    private void KeepHex()
    {
        if (!IsName(ShownValue)) lastHex = ShownValue;
    }

    internal override void Keep()
    {
        base.Keep();
        appliedHex = lastHex;
    }

    internal override void PutBack()
    {
        lastHex = appliedHex;
        base.PutBack();
    }

    internal override bool TryLoad(string text)
    {
        if (!base.TryLoad(text)) return false;
        KeepHex();
        return true;
    }

    protected override string Label(string value) => value;

    // Anything that isn't a color leaves it as it was.
    protected override string Fit(string value) => TryParse(value, out string fitted) ? fitted : ShownValue;

    internal override string ToText() => ShownValue;

    protected override bool TryParse(string text, out string value)
    {
        value = text;
        return IsName(text) || TryHex(text, out value);
    }

    private bool IsName(string text) => Array.IndexOf(names, text) >= 0;

    // The color behind a name or hex value; white for off.
    public Color ColorOf(string text)
    {
        foreach (var n in named) if (n.name == text) return n.color;
        return ColorUtility.TryParseHtmlString(text, out var c) ? c : Color.white;
    }
}
