using System.Collections.Generic;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.DualShock;

public enum ButtonNameSet { MatchController, Letters, Shapes }

// The controller buttons that can be given to an action, and what the game calls them on screen.
public static class ButtonNames
{
    private const string Device = "<Gamepad>/";

    private sealed class Button
    {
        public readonly string Path, Letters, Shapes, Switch;

        public Button(string control, string letters, string shapes, string onSwitch = null)
        {
            Path = Device + control;
            Letters = letters;
            Shapes = shapes;
            Switch = onSwitch ?? letters;
        }
    }

    // As printed on the controllers themselves.
    private static readonly Button[] Buttons =
    {
        new Button("buttonSouth", "A", "Cross", "B"),
        new Button("buttonEast", "B", "Circle", "A"),
        new Button("buttonWest", "X", "Square", "Y"),
        new Button("buttonNorth", "Y", "Triangle", "X"),
        new Button("leftShoulder", "LB", "L1", "L"),
        new Button("rightShoulder", "RB", "R1", "R"),
        new Button("leftTrigger", "LT", "L2", "ZL"),
        new Button("rightTrigger", "RT", "R2", "ZR"),
        new Button("leftStickPress", "Left Stick", "L3"),
        new Button("rightStickPress", "Right Stick", "R3"),
        new Button("dpad/up", "D-pad Up", "D-pad Up"),
        new Button("dpad/down", "D-pad Down", "D-pad Down"),
        new Button("dpad/left", "D-pad Left", "D-pad Left"),
        new Button("dpad/right", "D-pad Right", "D-pad Right"),
        new Button("start", "Menu", "Options", "Plus"),
        new Button("select", "View", "Create", "Minus")
    };

    public static IEnumerable<string> Paths
    {
        get { foreach (var b in Buttons) yield return b.Path; }
    }

    public static bool IsButton(string path) => Find(path) != null;

    // The path from the controller itself, without the kind of device.
    public static string ControlOf(string path) => path.Substring(Device.Length);

    public static string Of(string path)
    {
        var button = Find(path);
        if (button == null) return KeyNames.NotSet;
        switch (GameSettings.ButtonNaming.Value)
        {
            case ButtonNameSet.Letters: return button.Letters;
            case ButtonNameSet.Shapes: return button.Shapes;
        }
        var pad = ActiveDevice.Pad;
        if (pad is DualShockGamepad) return button.Shapes;
        return pad != null && pad.layout.StartsWith("Switch", System.StringComparison.Ordinal) ? button.Switch : button.Letters;
    }

    // The button that does an action right now.
    public static string Of(InputAction action)
    {
        foreach (var b in action.bindings)
        {
            string path = b.effectivePath;
            if (string.IsNullOrEmpty(path)) continue;
            // Choosing and going back are bound to whatever each device uses for them
            if (path.EndsWith("{Submit}", System.StringComparison.Ordinal)) return Of(Device + "buttonSouth");
            if (path.EndsWith("{Cancel}", System.StringComparison.Ordinal)) return Of(Device + "buttonEast");
            if (IsButton(path)) return Of(path);
        }
        return KeyNames.NotSet;
    }

    private static Button Find(string path)
    {
        foreach (var b in Buttons) if (b.Path == path) return b;
        return null;
    }
}
