// The Audio tab.
public static partial class GameSettings
{
    public static readonly NumberSetting OverallVolume = Volume("overall", "Overall", 100f, "Everything in the game.");
    public static readonly NumberSetting MusicVolume = Volume("music", "Music", 70f, "Music in the Hub, on maps and at bosses.");
    public static readonly NumberSetting AmbienceVolume = Volume("ambience", "Ambience", 80f, "The background of maps and the Hub.");
    public static readonly NumberSetting YourWeaponsVolume = Volume("your_weapons", "Your weapons", 100f, "Shots, reloads and empty clicks.");
    public static readonly NumberSetting EnemyWeaponsVolume = Volume("enemy_weapons", "Enemy weapons", 100f, "Enemy shots.");
    public static readonly NumberSetting EnemiesVolume = Volume("enemies", "Enemies", 100f, "Growls, footsteps and attacks.");
    public static readonly NumberSetting ExplosionsAndElementsVolume = Volume("explosions_and_elements", "Explosions and elements", 100f, "Blasts, shields, burning and ground pools.");
    public static readonly NumberSetting HitsAndKillsVolume = Volume("hits_and_kills", "Hit and kill sounds", 100f, "Hits, precision hits, status damage and kills.");
    public static readonly NumberSetting YourCharacterVolume = Volume("your_character", "Your character", 100f, "Footsteps, being hurt and low health.");
    public static readonly NumberSetting PickupsAndWorldVolume = Volume("pickups_and_world", "Pickups and world", 100f, "Loot, chests and doors.");
    public static readonly NumberSetting InterfaceVolume = Volume("interface", "Interface", 80f, "Menus and buttons.");

    public static readonly SwitchSetting StatusDamageSounds = new SwitchSetting("audio.status_damage_sounds", SettingsTab.Audio, "Options",
        "Status damage sounds", true, "A sound each time burning, poison and the like deal damage.");

    public static readonly SwitchSetting PrecisionHitSound = new SwitchSetting("audio.precision_hit_sound", SettingsTab.Audio, "Options",
        "Precision hit sound", true, "A different sound for precision hits. Off plays the normal hit sound.");

    public static readonly SwitchSetting MonoSound = new SwitchSetting("audio.mono_sound", SettingsTab.Audio, "Options",
        "Mono sound", false, "The same sound in both ears. Changing it cuts off what is playing.");

    public static readonly SwitchSetting MuteInBackground = new SwitchSetting("audio.mute_in_background", SettingsTab.Audio, "Options",
        "Mute in the background", true, "Silent while another window is in front. Only matters with Keep running in the background on the Gameplay tab.");

    // 100 is as loud as the sound was made, 0 is silent.
    private static NumberSetting Volume(string id, string name, float defaultValue, string note) =>
        new NumberSetting("audio.volume." + id, SettingsTab.Audio, "Volume", name, defaultValue, 0f, 100f, 1f, " %", note);
}
