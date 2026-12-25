using UnityEngine;

// The Graphics tab.
public static partial class GameSettings
{
    public enum FieldOfViewAxis { Horizontal, Vertical }

    public static readonly NumberSetting FieldOfView = new NumberSetting("graphics.field_of_view", SettingsTab.Graphics, "View",
        "Field of view", 90f, 60f, 130f, 1f, "\u00b0", "How wide you see.");

    public static readonly ChoiceSetting<FieldOfViewAxis> FieldOfViewMeasured = new ChoiceSetting<FieldOfViewAxis>("graphics.field_of_view_measured", SettingsTab.Graphics, "View",
        "Field of view measured", FieldOfViewAxis.Horizontal, new[] { "Horizontally", "Vertically" }, "Which way the number above is measured.");

    public static readonly NumberSetting WeaponFieldOfView = new NumberSetting("graphics.weapon_field_of_view", SettingsTab.Graphics, "View",
        "Weapon field of view", 50f, 30f, 90f, 1f, "\u00b0", "How large the weapon and arms look. Never changes with zoom.");

    // The field of view as the vertical angle a camera uses, for the current screen shape.
    public static float WorldVerticalFov(float aspect)
    {
        float fov = FieldOfView.Value;
        if (FieldOfViewMeasured.Value == FieldOfViewAxis.Vertical) return fov;
        float h = fov * Mathf.Deg2Rad;
        return 2f * Mathf.Atan(Mathf.Tan(h * 0.5f) / Mathf.Max(0.01f, aspect)) * Mathf.Rad2Deg;
    }
}
