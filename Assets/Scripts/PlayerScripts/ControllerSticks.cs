using UnityEngine;
using UnityEngine.InputSystem;

// The controller's sticks with the player's settings applied. Read straight from the controller, because Unity's own dead zone comes first anywhere else.
public static class ControllerSticks
{
    // Worn sticks don't reach the full circle, so this counts as fully pushed
    private const float FullPush = 0.95f;

    // Length 0 to 1.
    public static Vector2 Move => WithDeadZone(GameSettings.SwapSticks.Value);

    // Length 0 to 1, shaped by the look response, up already inverted if the player wants that.
    public static Vector2 Look
    {
        get
        {
            var stick = Shape(WithDeadZone(!GameSettings.SwapSticks.Value), GameSettings.StickResponse.Value);
            if (GameSettings.StickInvertVertical.Value) stick.y = -stick.y;
            return stick;
        }
    }

    // The right stick up and down, for scrolling in menus.
    public static float Scroll => WithDeadZone(true).y;

    private static Vector2 WithDeadZone(bool right) =>
        ApplyDeadZone(Raw(right), (right ? GameSettings.RightStickDeadZone.Value : GameSettings.LeftStickDeadZone.Value) / 100f);

    // From the controller whose stick is pushed furthest.
    private static Vector2 Raw(bool right)
    {
        Vector2 best = Vector2.zero;
        foreach (var pad in Gamepad.all)
        {
            Vector2 stick = (right ? pad.rightStick : pad.leftStick).ReadUnprocessedValue();
            if (stick.sqrMagnitude > best.sqrMagnitude) best = stick;
        }
        return best;
    }

    // Starts from 0 at the edge of the dead zone, so there is no jump.
    public static Vector2 ApplyDeadZone(Vector2 stick, float deadZone)
    {
        float length = stick.magnitude;
        if (length <= deadZone || length <= 0f) return Vector2.zero;
        return stick / length * Mathf.Clamp01((length - deadZone) / (FullPush - deadZone));
    }

    public static Vector2 Shape(Vector2 stick, LookResponse response)
    {
        float length = stick.magnitude;
        switch (response)
        {
            case LookResponse.Smooth: return stick * length;
            case LookResponse.Steep: return stick * (length * length);
            default: return stick;
        }
    }
}
