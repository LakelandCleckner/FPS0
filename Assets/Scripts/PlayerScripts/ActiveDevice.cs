using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

// Whether the player last used a controller, or the keyboard and mouse. Hints, the cursor and hold or toggle follow it.
public static class ActiveDevice
{
    // A resting stick or a nudged desk shouldn't switch
    private const float StickUsed = 0.3f;
    private const float TriggerUsed = 0.3f;
    private const float MousePixels = 3f;
    private const float MouseWait = 0.25f;

    private static float switchedAt;

    public static bool UsingController { get; private set; }

    // The controller last used, while it is connected.
    public static Gamepad Pad { get; private set; }

    public static event Action Changed;
    // The controller being played with was unplugged or ran out of power.
    public static event Action ControllerLost;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Begin()
    {
        UsingController = false;
        Pad = null;
        InputSystem.onAfterUpdate -= Check;
        InputSystem.onAfterUpdate += Check;
        InputSystem.onDeviceChange -= DeviceChanged;
        InputSystem.onDeviceChange += DeviceChanged;
    }

    private static void Check()
    {
        if (!Application.isPlaying || InputState.currentUpdateType == InputUpdateType.Editor) return;

        // Only real ones: the stress test plays through a controller of its own
        foreach (var pad in Gamepad.all)
            if (pad.native && pad.wasUpdatedThisFrame && Used(pad)) { Switch(true, pad); return; }

        if (UsingController && KeyboardOrMouseUsed()) Switch(false, Pad);
    }

    private static bool Used(Gamepad pad) =>
        pad.buttonSouth.isPressed || pad.buttonEast.isPressed || pad.buttonWest.isPressed || pad.buttonNorth.isPressed
        || pad.leftShoulder.isPressed || pad.rightShoulder.isPressed || pad.leftStickButton.isPressed || pad.rightStickButton.isPressed
        || pad.startButton.isPressed || pad.selectButton.isPressed || pad.dpad.ReadValue() != Vector2.zero
        || pad.leftTrigger.ReadValue() > TriggerUsed || pad.rightTrigger.ReadValue() > TriggerUsed
        || pad.leftStick.ReadUnprocessedValue().magnitude > StickUsed || pad.rightStick.ReadUnprocessedValue().magnitude > StickUsed;

    private static bool KeyboardOrMouseUsed()
    {
        var keys = Keyboard.current;
        if (keys != null && keys.wasUpdatedThisFrame && keys.anyKey.isPressed) return true;
        var mouse = Mouse.current;
        if (mouse == null) return false;
        if (mouse.leftButton.isPressed || mouse.rightButton.isPressed || mouse.scroll.ReadValue() != Vector2.zero) return true;
        // Locking the cursor can report a move of its own
        return Time.unscaledTime - switchedAt > MouseWait && mouse.delta.ReadValue().magnitude > MousePixels;
    }

    private static void Switch(bool controller, Gamepad pad)
    {
        if (UsingController == controller && Pad == pad) return;
        UsingController = controller;
        Pad = pad;
        switchedAt = Time.unscaledTime;
        Changed?.Invoke();
    }

    private static void DeviceChanged(InputDevice device, InputDeviceChange change)
    {
        if (device != Pad || (change != InputDeviceChange.Removed && change != InputDeviceChange.Disconnected)) return;
        bool playing = UsingController;
        Switch(false, null);
        if (playing) ControllerLost?.Invoke();
    }
}
