// The Accessibility tab.
public static partial class GameSettings
{
    public enum ColorSetKind { Normal, RedGreen, BlueYellow, Custom }
    // Colors for the Custom color set
    public enum NamedColor { Red, Orange, Brown, Yellow, Lime, Green, Teal, Cyan, Blue, Purple, Pink, Gray, White }
    public enum WorldFilterKind { Off, RedWeak, GreenWeak, BlueWeak }
    public enum DamageRingColorChoice { Red, Orange, Yellow, Cyan, White }
    public enum EnemyOutlineChoice { Off, Red, Yellow, Cyan, White }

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

    public static readonly ChoiceSetting<EnemyOutlineChoice> EnemyOutline = new ChoiceSetting<EnemyOutlineChoice>("accessibility.enemy_outline", SettingsTab.Accessibility, "Color",
        "Enemy outline", EnemyOutlineChoice.Off, new[] { "Off", "Red", "Yellow", "Cyan", "White" }, "A line around living enemies. It doesn't show through walls.");

    public static readonly ChoiceSetting<DamageRingColorChoice> DamageRingColor = new ChoiceSetting<DamageRingColorChoice>("accessibility.damage_ring_color", SettingsTab.Accessibility, "Color",
        "Damage ring color", DamageRingColorChoice.Red, new[] { "Red", "Orange", "Yellow", "Cyan", "White" }, "The ring around the crosshair that points to whoever hit you.");

    public static readonly ChoiceSetting<NamedColor> CommonColor = CustomColor("common", "Common items", NamedColor.Gray);
    public static readonly ChoiceSetting<NamedColor> UncommonColor = CustomColor("uncommon", "Uncommon items", NamedColor.Green);
    public static readonly ChoiceSetting<NamedColor> RareColor = CustomColor("rare", "Rare items", NamedColor.Blue);
    public static readonly ChoiceSetting<NamedColor> LegendaryColor = CustomColor("legendary", "Legendary items", NamedColor.Purple);
    public static readonly ChoiceSetting<NamedColor> MythicColor = CustomColor("mythic", "Mythic items", NamedColor.Yellow);
    public static readonly ChoiceSetting<NamedColor> BallisticColor = CustomColor("ballistic", "Ballistic damage", NamedColor.White);
    public static readonly ChoiceSetting<NamedColor> FireColor = CustomColor("fire", "Fire damage", NamedColor.Orange);
    public static readonly ChoiceSetting<NamedColor> FrostColor = CustomColor("frost", "Frost damage", NamedColor.Cyan);
    public static readonly ChoiceSetting<NamedColor> ShockColor = CustomColor("shock", "Shock damage", NamedColor.Purple);
    public static readonly ChoiceSetting<NamedColor> ToxicColor = CustomColor("toxic", "Toxic damage", NamedColor.Green);
    public static readonly ChoiceSetting<NamedColor> MinorColor = CustomColor("minor", "Minor enemies", NamedColor.Red);
    public static readonly ChoiceSetting<NamedColor> MajorColor = CustomColor("major", "Major enemies", NamedColor.Orange);
    public static readonly ChoiceSetting<NamedColor> EliteColor = CustomColor("elite", "Elite enemies", NamedColor.Purple);
    public static readonly ChoiceSetting<NamedColor> MinibossColor = CustomColor("miniboss", "Miniboss enemies", NamedColor.Yellow);
    public static readonly ChoiceSetting<NamedColor> BossColor = CustomColor("boss", "Boss enemies", NamedColor.Green);
    public static readonly ChoiceSetting<NamedColor> BetterColor = CustomColor("better", "Better stats", NamedColor.Green);
    public static readonly ChoiceSetting<NamedColor> WorseColor = CustomColor("worse", "Worse stats", NamedColor.Red);

    public static readonly SwitchSetting PressInsteadOfHold = new SwitchSetting("accessibility.press_instead_of_hold", SettingsTab.Accessibility, "Hands",
        "Press twice instead of holding", false, "Scrapping an item takes two presses of the key, so it never has to be held.");

    public static readonly SwitchSetting HoldToKeepFiring = new SwitchSetting("accessibility.hold_to_keep_firing", SettingsTab.Accessibility, "Hands",
        "Hold fire to keep firing", false, "Every weapon keeps firing while the fire key is held, also the ones that fire once per press.");

    private static ChoiceSetting<NamedColor> CustomColor(string id, string name, NamedColor normal) =>
        new ChoiceSetting<NamedColor>("accessibility.custom_color." + id, SettingsTab.Accessibility, "Custom colors",
            name, normal, System.Enum.GetNames(typeof(NamedColor)), "The colors below are your custom colors. The game uses them while Color set is Custom.");
}
