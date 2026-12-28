using Combat.Perks;
using UnityEngine;

// The Interface tab.
public static partial class GameSettings
{
    public enum CrosshairShape { Cross, Dot, Circle, Off }
    public enum DamageNumberChoice { All, CriticalOnly, Off }
    public enum EnemyHealthBarChoice { AimedAtOrHurt, HurtOnly, Off }
    public enum FrameRateCounterKind { Off, Simple, Detailed }

    // Full is the display the game was made with, so it has to match every default below.
    public static readonly PresetSetting DisplayPreset = new PresetSetting("interface.preset", SettingsTab.Interface, "Size and layout",
        "Display preset", new[] { "Full", "Reduced", "Minimal" }, 0, () => new[]
        {
            PresetSetting.Of(HitMarkers, true, true, false),
            PresetSetting.Of(StatusHitMarkers, true, false, false),
            PresetSetting.Of(DamageNumbers, DamageNumberChoice.All, DamageNumberChoice.All, DamageNumberChoice.Off),
            PresetSetting.Of(StatusDamageNumbers, true, false, false),
            PresetSetting.Of(RunningTotals, true, true, false),
            PresetSetting.Of(EnemyHealthBars, EnemyHealthBarChoice.AimedAtOrHurt, EnemyHealthBarChoice.HurtOnly, EnemyHealthBarChoice.Off),
            PresetSetting.Of(EnemyNames, true, false, false),
            PresetSetting.Of(BossMarker, true, true, true),
            PresetSetting.Of(RunProgress, true, true, true),
            PresetSetting.Of(ActivePerks, true, true, false),
            PresetSetting.Of(ExperienceBar, true, false, false),
            PresetSetting.Of(PickupMessages, true, true, false),
            PresetSetting.Of(PickupMessagesFrom, Rarity.Common, Rarity.Rare, Rarity.Rare),
            PresetSetting.Of(DamageRing, true, true, false),
        }, "Sets how much is shown. Minimal keeps health, ammunition, the run timer, the crosshair and the way to the boss. Changing one of them turns this to Custom. Sizes, colors and times stay as you set them.");

    public static readonly NumberSetting MenuSize = new NumberSetting("interface.menu_size", SettingsTab.Interface, "Size and layout",
        "Menu size", 100f, 75f, 125f, 5f, " %", "Changes when you let go of the slider. The inventory and the tier list stop growing once they fill the screen.");

    public static readonly NumberSetting DisplaySize = new NumberSetting("interface.display_size", SettingsTab.Interface, "Size and layout",
        "In-game display size", 100f, 50f, 150f, 5f, " %", "Health, ammunition, the run timer, enemy health bars and the rest. The crosshair has its own size.");

    public static readonly NumberSetting DisplayInset = new NumberSetting("interface.display_inset", SettingsTab.Interface, "Size and layout",
        "Distance from screen edges", 0f, 0f, 20f, 1f, " %", "Moves the display in from the left and right, for wide screens.");

    public static readonly NumberSetting DisplayOpacity = new NumberSetting("interface.display_opacity", SettingsTab.Interface, "Size and layout",
        "Display opacity", 100f, 20f, 100f, 5f, " %", "How solid the in-game display is. The crosshair has its own opacity.");

    public static readonly ChoiceSetting<CrosshairShape> Crosshair = new ChoiceSetting<CrosshairShape>("interface.crosshair", SettingsTab.Interface, "Crosshair",
        "Crosshair", CrosshairShape.Cross, new[] { "Cross", "Dot", "Circle", "Off" }, "The shape in the middle of the screen.");

    public static readonly NumberSetting CrosshairSize = new NumberSetting("interface.crosshair_size", SettingsTab.Interface, "Crosshair",
        "Crosshair size", 100f, 25f, 300f, 5f, " %", "");

    public static readonly ColorSetting CrosshairColor = new ColorSetting("interface.crosshair_color", SettingsTab.Interface, "Crosshair",
        "Crosshair color", "White", new[]
        {
            ("White", Color.white),
            ("Green", new Color(0.42f, 1f, 0.49f)),
            ("Cyan", new Color(0.42f, 0.91f, 1f)),
            ("Yellow", new Color(1f, 0.91f, 0.36f)),
            ("Red", new Color(1f, 0.35f, 0.3f)),
            ("Pink", new Color(1f, 0.56f, 0.85f))
        }, "");

    public static readonly NumberSetting CrosshairOpacity = new NumberSetting("interface.crosshair_opacity", SettingsTab.Interface, "Crosshair",
        "Crosshair opacity", 100f, 10f, 100f, 5f, " %", "");

    public static readonly SwitchSetting HideCrosshairWhileAiming = new SwitchSetting("interface.hide_crosshair_while_aiming", SettingsTab.Interface, "Crosshair",
        "Hide crosshair while aiming", true, "Leaves only the weapon's own sights.");

    public static readonly SwitchSetting HitMarkers = new SwitchSetting("interface.hit_markers", SettingsTab.Interface, "Crosshair",
        "Hit markers", true, "The mark in the middle of the screen when you hit or kill an enemy.");

    public static readonly SwitchSetting StatusHitMarkers = new SwitchSetting("interface.status_hit_markers", SettingsTab.Interface, "Crosshair",
        "Hit markers for status damage", true, "Also marks each tick of burn, poison and the rest.");

    public static readonly NumberSetting HitMarkerSize = new NumberSetting("interface.hit_marker_size", SettingsTab.Interface, "Crosshair",
        "Hit marker size", 100f, 50f, 200f, 5f, " %", "");

    public static readonly ChoiceSetting<DamageNumberChoice> DamageNumbers = new ChoiceSetting<DamageNumberChoice>("interface.damage_numbers", SettingsTab.Interface, "Damage numbers",
        "Damage numbers", DamageNumberChoice.All, new[] { "All", "Critical only", "Off" }, "Critical only shows critical and precision hits. Off also hides running totals.");

    public static readonly NumberSetting DamageNumberSize = new NumberSetting("interface.damage_number_size", SettingsTab.Interface, "Damage numbers",
        "Number size", 100f, 50f, 200f, 5f, " %", "");

    public static readonly NumberSetting DamageNumberTime = new NumberSetting("interface.damage_number_time", SettingsTab.Interface, "Damage numbers",
        "Number time on screen", 100f, 25f, 200f, 5f, " %", "Running totals stay for as long as the damage keeps coming.");

    public static readonly SwitchSetting StatusDamageNumbers = new SwitchSetting("interface.status_damage_numbers", SettingsTab.Interface, "Damage numbers",
        "Status damage numbers", true, "A number for each tick of burn, poison and the rest.");

    public static readonly SwitchSetting RunningTotals = new SwitchSetting("interface.running_totals", SettingsTab.Interface, "Damage numbers",
        "Running totals", true, "The number that adds up status damage on one enemy.");

    public static readonly SwitchSetting ShortNumbers = new SwitchSetting("interface.short_numbers", SettingsTab.Interface, "Damage numbers",
        "Short numbers", true, "1.450m in place of 1,450,000.");

    public static readonly ChoiceSetting<EnemyHealthBarChoice> EnemyHealthBars = new ChoiceSetting<EnemyHealthBarChoice>("interface.enemy_health_bars", SettingsTab.Interface, "Enemies",
        "Enemy health bars", EnemyHealthBarChoice.AimedAtOrHurt, new[] { "Aimed at or hurt", "Hurt only", "Off" }, "Bosses keep their own bar at the top of the screen.");

    public static readonly SwitchSetting EnemyNames = new SwitchSetting("interface.enemy_names", SettingsTab.Interface, "Enemies",
        "Enemy names", true, "Over the health bar. The rank icon stays.");

    public static readonly NumberSetting HealthBarTime = new NumberSetting("interface.health_bar_time", SettingsTab.Interface, "Enemies",
        "Health bar time on screen", 3f, 0f, 10f, 0.5f, " s", "How long a bar stays after you last aimed at or hurt the enemy.");

    public static readonly NumberSetting HealthBarDistance = new NumberSetting("interface.health_bar_distance", SettingsTab.Interface, "Enemies",
        "Health bar distance", 120f, 20f, 200f, 5f, " m", "How far away aiming shows a bar. Hurting an enemy shows it at any distance.");

    public static readonly NumberSetting MostHealthBars = new NumberSetting("interface.most_health_bars", SettingsTab.Interface, "Enemies",
        "Most health bars at once", 24f, 1f, 40f, 1f, "", "The enemy you aim at always gets one.");

    public static readonly SwitchSetting BossMarker = new SwitchSetting("interface.boss_marker", SettingsTab.Interface, "Enemies",
        "Boss marker", true, "Points the way to a boss that is waiting for you.");

    public static readonly SwitchSetting FadeBossMarkerWhileAiming = new SwitchSetting("interface.fade_boss_marker_while_aiming", SettingsTab.Interface, "Enemies",
        "Fade the boss marker while aiming", true, "Keeps your sights clear.");

    public static readonly SwitchSetting RunProgress = new SwitchSetting("interface.run_progress", SettingsTab.Interface, "Show on screen",
        "Run timer and progress", true, "The tier, time left and progress in the top right corner.");

    public static readonly SwitchSetting ActivePerks = new SwitchSetting("interface.active_perks", SettingsTab.Interface, "Show on screen",
        "Active perks", true, "The perks doing something right now, over your health.");

    public static readonly SwitchSetting ExperienceBar = new SwitchSetting("interface.experience_bar", SettingsTab.Interface, "Show on screen",
        "Experience bar", true, "Level-up messages still show.");

    public static readonly SwitchSetting PickupMessages = new SwitchSetting("interface.pickup_messages", SettingsTab.Interface, "Show on screen",
        "Pickup messages", true, "Items, Gold and the rest as you pick them up. Run and level-up messages still show.");

    public static readonly ChoiceSetting<Rarity> PickupMessagesFrom = new ChoiceSetting<Rarity>("interface.pickup_messages_from", SettingsTab.Interface, "Show on screen",
        "Pickup messages from", Rarity.Common, new[] { "Common", "Uncommon", "Rare", "Legendary", "Mythic" }, "Items below this rarity are picked up without a message.");

    public static readonly NumberSetting PickupMessageTime = new NumberSetting("interface.pickup_message_time", SettingsTab.Interface, "Show on screen",
        "Pickup message time", 3f, 1f, 10f, 0.5f, " s", "Also used for run and level-up messages.");

    public static readonly SwitchSetting DamageRing = new SwitchSetting("interface.damage_ring", SettingsTab.Interface, "Show on screen",
        "Damage direction ring", true, "The red arcs that point to whoever hit you.");

    public static readonly ChoiceSetting<FrameRateCounterKind> FrameRateCounter = new ChoiceSetting<FrameRateCounterKind>("interface.frame_rate_counter", SettingsTab.Interface, "Show on screen",
        "Frame rate counter", FrameRateCounterKind.Off, new[] { "Off", "Simple", "Detailed" }, "Frames drawn each second, in the top left corner. Detailed adds how long the average and the slowest frame took.");
}
