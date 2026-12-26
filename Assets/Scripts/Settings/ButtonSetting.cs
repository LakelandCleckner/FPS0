using System.Collections.Generic;

// The controller button for one action, as an input path. Empty = not set. ButtonBinder puts it on the input action.
public sealed class ButtonSetting : GameSetting<string>
{
    // Menu buttons that can't be changed.
    private static readonly Dictionary<string, string> FixedMenuButtons = new Dictionary<string, string>
    {
        { "<Gamepad>/dpad/up", "Moving through menus" }, { "<Gamepad>/dpad/down", "Moving through menus" },
        { "<Gamepad>/dpad/left", "Moving through menus" }, { "<Gamepad>/dpad/right", "Moving through menus" },
        { "<Gamepad>/buttonSouth", "Choosing in menus" }, { "<Gamepad>/buttonEast", "Going back in menus" },
        { "<Gamepad>/start", "Going back in menus" }
    };

    // Map and name of the action.
    public string Action { get; }
    public KeyTime When { get; }
    // Pausing always keeps a button, because it leads to this setting.
    public bool IsPause => Action == "Menu/Pause";

    public ButtonSetting(string id, string group, string name, string action, KeyTime when, string button, string note)
        : base(id, SettingsTab.Controller, group, name, button, note)
    {
        Action = action;
        When = when;
    }

    // The other actions this button does at the same time.
    public List<string> AlsoUsed()
    {
        var names = new List<string>();
        string path = ShownValue;
        if (path.Length == 0) return names;
        foreach (var other in GameSettings.Buttons)
            if (other != this && Overlaps(other) && other.ShownValue == path) names.Add(other.Name);
        if (When != KeyTime.Playing && FixedMenuButtons.TryGetValue(path, out string use)) names.Add(use);
        return names;
    }

    private bool Overlaps(ButtonSetting other) => When == other.When || When == KeyTime.Always || other.When == KeyTime.Always;

    protected override string Label(string path) => path.Length == 0 ? KeyNames.NotSet : ButtonNames.Of(path);

    protected override string Fit(string path) => IsAllowed(path) ? path : ShownValue;

    internal override string ToText() => ShownValue;

    protected override bool TryParse(string text, out string path)
    {
        path = text ?? "";
        return IsAllowed(path);
    }

    private bool IsAllowed(string path) => string.IsNullOrEmpty(path) ? path != null && !IsPause : ButtonNames.IsButton(path);
}
