using UnityEngine;

// The Graphics tab.
public static partial class GameSettings
{
    public enum WindowKind { FullScreen, Borderless, Window }
    public enum VerticalSyncMode { Off, On, HalfRate }
    public enum FieldOfViewAxis { Horizontal, Vertical }
    public enum UpscalingKind { Automatic, Smooth, SharpPixels, SuperResolution }
    public enum EdgeSmoothingKind { Off, Fast, Medium, High, TwoSamples, FourSamples, EightSamples }
    public enum TextureDetailLevel { Quarter, Half, Full }
    public enum AngledTextures { Off, On, ForcedOn }
    public enum ShadowSharpnessLevel { Pixels1024, Pixels2048, Pixels4096 }
    public enum ShadowStepCount { One, Two, Four }
    public enum ShadowEdgeKind { Hard, Low, Medium, High }
    public enum CornerShadingLevel { Off, Low, Medium, High }
    public enum StatusEffectDetail { Low, Medium, High }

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

    // High is the look the game was made with, so it has to match every default below.
    public static readonly PresetSetting QualityPreset = new PresetSetting("graphics.preset", SettingsTab.Graphics, "Quality",
        "Preset", new[] { "Low", "Medium", "High", "Highest" }, 2, () => new[]
        {
            PresetSetting.Of(RenderScale, 75f, 100f, 100f, 100f),
            PresetSetting.Of(Upscaling, UpscalingKind.SuperResolution, UpscalingKind.Automatic, UpscalingKind.Automatic, UpscalingKind.Automatic),
            PresetSetting.Of(EdgeSmoothing, EdgeSmoothingKind.Off, EdgeSmoothingKind.Off, EdgeSmoothingKind.Off, EdgeSmoothingKind.FourSamples),
            PresetSetting.Of(TextureDetail, TextureDetailLevel.Half, TextureDetailLevel.Full, TextureDetailLevel.Full, TextureDetailLevel.Full),
            PresetSetting.Of(TextureSharpness, AngledTextures.Off, AngledTextures.On, AngledTextures.ForcedOn, AngledTextures.ForcedOn),
            PresetSetting.Of(SunShadows, true, true, true, true),
            PresetSetting.Of(ShadowSharpness, ShadowSharpnessLevel.Pixels1024, ShadowSharpnessLevel.Pixels2048, ShadowSharpnessLevel.Pixels2048, ShadowSharpnessLevel.Pixels4096),
            PresetSetting.Of(ShadowDistance, 30f, 40f, 50f, 80f),
            PresetSetting.Of(ShadowSteps, ShadowStepCount.Two, ShadowStepCount.Two, ShadowStepCount.Four, ShadowStepCount.Four),
            PresetSetting.Of(ShadowEdges, ShadowEdgeKind.Hard, ShadowEdgeKind.Low, ShadowEdgeKind.Low, ShadowEdgeKind.High),
            PresetSetting.Of(CornerShading, CornerShadingLevel.Off, CornerShadingLevel.Medium, CornerShadingLevel.High, CornerShadingLevel.High),
            PresetSetting.Of(BodiesKept, 15f, 30f, 50f, 75f),
            PresetSetting.Of(ParticleAmount, 50f, 75f, 100f, 100f),
            PresetSetting.Of(EnemyStatusEffects, StatusEffectDetail.Low, StatusEffectDetail.Medium, StatusEffectDetail.High, StatusEffectDetail.High),
        }, "Sets the quality, shadow, body and particle settings below. Changing one of them turns this to Custom. Matters of taste, such as glow and motion blur, stay as you set them.");

    public static readonly NumberSetting RenderScale = new NumberSetting("graphics.render_scale", SettingsTab.Graphics, "Quality",
        "Render scale", 100f, 50f, 200f, 5f, " %", "Draws the game smaller or larger than the screen, then fits it. Lower is faster, higher is smoother. Menus stay sharp.");

    public static readonly ChoiceSetting<UpscalingKind> Upscaling = new ChoiceSetting<UpscalingKind>("graphics.upscaling", SettingsTab.Graphics, "Quality",
        "Upscaling", UpscalingKind.Automatic, new[] { "Automatic", "Smooth", "Sharp pixels", "FidelityFX Super Resolution 1" }, "How a render scale under 100 % is stretched to the screen. FidelityFX Super Resolution 1 also sharpens at 100 %.");

    public static readonly NumberSetting UpscalingSharpness = new NumberSetting("graphics.upscaling_sharpness", SettingsTab.Graphics, "Quality",
        "Upscaling sharpness", 92f, 0f, 100f, 1f, " %", "Only used with FidelityFX Super Resolution 1.");

    public static readonly ChoiceSetting<EdgeSmoothingKind> EdgeSmoothing = new ChoiceSetting<EdgeSmoothingKind>("graphics.edge_smoothing", SettingsTab.Graphics, "Quality",
        "Edge smoothing", EdgeSmoothingKind.Off, new[] { "Off", "Fast (FXAA)", "Medium (SMAA)", "High (SMAA)", "2x MSAA", "4x MSAA", "8x MSAA" }, "Smooths jagged edges. FXAA softens the whole picture a little, SMAA leaves out your weapon, and MSAA is the cleanest and costs the most.");

    public static readonly ChoiceSetting<TextureDetailLevel> TextureDetail = new ChoiceSetting<TextureDetailLevel>("graphics.texture_detail", SettingsTab.Graphics, "Quality",
        "Texture detail", TextureDetailLevel.Full, new[] { "Quarter", "Half", "Full" }, "Lower uses less graphics memory.");

    public static readonly ChoiceSetting<AngledTextures> TextureSharpness = new ChoiceSetting<AngledTextures>("graphics.texture_sharpness", SettingsTab.Graphics, "Quality",
        "Texture sharpness at an angle", AngledTextures.ForcedOn, new[] { "Off", "On", "Forced on" }, "Keeps floors and roads sharp in the distance. On leaves it to each texture, Forced on uses it for all of them.");

    public static readonly SwitchSetting SunShadows = new SwitchSetting("graphics.sun_shadows", SettingsTab.Graphics, "Shadows and light",
        "Sun shadows", true, "Off is much faster, but you no longer see the shadow of an enemy around a corner.");

    public static readonly ChoiceSetting<ShadowSharpnessLevel> ShadowSharpness = new ChoiceSetting<ShadowSharpnessLevel>("graphics.shadow_sharpness", SettingsTab.Graphics, "Shadows and light",
        "Shadow sharpness", ShadowSharpnessLevel.Pixels2048, new[] { "1024", "2048", "4096" }, "The size of the picture shadows are drawn from, in pixels.");

    public static readonly NumberSetting ShadowDistance = new NumberSetting("graphics.shadow_distance", SettingsTab.Graphics, "Shadows and light",
        "Shadow distance", 50f, 10f, 150f, 5f, " m", "How far away things still have a shadow. Farther also makes near shadows less sharp.");

    public static readonly ChoiceSetting<ShadowStepCount> ShadowSteps = new ChoiceSetting<ShadowStepCount>("graphics.shadow_steps", SettingsTab.Graphics, "Shadows and light",
        "Shadow steps", ShadowStepCount.Four, new[] { "1", "2", "4" }, "More steps keep near shadows sharp, and draw everything that casts a shadow more often.");

    public static readonly ChoiceSetting<ShadowEdgeKind> ShadowEdges = new ChoiceSetting<ShadowEdgeKind>("graphics.shadow_edges", SettingsTab.Graphics, "Shadows and light",
        "Shadow edges", ShadowEdgeKind.Low, new[] { "Hard", "Slightly soft", "Soft", "Softest" }, "How softly shadows fade at the edge.");

    public static readonly ChoiceSetting<CornerShadingLevel> CornerShading = new ChoiceSetting<CornerShadingLevel>("graphics.corner_shading", SettingsTab.Graphics, "Shadows and light",
        "Corner shading", CornerShadingLevel.High, new[] { "Off", "Low", "Medium", "High" }, "Soft darkening where surfaces meet, also called ambient occlusion.");

    public static readonly NumberSetting CornerShadingStrength = new NumberSetting("graphics.corner_shading_strength", SettingsTab.Graphics, "Shadows and light",
        "Corner shading strength", 40f, 5f, 100f, 5f, " %", "How dark the corners get. Not used while corner shading is off.");

    public static readonly NumberSetting Glow = new NumberSetting("graphics.glow", SettingsTab.Graphics, "Screen effects",
        "Glow", 100f, 0f, 200f, 5f, " %", "Bright things bleed light, also called bloom. 100 % is the game's normal look.");

    public static readonly NumberSetting DarkCorners = new NumberSetting("graphics.dark_corners", SettingsTab.Graphics, "Screen effects",
        "Dark screen corners", 100f, 0f, 200f, 5f, " %", "Also called vignette. 100 % is the game's normal look.");

    public static readonly NumberSetting MotionBlur = new NumberSetting("graphics.motion_blur", SettingsTab.Graphics, "Screen effects",
        "Motion blur", 0f, 0f, 100f, 5f, " %", "Blurs the world while you turn or move. Your weapon stays sharp.");

    public static readonly NumberSetting BodiesKept = new NumberSetting("graphics.bodies_kept", SettingsTab.Graphics, "Effects and bodies",
        "Bodies kept on the ground", 50f, 5f, 100f, 5f, "", "Past this number the oldest body sinks away.");

    public static readonly NumberSetting ParticleAmount = new NumberSetting("graphics.particle_amount", SettingsTab.Graphics, "Effects and bodies",
        "Particle amount", 100f, 25f, 100f, 5f, " %", "Sparks, smoke, drops and debris. Flashes and shockwaves always show in full, so you can still see where a blast is and how far it reaches.");

    public static readonly ChoiceSetting<StatusEffectDetail> EnemyStatusEffects = new ChoiceSetting<StatusEffectDetail>("graphics.enemy_status_effects", SettingsTab.Graphics, "Effects and bodies",
        "Enemy status effects", StatusEffectDetail.High, new[] { "Low", "Medium", "High" }, "How many statuses, such as burning or poisoned, cover an enemy's body at once: 1, 2 or 3, strongest first. Lower also thins the particles around it, but every status keeps some.");

    public static readonly SwitchSetting Tracers = new SwitchSetting("graphics.tracers", SettingsTab.Graphics, "Effects and bodies",
        "Tracers and trails", true, "The lines and element trails behind shots, yours and the enemies'. Bullets and hits still show.");

    // The field of view as the vertical angle a camera uses, for the current screen shape.
    public static float WorldVerticalFov(float aspect)
    {
        float fov = FieldOfView.Value;
        if (FieldOfViewMeasured.Value == FieldOfViewAxis.Vertical) return fov;
        float h = fov * Mathf.Deg2Rad;
        return 2f * Mathf.Atan(Mathf.Tan(h * 0.5f) / Mathf.Max(0.01f, aspect)) * Mathf.Rad2Deg;
    }
}
