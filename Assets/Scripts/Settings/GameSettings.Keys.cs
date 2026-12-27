using System.Collections.Generic;
using System.Linq;

// The Key Bindings tab.
public static partial class GameSettings
{
    private const string MovementKeys = "Movement", CombatKeys = "Combat", MenuKeys = "Interaction and menus";

    public static IEnumerable<KeySetting> Keys => All.OfType<KeySetting>();

    public static readonly KeySetting KeyForward = new KeySetting("keys.move_forward", MovementKeys, "Move forward", "Player/Move", "up", KeyTime.Playing, "<Keyboard>/w", "");
    public static readonly KeySetting KeyBack = new KeySetting("keys.move_back", MovementKeys, "Move back", "Player/Move", "down", KeyTime.Playing, "<Keyboard>/s", "");
    public static readonly KeySetting KeyLeft = new KeySetting("keys.move_left", MovementKeys, "Move left", "Player/Move", "left", KeyTime.Playing, "<Keyboard>/a", "");
    public static readonly KeySetting KeyRight = new KeySetting("keys.move_right", MovementKeys, "Move right", "Player/Move", "right", KeyTime.Playing, "<Keyboard>/d", "");
    public static readonly KeySetting KeyJump = new KeySetting("keys.jump", MovementKeys, "Jump", "Player/Jump", null, KeyTime.Playing, "<Keyboard>/space", "");
    public static readonly KeySetting KeySprint = new KeySetting("keys.sprint", MovementKeys, "Sprint", "Player/Run", null, KeyTime.Playing, "<Keyboard>/leftShift", "Hold or toggle is on the Controls tab.");
    public static readonly KeySetting KeyCrouch = new KeySetting("keys.crouch", MovementKeys, "Crouch", "Player/Crouch", null, KeyTime.Playing, "<Keyboard>/leftCtrl", "Hold or toggle is on the Controls tab.");

    public static readonly KeySetting KeyFire = new KeySetting("keys.fire", CombatKeys, "Fire", "Player/Fire", null, KeyTime.Playing, "<Mouse>/leftButton", "");
    public static readonly KeySetting KeyAim = new KeySetting("keys.aim", CombatKeys, "Aim", "Player/Aim", null, KeyTime.Playing, "<Mouse>/rightButton", "Hold or toggle is on the Controls tab.");
    public static readonly KeySetting KeyReload = new KeySetting("keys.reload", CombatKeys, "Reload", "Player/Reload", null, KeyTime.Playing, "<Keyboard>/r", "");
    public static readonly KeySetting KeySwap = new KeySetting("keys.swap_weapon", CombatKeys, "Swap weapon", "Player/Swap", null, KeyTime.Playing, "<Keyboard>/q", "");
    public static readonly KeySetting KeyWeapon1 = new KeySetting("keys.weapon_1", CombatKeys, "Weapon 1", "Player/Slot1", null, KeyTime.Playing, "<Keyboard>/1", "");
    public static readonly KeySetting KeyWeapon2 = new KeySetting("keys.weapon_2", CombatKeys, "Weapon 2", "Player/Slot2", null, KeyTime.Playing, "<Keyboard>/2", "");
    public static readonly KeySetting KeyWeapon3 = new KeySetting("keys.weapon_3", CombatKeys, "Weapon 3", "Player/Slot3", null, KeyTime.Playing, "<Keyboard>/3", "");

    public static readonly KeySetting KeyInteract = new KeySetting("keys.interact", MenuKeys, "Interact", "Player/Interact", null, KeyTime.Playing, "<Keyboard>/f", "");
    public static readonly KeySetting KeyInventory = new KeySetting("keys.inventory", MenuKeys, "Inventory", "Menu/Inventory", null, KeyTime.Always, "<Keyboard>/tab", "Opens and closes the inventory.");
    public static readonly KeySetting KeyPause = new KeySetting("keys.pause", MenuKeys, "Pause", "Menu/Pause", null, KeyTime.Playing, "<Keyboard>/escape", "Always keeps at least one key. Escape also closes menus, whatever is set here.");
    public static readonly KeySetting KeyStore = new KeySetting("keys.store_item", MenuKeys, "Store item", "UI/Store", null, KeyTime.InMenus, "<Keyboard>/v", "In settings, this key shows only what you changed.");
    public static readonly KeySetting KeyScrap = new KeySetting("keys.scrap_item", MenuKeys, "Scrap item", "UI/Delete", null, KeyTime.InMenus, "<Keyboard>/x", "Held to scrap an item. In settings, this key resets one setting.");
    public static readonly KeySetting KeyCompare = new KeySetting("keys.compare_item", MenuKeys, "Compare item", "UI/Compare", null, KeyTime.InMenus, "<Keyboard>/c", "In settings, this key applies your changes.");
    public static readonly KeySetting KeyPreviousTab = new KeySetting("keys.previous_tab", MenuKeys, "Previous tab", "UI/PrevTab", null, KeyTime.InMenus, "<Keyboard>/q", "");
    public static readonly KeySetting KeyNextTab = new KeySetting("keys.next_tab", MenuKeys, "Next tab", "UI/NextTab", null, KeyTime.InMenus, "<Keyboard>/e", "");
    public static readonly KeySetting KeyDummyReset = new KeySetting("keys.dummy_reset", MenuKeys, "Dummy: reset", "Player/ResetDummy", null, KeyTime.Playing, "<Keyboard>/backspace", "Clears the target dummy's damage record.");
    public static readonly KeySetting KeyDummyResistance = new KeySetting("keys.dummy_resistance", MenuKeys, "Dummy: change resistance", "Player/DummyResist", null, KeyTime.Playing, "<Keyboard>/t", "Switches which enemy's resistances the target dummy has.");
}
