using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

// Puts the player's controller buttons on one set of input actions, and again whenever a button setting changes.
public sealed class ButtonBinder : IDisposable
{
    // Menus move one step at a time, so the stick has to be pushed clearly
    private const string MenuStick = "stickDeadzone(min=0.5,max=0.925)";

    private sealed class Link
    {
        public ButtonSetting Setting;
        public InputAction Action;
        // Found by id, since adding a binding moves the others
        public Guid Binding;

        public void Apply()
        {
            var all = Action.bindings;
            for (int i = 0; i < all.Count; i++)
                if (all[i].id == Binding && all[i].effectivePath != Setting.Value) { Action.ApplyBindingOverride(i, Setting.Value); return; }
        }
    }

    private readonly List<Link> links = new List<Link>();

    // Adds a binding to an action that has no button yet, so no action may be on.
    public ButtonBinder(InputActionAsset actions)
    {
        foreach (var setting in GameSettings.Buttons)
        {
            var action = actions.FindAction(setting.Action);
            if (action == null)
            {
                Debug.LogError($"[Input] {setting.Name} has no action {setting.Action}, so its button does nothing.");
                continue;
            }
            int at = ButtonBinding(action);
            var id = at >= 0 ? action.bindings[at].id : action.AddBinding("<Gamepad>/start").binding.id;
            var link = new Link { Setting = setting, Action = action, Binding = id };
            links.Add(link);
            link.Apply();
            setting.Changed += link.Apply;
        }

        // ControllerSticks reads these instead
        Override(actions, "Player/Move", "<Gamepad>/leftStick", new InputBinding { overridePath = "" });
        Override(actions, "Player/Look", "<Gamepad>/rightStick", new InputBinding { overridePath = "" });
        Override(actions, "UI/Navigate", "<Gamepad>/leftStick", new InputBinding { overrideProcessors = MenuStick });

        ApplyPressPoint();
        GameSettings.TriggerPressPoint.Changed += ApplyPressPoint;
        InputSystem.onDeviceChange += DeviceChanged;
    }

    public void Dispose()
    {
        foreach (var link in links) link.Setting.Changed -= link.Apply;
        links.Clear();
        GameSettings.TriggerPressPoint.Changed -= ApplyPressPoint;
        InputSystem.onDeviceChange -= DeviceChanged;
    }

    private static int ButtonBinding(InputAction action)
    {
        var all = action.bindings;
        for (int i = 0; i < all.Count; i++)
            if (!all[i].isPartOfComposite && ButtonNames.IsButton(all[i].path)) return i;
        return -1;
    }

    private static void Override(InputActionAsset actions, string name, string path, InputBinding change)
    {
        var action = actions.FindAction(name);
        if (action == null) return;
        var all = action.bindings;
        for (int i = 0; i < all.Count; i++)
            if (all[i].path == path) action.ApplyBindingOverride(i, change);
    }

    private static void DeviceChanged(InputDevice device, InputDeviceChange change)
    {
        if (device is Gamepad && (change == InputDeviceChange.Added || change == InputDeviceChange.Reconnected)) ApplyPressPoint();
    }

    private static void ApplyPressPoint()
    {
        float point = GameSettings.TriggerPressPoint.Value / 100f;
        foreach (var pad in Gamepad.all) pad.leftTrigger.pressPoint = pad.rightTrigger.pressPoint = point;
    }
}
