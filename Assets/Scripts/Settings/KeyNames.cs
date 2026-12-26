using System;
using System.Collections.Generic;
using UnityEngine.InputSystem;

// What the game calls each key and mouse button on screen.
public static class KeyNames
{
    public const string NotSet = "Not set";

    // Windows names both sides of these the same, or shortens them.
    private static readonly Dictionary<string, string> Names = new Dictionary<string, string>
    {
        { "<Keyboard>/leftShift", "Left Shift" }, { "<Keyboard>/rightShift", "Right Shift" },
        { "<Keyboard>/leftCtrl", "Left Control" }, { "<Keyboard>/rightCtrl", "Right Control" },
        { "<Keyboard>/leftAlt", "Left Alt" }, { "<Keyboard>/rightAlt", "Right Alt" },
        { "<Keyboard>/escape", "Escape" }, { "<Keyboard>/space", "Space" }, { "<Keyboard>/tab", "Tab" },
        { "<Keyboard>/enter", "Enter" }, { "<Keyboard>/backspace", "Backspace" },
        { "<Mouse>/leftButton", "Left Mouse" }, { "<Mouse>/rightButton", "Right Mouse" }, { "<Mouse>/middleButton", "Middle Mouse" },
        { "<Mouse>/backButton", "Mouse 4" }, { "<Mouse>/forwardButton", "Mouse 5" },
        { "<Mouse>/scroll/up", "Wheel Up" }, { "<Mouse>/scroll/down", "Wheel Down" }
    };

    public static bool IsKey(string path) =>
        path != null && (path.StartsWith("<Keyboard>/", StringComparison.Ordinal) || path.StartsWith("<Mouse>/", StringComparison.Ordinal));

    public static string Of(string path)
    {
        if (string.IsNullOrEmpty(path)) return NotSet;
        if (Names.TryGetValue(path, out string name)) return name;
        // The keyboard's own name, so a letter is the one printed on it
        var control = InputSystem.FindControl(path);
        if (control != null && !string.IsNullOrEmpty(control.displayName)) return control.displayName;
        return InputControlPath.ToHumanReadableString(path, InputControlPath.HumanReadableStringOptions.OmitDevice);
    }

    // The first key that does an action right now, or the fallback if it has no keyboard or mouse binding to change. The button while a controller is used.
    public static string Of(InputAction action, string fallback)
    {
        if (action == null) return fallback;
        if (ActiveDevice.UsingController) return ButtonNames.Of(action);
        bool changeable = false;
        foreach (var b in action.bindings)
        {
            if (!IsKey(b.path) && !IsKey(b.effectivePath)) continue;
            if (!string.IsNullOrEmpty(b.effectivePath)) return Of(b.effectivePath);
            changeable = true;
        }
        return changeable ? NotSet : fallback;
    }
}
