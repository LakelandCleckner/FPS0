// The Controls tab.
public static partial class GameSettings
{
    public enum AimSensitivityMode { MatchFieldOfView, Flat }

    private static readonly string[] InputModeLabels = { "Hold", "Toggle", "Hybrid" };

    public static readonly NumberSetting MouseSensitivity = new NumberSetting("controls.mouse_sensitivity", SettingsTab.Controls, "Mouse",
        "Mouse sensitivity", 0.1f, 0.01f, 1f, 0.005f, "", "Degrees turned per mouse count.");

    public static readonly ChoiceSetting<AimSensitivityMode> AimSensitivity = new ChoiceSetting<AimSensitivityMode>("controls.aim_sensitivity", SettingsTab.Controls, "Aiming",
        "Aiming sensitivity", AimSensitivityMode.MatchFieldOfView, new[] { "Match field of view", "Flat" }, "Match keeps the same feel at every zoom. Flat uses one multiplier.");

    public static readonly NumberSetting AimMatchPoint = new NumberSetting("controls.aim_match_point", SettingsTab.Controls, "Aiming",
        "Match point", 178f, 0f, 200f, 1f, " %", "Where on the screen the aiming and normal feel are the same. 0 is the center. 178 is the left and right edge on a 16:9 screen.");

    public static readonly NumberSetting AimFlatMultiplier = new NumberSetting("controls.aim_flat_multiplier", SettingsTab.Controls, "Aiming",
        "Flat aiming multiplier", 1f, 0.1f, 2f, 0.05f, "", "Used when aiming sensitivity is Flat.");

    public static readonly NumberSetting AimExtraMultiplier = new NumberSetting("controls.aim_extra_multiplier", SettingsTab.Controls, "Aiming",
        "Extra aiming multiplier", 1f, 0.1f, 2f, 0.05f, "", "Applied on top of either choice.");

    public static readonly ChoiceSetting<InputMode> AimMode = new ChoiceSetting<InputMode>("controls.aim_mode", SettingsTab.Controls, "Aiming",
        "Aim", InputMode.Hold, InputModeLabels, "Hybrid: a quick press toggles, a longer press holds.");

    public static readonly ChoiceSetting<InputMode> CrouchMode = new ChoiceSetting<InputMode>("controls.crouch_mode", SettingsTab.Controls, "Movement",
        "Crouch", InputMode.Hold, InputModeLabels, "Hybrid: a quick press toggles, a longer press holds.");

    public static readonly NumberSetting HybridPressTime = new NumberSetting("controls.hybrid_press_time", SettingsTab.Controls, "Movement",
        "Hybrid press time", 0.2f, 0.05f, 0.5f, 0.01f, " s", "Presses shorter than this toggle; longer ones hold.");
}
