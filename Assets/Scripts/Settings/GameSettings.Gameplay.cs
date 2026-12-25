// The Gameplay tab.
public static partial class GameSettings
{
    public static readonly SwitchSetting PauseWhenUnfocused = new SwitchSetting("gameplay.pause_when_unfocused", SettingsTab.Gameplay, "Pausing",
        "Pause when the game loses focus", true, "Opens the pause menu when you switch to another window.");

    public static readonly SwitchSetting RunInBackground = new SwitchSetting("gameplay.run_in_background", SettingsTab.Gameplay, "Pausing",
        "Keep running in the background", false, "The game keeps going while another window is in front.");

    public static readonly SwitchSetting ReloadWhenEmpty = new SwitchSetting("gameplay.reload_when_empty", SettingsTab.Gameplay, "Convenience",
        "Reload when the magazine is empty", false, "Starts a reload on its own after the last shot.");

    public static readonly NumberSetting ScrapHoldTime = new NumberSetting("gameplay.scrap_hold_time", SettingsTab.Gameplay, "Convenience",
        "Hold time to scrap", 1f, 0.3f, 3f, 0.1f, " s", "How long to hold the key before an item is scrapped.");

    public static readonly NumberSetting ScrapHoldTimeBest = new NumberSetting("gameplay.scrap_hold_time_best", SettingsTab.Gameplay, "Convenience",
        "Hold time to scrap Legendary and Mythic", 2f, 0.5f, 5f, 0.1f, " s", "A longer hold for your best items.");

    public static readonly SwitchSetting AskBeforeGivingUp = new SwitchSetting("gameplay.ask_before_giving_up", SettingsTab.Gameplay, "Convenience",
        "Ask before giving up a run", true, "Shows a confirm card first.");

    public static readonly SwitchSetting AskBeforeQuitting = new SwitchSetting("gameplay.ask_before_quitting", SettingsTab.Gameplay, "Convenience",
        "Ask before quitting", true, "Shows a confirm card first.");
}
