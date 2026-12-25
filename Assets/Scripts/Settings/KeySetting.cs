using System;
using System.Collections.Generic;

// When an action can be pressed. Two actions only clash if both can be pressed at the same time.
public enum KeyTime { Playing, InMenus, Always }

// The key and spare key of one action, as input paths. Empty = not set.
public readonly struct KeyPair : IEquatable<KeyPair>
{
    private readonly string first, second;

    public string First => first ?? "";
    public string Second => second ?? "";
    public bool IsEmpty => First.Length == 0 && Second.Length == 0;

    public KeyPair(string first, string second)
    {
        this.first = first;
        this.second = second;
    }

    public string this[int slot] => slot == 0 ? First : Second;
    public KeyPair With(int slot, string path) => slot == 0 ? new KeyPair(path, Second) : new KeyPair(First, path);
    public bool Has(string path) => !string.IsNullOrEmpty(path) && (First == path || Second == path);

    public bool Equals(KeyPair other) => First == other.First && Second == other.Second;
    public override bool Equals(object other) => other is KeyPair pair && Equals(pair);
    public override int GetHashCode() => First.GetHashCode() * 397 ^ Second.GetHashCode();
}

// The keyboard keys or mouse buttons for one action. KeyBinder puts them on the input actions.
public sealed class KeySetting : GameSetting<KeyPair>
{
    public const int Slots = 2;

    // Menu keys that can't be changed.
    private static readonly Dictionary<string, string> FixedMenuKeys = new Dictionary<string, string>
    {
        { "<Keyboard>/w", "Moving through menus" }, { "<Keyboard>/a", "Moving through menus" },
        { "<Keyboard>/s", "Moving through menus" }, { "<Keyboard>/d", "Moving through menus" },
        { "<Keyboard>/upArrow", "Moving through menus" }, { "<Keyboard>/leftArrow", "Moving through menus" },
        { "<Keyboard>/downArrow", "Moving through menus" }, { "<Keyboard>/rightArrow", "Moving through menus" },
        { "<Keyboard>/enter", "Choosing in menus" },
        { "<Mouse>/leftButton", "Clicking in menus" }, { "<Mouse>/rightButton", "Clicking in menus" }
    };

    // Map and name of the action, and which direction of it for movement.
    public string Action { get; }
    public string Part { get; }
    public KeyTime When { get; }
    // Pausing always keeps a key, because it leads to this setting, and is the only one that can use Escape.
    public bool IsPause => Action == "Menu/Pause";

    public KeySetting(string id, string group, string name, string action, string part, KeyTime when, string key, string note)
        : base(id, SettingsTab.KeyBindings, group, name, new KeyPair(key, ""), note)
    {
        Action = action;
        Part = part;
        When = when;
    }

    public override string DefaultLabel => Label(Default);
    public override string ShownLabel => Label(ShownValue);

    public void SetKey(int slot, string path)
    {
        var keys = ShownValue;
        int other = 1 - slot;
        // Moved from the other box rather than kept in both
        if (keys[other] == path) keys = keys.With(other, "");
        Value = keys.With(slot, path);
    }

    public void ClearKey(int slot) => Value = ShownValue.With(slot, "");

    // The other actions this key does at the same time.
    public List<string> AlsoUsedBy(string path)
    {
        var names = new List<string>();
        if (string.IsNullOrEmpty(path)) return names;
        foreach (var other in GameSettings.Keys)
            if (other != this && Overlaps(other) && other.ShownValue.Has(path)) names.Add(other.Name);
        if (When != KeyTime.Playing && FixedMenuKeys.TryGetValue(path, out string use)) names.Add(use);
        return names;
    }

    private bool Overlaps(KeySetting other) => When == other.When || When == KeyTime.Always || other.When == KeyTime.Always;

    private static string Label(KeyPair keys)
    {
        if (keys.IsEmpty) return KeyNames.NotSet;
        if (keys.First.Length == 0) return KeyNames.Of(keys.Second);
        return keys.Second.Length == 0 ? KeyNames.Of(keys.First) : KeyNames.Of(keys.First) + " or " + KeyNames.Of(keys.Second);
    }

    protected override KeyPair Fit(KeyPair value) => IsPause && value.IsEmpty ? ShownValue : value;

    internal override string ToText() => ShownValue.First + "|" + ShownValue.Second;

    protected override bool TryParse(string text, out KeyPair value)
    {
        value = default;
        var parts = (text ?? "").Split('|');
        if (parts.Length != Slots) return false;
        foreach (var p in parts) if (p.Length > 0 && !KeyNames.IsKey(p)) return false;
        value = new KeyPair(parts[0], parts[1]);
        if (value.First.Length > 0 && value.First == value.Second) return false;
        return !(IsPause && value.IsEmpty);
    }
}
