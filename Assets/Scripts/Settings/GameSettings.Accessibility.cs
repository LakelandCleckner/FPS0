using UnityEngine;

// The Accessibility tab.
public static partial class GameSettings
{
    public enum ColorSetKind { Normal, RedGreen, BlueYellow, Custom }
    public enum WorldFilterKind { Off, RedWeak, GreenWeak, BlueWeak }

    // Named colors for the Custom color set. Has to stay above the settings that use it.
    private static readonly (string, Color)[] CustomColors =
    {
        ("Red", new Color(0.95f, 0.25f, 0.22f)),
        ("Orange", new Color(1f, 0.55f, 0.12f)),
        ("Brown", new Color(0.65f, 0.42f, 0.22f)),
        ("Yellow", new Color(1f, 0.88f, 0.3f)),
        ("Lime", new Color(0.66f, 0.95f, 0.25f)),
        ("Green", new Color(0.3f, 0.75f, 0.35f)),
        ("Teal", new Color(0.1f, 0.7f, 0.62f)),
        ("Cyan", new Color(0.35f, 0.88f, 1f)),
        ("Blue", new Color(0.3f, 0.55f, 1f)),
        ("Purple", new Color(0.7f, 0.42f, 1f)),
        ("Pink", new Color(1f, 0.5f, 0.8f)),
        ("Gray", new Color(0.6f, 0.63f, 0.67f)),
        ("White", new Color(0.95f, 0.95f, 0.95f))
    };

    public static readonly NumberSetting CameraKick = new NumberSetting("accessibility.camera_kick", SettingsTab.Accessibility, "Motion",
        "Camera kick when hit", 100f, 0f, 100f, 5f, " %", "How far the view tips when an enemy hits you.");

    public static readonly NumberSetting Flashes = new NumberSetting("accessibility.flashes", SettingsTab.Accessibility, "Motion",
        "Flashes", 100f, 0f, 100f, 5f, " %", "How bright the flashes of blasts and hits are, and how much shields and blast warnings flicker. At 0 % a blast is still faintly visible, so you can see how far it reaches.");

    public static readonly SwitchSetting MenuAnimations = new SwitchSetting("accessibility.menu_animations", SettingsTab.Accessibility, "Motion",
        "Menu animations", true, "Items and messages slide into place. Off makes them appear there.");

    public static readonly NumberSetting TextSize = new NumberSetting("accessibility.text_size", SettingsTab.Accessibility, "Reading",
        "Text size", 100f, 80f, 150f, 5f, " %", "Text in menus. Text that has no room to grow stays the size that fits. Menu size and In-game display size on the Interface tab make everything larger.");

    public static readonly SwitchSetting SolidMenuBackground = new SwitchSetting("accessibility.solid_menu_background", SettingsTab.Accessibility, "Reading",
        "Solid menu background", false, "Menus no longer show the game behind them. These settings still do while you change something that affects the picture.");

    public static readonly SwitchSetting RarityDots = new SwitchSetting("accessibility.rarity_dots", SettingsTab.Accessibility, "Reading",
        "Rarity dots", true, "One dot on Common items up to five on Mythic, so rarity can be read without color.");

    public static readonly ChoiceSetting<ColorSetKind> ColorSet = new ChoiceSetting<ColorSetKind>("accessibility.color_set", SettingsTab.Accessibility, "Color",
        "Color set", ColorSetKind.Normal, new[] { "Normal", "Red and green", "Blue and yellow", "Custom" },
        "Changes the colors of rarity, damage elements, enemy ranks and better or worse stats together. Red and green is for protanopia and deuteranopia, Blue and yellow for tritanopia. Custom uses the colors further down.");

    public static readonly ChoiceSetting<WorldFilterKind> WorldFilter = new ChoiceSetting<WorldFilterKind>("accessibility.world_filter", SettingsTab.Accessibility, "Color",
        "World color filter", WorldFilterKind.Off, new[] { "Off", "Red weak", "Green weak", "Blue weak" },
        "Shifts the colors you can't tell apart, over the whole game picture. Red weak is for protanopia, Green weak for deuteranopia, Blue weak for tritanopia. Menus and the in-game display use the color set instead.");

    public static readonly NumberSetting WorldFilterStrength = new NumberSetting("accessibility.world_filter_strength", SettingsTab.Accessibility, "Color",
        "World color filter strength", 100f, 10f, 100f, 5f, " %", "Lower it if the filter looks too strong. Only used while the world color filter is on.");

    public static readonly ColorSetting EnemyOutline = new ColorSetting("accessibility.enemy_outline", SettingsTab.Accessibility, "Color",
        "Enemy outline", ColorSetting.Off, new[]
        {
            ("Red", new Color(1f, 0.15f, 0.1f)),
            ("Yellow", new Color(1f, 0.9f, 0.1f)),
            ("Cyan", new Color(0.1f, 0.9f, 1f)),
            ("White", Color.white)
        }, "A line around living enemies. It doesn't show through walls.", canBeOff: true);

    public static readonly ColorSetting DamageRingColor = new ColorSetting("accessibility.damage_ring_color", SettingsTab.Accessibility, "Color",
        "Damage ring color", "Red", new[]
        {
            ("Red", new Color(0.9f, 0.12f, 0.1f)),
            ("Orange", new Color(1f, 0.55f, 0.1f)),
            ("Yellow", new Color(1f, 0.9f, 0.25f)),
            ("Cyan", new Color(0.3f, 0.9f, 1f)),
            ("White", Color.white)
        }, "The ring around the crosshair that points to whoever hit you.");

    public static readonly ColorSetting CommonColor = CustomColor("common", "Common items", "Gray");
    public static readonly ColorSetting UncommonColor = CustomColor("uncommon", "Uncommon items", "Green");
    public static readonly ColorSetting RareColor = CustomColor("rare", "Rare items", "Blue");
    public static readonly ColorSetting LegendaryColor = CustomColor("legendary", "Legendary items", "Purple");
    public static readonly ColorSetting MythicColor = CustomColor("mythic", "Mythic items", "Yellow");
    public static readonly ColorSetting BallisticColor = CustomColor("ballistic", "Ballistic damage", "White");
    public static readonly ColorSetting FireColor = CustomColor("fire", "Fire damage", "Orange");
    public static readonly ColorSetting FrostColor = CustomColor("frost", "Frost damage", "Cyan");
    public static readonly ColorSetting ShockColor = CustomColor("shock", "Shock damage", "Purple");
    public static readonly ColorSetting ToxicColor = CustomColor("toxic", "Toxic damage", "Green");
    public static readonly ColorSetting MinorColor = CustomColor("minor", "Minor enemies", "Red");
    public static readonly ColorSetting MajorColor = CustomColor("major", "Major enemies", "Orange");
    public static readonly ColorSetting EliteColor = CustomColor("elite", "Elite enemies", "Purple");
    public static readonly ColorSetting MinibossColor = CustomColor("miniboss", "Miniboss enemies", "Yellow");
    public static readonly ColorSetting BossColor = CustomColor("boss", "Boss enemies", "Green");
    public static readonly ColorSetting BetterColor = CustomColor("better", "Better stats", "Green");
    public static readonly ColorSetting WorseColor = CustomColor("worse", "Worse stats", "Red");

    public static readonly SwitchSetting PressInsteadOfHold = new SwitchSetting("accessibility.press_instead_of_hold", SettingsTab.Accessibility, "Hands",
        "Press twice instead of holding", false, "Scrapping an item takes two presses of the key, so it never has to be held.");

    public static readonly SwitchSetting HoldToKeepFiring = new SwitchSetting("accessibility.hold_to_keep_firing", SettingsTab.Accessibility, "Hands",
        "Hold fire to keep firing", false, "Every weapon keeps firing while the fire key is held, also the ones that fire once per press.");

    private static ColorSetting CustomColor(string id, string name, string normal) =>
        new ColorSetting("accessibility.custom_color." + id, SettingsTab.Accessibility, "Custom colors",
            name, normal, CustomColors, "The colors below are your custom colors. Changing one sets Color set to Custom, which is when the game uses them.");
}
