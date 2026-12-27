using System.Collections.Generic;
using System.Linq;

public enum LookResponse { Linear, Smooth, Steep }

// The Controller tab.
public static partial class GameSettings
{
    private const string PlayButtons = "Buttons while playing", MenuButtons = "Buttons in menus";

    // Its own list, since the Controls tab's may not exist yet when these are made
    private static string[] HoldLabels => new[] { "Hold", "Toggle", "Hybrid" };

    public static IEnumerable<ButtonSetting> Buttons => All.OfType<ButtonSetting>();

    public static readonly NumberSetting StickLookSpeed = new NumberSetting("controller.look_speed", SettingsTab.Controller, "Sticks",
        "Horizontal look speed", 180f, 30f, 500f, 5f, "\u00b0 / s", "Turn speed with the stick fully pushed.");

    public static readonly NumberSetting StickLookSpeedVertical = new NumberSetting("controller.look_speed_vertical", SettingsTab.Controller, "Sticks",
        "Vertical look speed", 120f, 30f, 500f, 5f, "\u00b0 / s", "Look up and down speed with the stick fully pushed.");

    public static readonly NumberSetting StickAimSpeed = new NumberSetting("controller.aim_look_speed", SettingsTab.Controller, "Sticks",
        "Aiming look speed", 60f, 10f, 150f, 5f, " %", "Look speed while aiming, as it looks on the screen. Sights that zoom in more slow it further, so every sight feels the same.");

    public static readonly NumberSetting LeftStickDeadZone = new NumberSetting("controller.left_dead_zone", SettingsTab.Controller, "Sticks",
        "Left stick dead zone", 12f, 0f, 40f, 1f, " %", "How far the stick moves before the game reacts. Raise it if you move without touching the stick.");

    public static readonly NumberSetting RightStickDeadZone = new NumberSetting("controller.right_dead_zone", SettingsTab.Controller, "Sticks",
        "Right stick dead zone", 10f, 0f, 40f, 1f, " %", "How far the stick moves before the game reacts. Raise it if the view drifts on its own.");

    public static readonly ChoiceSetting<LookResponse> StickResponse = new ChoiceSetting<LookResponse>("controller.look_response", SettingsTab.Controller, "Sticks",
        "Look response", LookResponse.Smooth, new[] { "Linear", "Smooth", "Steep" }, "How look speed builds as the stick moves out. Smooth and Steep are slower near the middle, for finer aim.");

    public static readonly SwitchSetting StickInvertVertical = new SwitchSetting("controller.invert_vertical_look", SettingsTab.Controller, "Sticks",
        "Invert vertical look", false, "Pushing the stick up looks down.");

    public static readonly SwitchSetting SwapSticks = new SwitchSetting("controller.swap_sticks", SettingsTab.Controller, "Sticks",
        "Swap sticks", false, "Move with the right stick, look with the left. Menus keep the left stick.");

    public static readonly ChoiceSetting<InputMode> ButtonAimMode = new ChoiceSetting<InputMode>("controller.aim_mode", SettingsTab.Controller, "Hold or toggle",
        "Aim", InputMode.Hold, HoldLabels, "Used instead of the choice on the Controls tab while you play with a controller.");

    public static readonly ChoiceSetting<InputMode> ButtonCrouchMode = new ChoiceSetting<InputMode>("controller.crouch_mode", SettingsTab.Controller, "Hold or toggle",
        "Crouch", InputMode.Toggle, HoldLabels, "Used instead of the choice on the Controls tab while you play with a controller.");

    public static readonly ChoiceSetting<InputMode> ButtonSprintMode = new ChoiceSetting<InputMode>("controller.sprint_mode", SettingsTab.Controller, "Hold or toggle",
        "Sprint", InputMode.Toggle, HoldLabels, "Used instead of the choice on the Controls tab while you play with a controller. A toggled sprint ends when you stop.");

    // Stops short of 100 %, which would hold the view on the enemy.
    public static readonly NumberSetting SlowNearEnemies = new NumberSetting("controller.slow_near_enemies", SettingsTab.Controller, "Feel",
        "Slow down near enemies", 0f, 0f, 80f, 5f, " %", "How much slower the stick looks around while the crosshair is on an enemy.");

    public static readonly NumberSetting Vibration = new NumberSetting("controller.vibration", SettingsTab.Controller, "Feel",
        "Vibration", 100f, 0f, 100f, 5f, " %", "Strength of vibration when you shoot and when you are hit. PlayStation controllers may need a cable for it.");

    public static readonly NumberSetting TriggerPressPoint = new NumberSetting("controller.trigger_press_point", SettingsTab.Controller, "Feel",
        "Trigger press point", 30f, 5f, 95f, 5f, " %", "How far a trigger is pulled before it counts.");

    public static readonly ChoiceSetting<ButtonNameSet> ButtonNaming = new ChoiceSetting<ButtonNameSet>("controller.button_names", SettingsTab.Controller, "Feel",
        "Button names", ButtonNameSet.MatchController, new[] { "Match my controller", "Letters", "Shapes" }, "What the game calls the buttons: A, B, X and Y, or Cross, Circle, Square and Triangle.");

    public static readonly ButtonSetting ButtonJump = new ButtonSetting("buttons.jump", PlayButtons, "Jump", "Player/Jump", KeyTime.Playing, "<Gamepad>/buttonSouth", "");
    public static readonly ButtonSetting ButtonSprint = new ButtonSetting("buttons.sprint", PlayButtons, "Sprint", "Player/Run", KeyTime.Playing, "<Gamepad>/leftStickPress", "");
    public static readonly ButtonSetting ButtonCrouch = new ButtonSetting("buttons.crouch", PlayButtons, "Crouch", "Player/Crouch", KeyTime.Playing, "<Gamepad>/rightStickPress", "");
    public static readonly ButtonSetting ButtonFire = new ButtonSetting("buttons.fire", PlayButtons, "Fire", "Player/Fire", KeyTime.Playing, "<Gamepad>/rightTrigger", "");
    public static readonly ButtonSetting ButtonAim = new ButtonSetting("buttons.aim", PlayButtons, "Aim", "Player/Aim", KeyTime.Playing, "<Gamepad>/leftTrigger", "");
    public static readonly ButtonSetting ButtonReload = new ButtonSetting("buttons.reload", PlayButtons, "Reload", "Player/Reload", KeyTime.Playing, "<Gamepad>/buttonWest", "");
    public static readonly ButtonSetting ButtonSwap = new ButtonSetting("buttons.swap_weapon", PlayButtons, "Swap weapon", "Player/Swap", KeyTime.Playing, "<Gamepad>/buttonNorth", "Goes back to the weapon you held before.");
    public static readonly ButtonSetting ButtonWeapon1 = new ButtonSetting("buttons.weapon_1", PlayButtons, "Weapon 1", "Player/Slot1", KeyTime.Playing, "<Gamepad>/dpad/left", "");
    public static readonly ButtonSetting ButtonWeapon2 = new ButtonSetting("buttons.weapon_2", PlayButtons, "Weapon 2", "Player/Slot2", KeyTime.Playing, "<Gamepad>/dpad/up", "");
    public static readonly ButtonSetting ButtonWeapon3 = new ButtonSetting("buttons.weapon_3", PlayButtons, "Weapon 3", "Player/Slot3", KeyTime.Playing, "<Gamepad>/dpad/right", "");
    public static readonly ButtonSetting ButtonInteract = new ButtonSetting("buttons.interact", PlayButtons, "Interact", "Player/Interact", KeyTime.Playing, "<Gamepad>/buttonEast", "");
    public static readonly ButtonSetting ButtonPause = new ButtonSetting("buttons.pause", PlayButtons, "Pause", "Menu/Pause", KeyTime.Playing, "<Gamepad>/start", "Always keeps a button.");
    public static readonly ButtonSetting ButtonDummyReset = new ButtonSetting("buttons.dummy_reset", PlayButtons, "Dummy: reset", "Player/ResetDummy", KeyTime.Playing, "<Gamepad>/dpad/down", "Clears the target dummy's damage record.");
    public static readonly ButtonSetting ButtonDummyResistance = new ButtonSetting("buttons.dummy_resistance", PlayButtons, "Dummy: change resistance", "Player/DummyResist", KeyTime.Playing, "<Gamepad>/leftShoulder", "Switches which enemy's resistances the target dummy has.");

    public static readonly ButtonSetting ButtonInventory = new ButtonSetting("buttons.inventory", MenuButtons, "Inventory", "Menu/Inventory", KeyTime.Always, "<Gamepad>/select", "Opens and closes the inventory.");
    public static readonly ButtonSetting ButtonStore = new ButtonSetting("buttons.store_item", MenuButtons, "Store item", "UI/Store", KeyTime.InMenus, "<Gamepad>/buttonNorth", "Also takes off an equipped item. In settings, this button shows only what you changed.");
    public static readonly ButtonSetting ButtonScrap = new ButtonSetting("buttons.scrap_item", MenuButtons, "Scrap item", "UI/Delete", KeyTime.InMenus, "<Gamepad>/buttonWest", "Held to scrap an item. In settings, this button resets one setting.");
    public static readonly ButtonSetting ButtonCompare = new ButtonSetting("buttons.compare_item", MenuButtons, "Compare item", "UI/Compare", KeyTime.InMenus, "<Gamepad>/rightStickPress", "In settings, this button applies your changes.");
    public static readonly ButtonSetting ButtonPreviousTab = new ButtonSetting("buttons.previous_tab", MenuButtons, "Previous tab", "UI/PrevTab", KeyTime.InMenus, "<Gamepad>/leftShoulder", "");
    public static readonly ButtonSetting ButtonNextTab = new ButtonSetting("buttons.next_tab", MenuButtons, "Next tab", "UI/NextTab", KeyTime.InMenus, "<Gamepad>/rightShoulder", "");
}
