using UnityEngine;

// The Graphics tab.
public static partial class GameSettings
{
    public enum WindowKind { FullScreen, Borderless, Window }
    public enum VerticalSyncMode { Off, On, HalfRate }
    public enum FieldOfViewAxis { Horizontal, Vertical }

    public const string DisplayGroup = "Display";

    public static readonly ListSetting Monitor = new ListSetting("graphics.monitor", SettingsTab.Graphics, DisplayGroup,
        "Monitor", "1", DisplaySettings.Monitors, DisplaySettings.MonitorLabel, DisplaySettings.IsMonitor, "Which screen the game is on. Changes when you apply it.");

    public static readonly ChoiceSetting<WindowKind> WindowMode = new ChoiceSetting<WindowKind>("graphics.window_mode", SettingsTab.Graphics, DisplayGroup,
        "Window mode", WindowKind.Borderless, new[] { "Full screen", "Borderless full screen", "Window" }, "Full screen takes over the monitor and can change its resolution and refresh rate. It needs DirectX; with Vulkan the game stays borderless. Changes when you apply it.");

    public static readonly ListSetting Resolution = new ListSetting("graphics.resolution", SettingsTab.Graphics, DisplayGroup,
        "Resolution", DisplaySettings.Automatic, DisplaySettings.Resolutions, DisplaySettings.ResolutionLabel, DisplaySettings.IsResolution, "Automatic is the monitor's own size, or three quarters of it in a window. Lists what the monitor the game is on supports. Changes when you apply it.");

    public static readonly ListSetting RefreshRate = new ListSetting("graphics.refresh_rate", SettingsTab.Graphics, DisplayGroup,
        "Refresh rate", DisplaySettings.Automatic, DisplaySettings.RefreshRates, DisplaySettings.RefreshRateLabel, DisplaySettings.IsRefreshRate, "Only used in Full screen; the other window modes run at the rate set in Windows. Changes when you apply it.");

    public static readonly ChoiceSetting<VerticalSyncMode> VerticalSync = new ChoiceSetting<VerticalSyncMode>("graphics.vertical_sync", SettingsTab.Graphics, DisplayGroup,
        "Vertical sync", VerticalSyncMode.Off, new[] { "Off", "On", "Half rate" }, "Matches frames to the monitor, which stops tearing and adds a little delay. The frame rate limits do nothing while it is on.");

    public static readonly NumberSetting FrameRateLimit = new NumberSetting("graphics.frame_rate_limit", SettingsTab.Graphics, DisplayGroup,
        "Frame rate limit", 0f, 0f, 360f, 1f, " FPS", "The most frames drawn each second while playing.", "No limit", 30f);

    public static readonly NumberSetting MenuFrameRateLimit = new NumberSetting("graphics.menu_frame_rate_limit", SettingsTab.Graphics, DisplayGroup,
        "Frame rate limit in menus", 60f, 30f, 240f, 1f, " FPS", "Keeps the graphics card cool while the game is paused.");

    public static readonly ChoiceSetting<GraphicsApiSetting.Api> GraphicsSystem = new ChoiceSetting<GraphicsApiSetting.Api>("graphics.graphics_system", SettingsTab.Graphics, DisplayGroup,
        "Graphics system", GraphicsApiSetting.Api.DirectX12, new[] { "DirectX 12", "DirectX 11", "Vulkan" }, "What the game uses to talk to the graphics card. Changes after a restart, which applying it offers.");

    public static readonly NumberSetting FieldOfView = new NumberSetting("graphics.field_of_view", SettingsTab.Graphics, "View",
        "Field of view", 90f, 60f, 130f, 1f, "\u00b0", "How wide you see.");

    public static readonly ChoiceSetting<FieldOfViewAxis> FieldOfViewMeasured = new ChoiceSetting<FieldOfViewAxis>("graphics.field_of_view_measured", SettingsTab.Graphics, "View",
        "Field of view measured", FieldOfViewAxis.Horizontal, new[] { "Horizontally", "Vertically" }, "Which way the number above is measured.");

    public static readonly NumberSetting WeaponFieldOfView = new NumberSetting("graphics.weapon_field_of_view", SettingsTab.Graphics, "View",
        "Weapon field of view", 50f, 30f, 90f, 1f, "\u00b0", "How large the weapon and arms look. Never changes with zoom.");

    public static readonly NumberSetting Brightness = new NumberSetting("graphics.brightness", SettingsTab.Graphics, "View",
        "Brightness", 0f, -50f, 50f, 1f, "", "Lightens or darkens the shadows most. Black and white stay as they are.");

    public static readonly NumberSetting Contrast = new NumberSetting("graphics.contrast", SettingsTab.Graphics, "View",
        "Contrast", 0f, -50f, 50f, 1f, "", "The difference between light and dark.");

    public static readonly NumberSetting ColorStrength = new NumberSetting("graphics.color_strength", SettingsTab.Graphics, "View",
        "Color strength", 0f, -50f, 50f, 1f, "", "Lower is grayer, higher is more vivid.");

    // The field of view as the vertical angle a camera uses, for the current screen shape.
    public static float WorldVerticalFov(float aspect)
    {
        float fov = FieldOfView.Value;
        if (FieldOfViewMeasured.Value == FieldOfViewAxis.Vertical) return fov;
        float h = fov * Mathf.Deg2Rad;
        return 2f * Mathf.Atan(Mathf.Tan(h * 0.5f) / Mathf.Max(0.01f, aspect)) * Mathf.Rad2Deg;
    }
}
