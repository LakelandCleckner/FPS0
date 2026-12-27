using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Combat.Armor;
using Combat.Attributes;
using Combat.Economy;
using Combat.Info;
using Combat.Loadout;
using Combat.Perks;
using Combat.Stats;
using Combat.Weapons;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace Combat.UI
{
    // Bench is last and only opened from an upgrade bench.
    public enum InventoryTab { Loadout, Character, Vault, Bench }

    // The bench's own tabs.
    public enum BenchMode { Level, Rarity }

    // The inventory menu. Opens on Menu/Inventory, edits the live loadout, and previews in edit mode.
    [ExecuteAlways]
    public class InventoryScreen : MonoBehaviour
    {
        // Menu size in percent past which the panels no longer fit side by side
        private const float LargestSize = 110f;
        // Pixels a second with the stick fully pushed
        private const float StickScrollSpeed = 1400f;

        [Header("Look")]
        [SerializeField] private UIStyleSO style;
        [SerializeField] private StatSheetSO weaponStatSheet;
        [SerializeField] private StatSheetSO characterStatSheet;
        [SerializeField] private WeaponStatKeys statKeys;

        [Header("Source")]
        [Tooltip("Found on the local player if empty.")]
        [SerializeField] private PlayerLoadout loadout;

        [Header("Parts")]
        [Tooltip("Shown while open. Kept visible in edit mode so the layout can be arranged.")]
        [SerializeField] private GameObject content;
        [SerializeField] private Image backdrop;
        [SerializeField] private GameObject loadoutTab;
        [SerializeField] private GameObject characterTab;
        [SerializeField] private InventoryHeader header;
        [SerializeField] private LoadoutSlotsPanel slotsPanel;
        [SerializeField] private CarriedPanel carriedPanel;
        [SerializeField] private ItemDetailPanel detailPanel;
        [SerializeField] private InventoryFooter footer;
        [SerializeField] private CharacterPanel characterPanel;
        [SerializeField] private StatTooltip tooltip;

        [Header("Vault tab")]
        [SerializeField] private GameObject vaultTab;
        [SerializeField] private VaultFilterBar filterBar;
        [SerializeField] private ItemGridPanel vaultCarriedPanel;
        [SerializeField] private ItemGridPanel vaultPanel;
        [SerializeField] private ItemDetailPanel vaultDetailPanel;

        [Header("Bench tab")]
        [Tooltip("Hub only; added by Setup Hub.")]
        [SerializeField] private GameObject benchTab;
        [SerializeField] private VaultFilterBar benchFilterBar;
        [SerializeField] private ItemGridPanel benchGrid;
        [SerializeField] private UpgradePanel upgradePanel;

        [Header("Behaviour")]
        [SerializeField] private float messageTime = 2.5f;
        [Tooltip("Items of this rarity and up use the longer scrap hold time from the settings.")]
        [SerializeField] private Rarity longHoldFrom = Rarity.Legendary;

        [Header("Edit-mode preview")]
        [Tooltip("Fill the panels in edit mode from the loadout below.")]
        [SerializeField] private bool preview = true;
        [Tooltip("Tab shown in the edit-mode preview.")]
        [SerializeField] private InventoryTab previewTab = InventoryTab.Loadout;
        [SerializeField] private StartingLoadoutSO previewLoadout;
        [Tooltip("Armor slots to show in the preview. Empty = the scene PlayerLoadout's slots.")]
        [SerializeField] private List<ArmorSlotSO> previewArmorSlots = new List<ArmorSlotSO>();

        private readonly LoadoutView view = new LoadoutView();
        private readonly WeaponStatPreview statPreview = new WeaponStatPreview();
        private readonly WeaponStatPreview comparePreview = new WeaponStatPreview();
        private readonly WeaponStatPreview levelPreview = new WeaponStatPreview();
        private readonly object uiOwner = new object();
        private PlayerInputRouter input;
        private PlayerInventory inventory;
        private PlayerVault vault;
        private PlayerWallet wallet;
        private object holdItem;
        private float held;
        private bool waitRelease;
        // Pressed once, with presses instead of holding; a second press before the time scraps it
        private const float SecondPressSeconds = 3f;
        private object pressedItem;
        private float pressedUntil;
        private bool open, dirty = true, detailDirty, footerDirty, carriedDirty, headerDirty, building, previewBuilt, subscribed;
        private float slotHoverClearAt = -1f;
        private float messageUntil;
        // Where the focus last was, so losing a tile moves on to the one next to it
        private Vector3 focusAt;
        private bool hadFocus;

        // The scene's screen in play mode.
        public static InventoryScreen Active { get; private set; }

        public UIStyleSO Style => style;
        public StatSheetSO WeaponStatSheet => weaponStatSheet;
        public StatSheetSO CharacterStatSheet => characterStatSheet;
        public StatTooltip Tooltip => tooltip;
        // Null in the edit-mode preview.
        public PlayerWallet Wallet => wallet;
        public CombatantStats PlayerStats { get; private set; }
        public PlayerAttributes PlayerAttributes { get; private set; }
        public CombatantHealth PlayerHealth { get; private set; }
        public LoadoutView View => view;
        public InventoryTab Tab { get; private set; } = InventoryTab.Loadout;
        public SlotRef Selected { get; private set; } = new SlotRef(SlotKind.Weapon, 0);
        public object Hovered { get; private set; }
        // Equipped slot under the pointer or focus; carried sections preview it.
        public SlotRef? HoveredSlot { get; private set; }
        // Last item hovered; the detail panel keeps showing it after the pointer leaves.
        public object Shown { get; private set; }
        // Vault tab selection: pinned in the detail panel, and what Store and delete act on.
        public object Picked { get; private set; }
        // Removed by the last scrap, so its tile can flash red on the way out.
        public object LastDeleted { get; private set; }
        public bool FullRebuild { get; private set; }
        public string Message { get; private set; } = "";
        public bool MessageGood { get; private set; }
        public bool IsOpen => open;
        public PlayerInputRouter Input => input;
        public bool IsLive => Application.isPlaying && !view.IsPreview;
        public ItemFilter Filter { get; } = new ItemFilter();
        public WeaponStatKeys StatKeys => statKeys;
        public bool Compare { get; private set; }

        // The item the detail panel describes: hovered, else (loadout tab) what's in the selected slot.
        public object Focus
        {
            get
            {
                if (Tab == InventoryTab.Bench) return Picked;
                if (Hovered != null) return Hovered;
                if (Tab == InventoryTab.Vault) return Picked ?? Shown;
                if (Tab == InventoryTab.Loadout) return Shown ?? view.Equipped(Selected);
                return null;
            }
        }

        // What Store and scrap act on: the hovered item, else the vault selection.
        public object ActionTarget => Hovered ?? (Tab == InventoryTab.Vault ? Picked : null);

        // ------------------------------------------------------------------ lifecycle

        private void Awake()
        {
            if (!Application.isPlaying) return;
            if (content != null) content.SetActive(false);
            if (TryGetComponent(out CanvasScaler scaler)) MenuScale.Follow(scaler, LargestSize);
        }

        private void Start()
        {
            if (!Application.isPlaying) return;
            Active = this;
            ActiveDevice.Changed += DeviceChanged;
            input = PlayerInputRouter.Local;
            if (loadout == null && input != null) loadout = input.GetComponentInParent<PlayerLoadout>();
            if (loadout == null) loadout = FindFirstObjectByType<PlayerLoadout>();
            if (loadout == null) Debug.LogWarning("[Inventory] No PlayerLoadout found.");
            PlayerStats = loadout != null ? loadout.GetComponentInParent<CombatantStats>() : null;
            PlayerHealth = PlayerStats != null ? PlayerStats.GetComponent<CombatantHealth>() : null;
            PlayerAttributes = PlayerStats != null ? PlayerStats.GetComponentInChildren<PlayerAttributes>(true) : null;
            Subscribe(true);
            WatchLook(true);
        }

        private void OnDisable()
        {
            if (Application.isPlaying)
            {
                Subscribe(false);
                if (tooltip != null) tooltip.Hide();
                if (open && input != null) input.PopUI(uiOwner);
                open = false;
            }
        }

        private void OnDestroy()
        {
            ActiveDevice.Changed -= DeviceChanged;
            if (Active == this) Active = null;
            WatchLook(false);
        }

        // Tiles stay between refreshes, so new colors, text sizes and dots need everything built again.
        private void WatchLook(bool on)
        {
            GameSettings.TextSize.Changed -= LookChanged;
            GameSettings.RarityDots.Changed -= LookChanged;
            GameSettings.SolidMenuBackground.Changed -= MarkDirty;
            ColorSets.Unwatch(LookChanged);
            if (!on) return;
            GameSettings.TextSize.Changed += LookChanged;
            GameSettings.RarityDots.Changed += LookChanged;
            GameSettings.SolidMenuBackground.Changed += MarkDirty;
            ColorSets.Watch(LookChanged);
        }

        private void LookChanged() => dirty = FullRebuild = true;

        private void Subscribe(bool on)
        {
            if (loadout == null || subscribed == on) return;
            subscribed = on;
            loadout.EnsureInitialized();
            inventory = loadout.Inventory;
            vault = inventory != null ? inventory.GetComponent<PlayerVault>() : null;
            wallet = inventory != null ? inventory.GetComponent<PlayerWallet>() : null;
            if (on)
            {
                loadout.WeaponSlotChanged += HandleWeaponSlot;
                loadout.ArmorSlotChanged += HandleArmorSlot;
                loadout.LockChanged += HandleLock;
                if (inventory != null) inventory.Changed += MarkDirty;
                if (vault != null) vault.Changed += MarkDirty;
                if (wallet != null) wallet.Changed += HandleWallet;
            }
            else
            {
                loadout.WeaponSlotChanged -= HandleWeaponSlot;
                loadout.ArmorSlotChanged -= HandleArmorSlot;
                loadout.LockChanged -= HandleLock;
                if (inventory != null) inventory.Changed -= MarkDirty;
                if (vault != null) vault.Changed -= MarkDirty;
                if (wallet != null) wallet.Changed -= HandleWallet;
            }
        }

        // The bench's costs turn red or clear as the wallet changes.
        private void HandleWallet()
        {
            headerDirty = true;
            if (Tab == InventoryTab.Bench) dirty = true;
        }

        private void HandleWeaponSlot(int slot, WeaponInstance a, WeaponInstance b) => MarkDirty();
        private void HandleArmorSlot(ArmorSlotSO slot, ArmorInstance a, ArmorInstance b) => MarkDirty();
        private void HandleLock(bool locked) => MarkDirty();
        private void MarkDirty() => dirty = true;
        // The footer names keys or buttons
        private void DeviceChanged() => footerDirty = true;

        private void Update()
        {
            if (!Application.isPlaying) return;

            if (input == null) input = PlayerInputRouter.Local;
            var bar = Tab == InventoryTab.Bench ? benchFilterBar : filterBar;
            bool typing = open && bar != null && bar.SearchFocused;
            // The pause menu has the keys while it is open
            if (input != null && !GamePause.Paused)
            {
                // While typing in search, keys go to the text; Cancel just leaves the field.
                if (typing)
                {
                    if (input.UI.Cancel.WasPressedThisFrame()) bar.Unfocus();
                }
                else if (input.Menu.Inventory.WasPressedThisFrame()) SetOpen(!open);
                else if (open && input.UI.Cancel.WasPressedThisFrame())
                {
                    if (PendingScrap != null) CancelBulkScrap();
                    else if (PendingUpgrade.HasValue || PendingRarity.HasValue) CancelUpgrade();
                    else SetOpen(false);
                }

                // A confirm card takes only its own buttons; the bench has no store or scrap.
                if (open && !typing && (PendingScrap != null || PendingUpgrade.HasValue || PendingRarity.HasValue)) ResetHold();
                else if (open && !typing)
                {
                    MenuKeys();
                    if (Tab == InventoryTab.Bench) ResetHold();
                    else ItemKeys();
                }
                else ResetHold();
            }

            // Short grace so moving between slot cards doesn't snap back to the selection.
            if (slotHoverClearAt >= 0f && Time.unscaledTime >= slotHoverClearAt)
            {
                slotHoverClearAt = -1f;
                HoveredSlot = null;
                carriedDirty = true;
            }

            if (open && Message.Length > 0 && Time.unscaledTime >= messageUntil)
            {
                Message = "";
                footerDirty = true;
            }
        }

        private void LateUpdate()
        {
            if (!Application.isPlaying || !open) return;
            bool rebuilt = dirty || detailDirty || carriedDirty;
            if (dirty) RebuildAll();
            else
            {
                if (headerDirty) { headerDirty = false; Build(header); }
                if (detailDirty) RebuildDetail();
                if (footerDirty) RebuildFooter();
                if (carriedDirty && carriedPanel != null) carriedPanel.Rebuild(this);
            }
            carriedDirty = false;
            if (Tab == InventoryTab.Character && characterPanel != null) characterPanel.Tick(this);
            if (GamePause.Paused) return;
            ScrollWithStick();
            // New tiles have no place until they are laid out, at the end of this frame
            if (!rebuilt) KeepFocus();
        }

        public void SetOpen(bool value)
        {
            if (open == value) return;
            open = value;
            if (content != null) content.SetActive(open);

            if (open)
            {
                if (input != null) input.PushUI(uiOwner);
                Hovered = Shown = null;
                HoveredSlot = null;
                slotHoverClearAt = -1f;
                hadFocus = false;
                RebuildAll();
            }
            else
            {
                PendingScrap = null;
                PendingUpgrade = null;
                PendingRarity = null;
                if (Tab == InventoryTab.Bench) Tab = InventoryTab.Loadout;
                if (input != null) input.PopUI(uiOwner);
                EndDrag();
                if (tooltip != null) tooltip.Hide();
                if (filterBar != null) filterBar.Unfocus();
                if (benchFilterBar != null) benchFilterBar.Unfocus();
                Hovered = Shown = null;
                Message = "";
                ResetHold();
            }
        }

        // Tab cycling and compare.
        private void MenuKeys()
        {
            // At the bench the tab keys switch between its own two tabs.
            if (Tab == InventoryTab.Bench)
            {
                if (input.UI.PrevTab.WasPressedThisFrame() || input.UI.NextTab.WasPressedThisFrame())
                    SetBenchMode(BenchMode == BenchMode.Level ? BenchMode.Rarity : BenchMode.Level);
            }
            else if (input.UI.PrevTab.WasPressedThisFrame()) SetTab(Cycle(-1));
            else if (input.UI.NextTab.WasPressedThisFrame()) SetTab(Cycle(1));
            if (input.UI.Compare.WasPressedThisFrame()) ToggleCompare();
        }

        // The keyboard gets a focus with its first move key; a controller always has one.
        private void KeepFocus()
        {
            var es = EventSystem.current;
            if (es == null || input == null) return;
            bool controller = ActiveDevice.UsingController;
            var card = ConfirmCard();
            var current = es.currentSelectedGameObject;
            if (current != null && current.activeInHierarchy && (card == null || !controller || current.transform.IsChildOf(card)))
            {
                focusAt = current.transform.position;
                hadFocus = true;
                return;
            }
            if (!controller && !input.UI.Navigate.WasPerformedThisFrame()) return;

            // The first button of a confirm card is Cancel
            var next = card != null ? card.GetComponentInChildren<UITile>() : controller && hadFocus ? NearestFocus() : FirstFocus();
            if (next != null) es.SetSelectedGameObject(next.gameObject);
        }

        // The card asking to confirm a scrap or an upgrade, while one is up.
        private Transform ConfirmCard()
        {
            if (PendingScrap == null && !PendingUpgrade.HasValue && !PendingRarity.HasValue) return null;
            var tab = OpenTab;
            if (tab == null) return null;
            foreach (var c in tab.GetComponentsInChildren<Canvas>())
                if (c.name == UIDialog.CardName) return c.transform;
            return null;
        }

        // The right stick scrolls what the focus can't reach: the item's details, or the other columns of the Character tab.
        private void ScrollWithStick()
        {
            float push = ActiveDevice.UsingController ? ControllerSticks.Scroll : 0f;
            if (push == 0f) return;
            Component panel = Tab == InventoryTab.Loadout ? detailPanel : Tab == InventoryTab.Vault ? vaultDetailPanel : Tab == InventoryTab.Bench ? upgradePanel : (Component)characterPanel;
            if (panel == null) return;
            var focus = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
            foreach (var scroll in panel.GetComponentsInChildren<ScrollRect>())
            {
                if (scroll.content == null || scroll.viewport == null) continue;
                if (Tab == InventoryTab.Character && focus != null && focus.transform.IsChildOf(scroll.transform)) continue;
                float hidden = Mathf.Max(0f, scroll.content.rect.height - scroll.viewport.rect.height);
                var at = scroll.content.anchoredPosition;
                at.y = Mathf.Clamp(at.y - push * StickScrollSpeed * Time.unscaledDeltaTime, 0f, hidden);
                scroll.content.anchoredPosition = at;
            }
        }

        private InventoryTab Cycle(int step)
        {
            // The menu tabs only; Bench is last.
            int n = (int)InventoryTab.Bench;
            return (InventoryTab)(((int)Tab + step + n) % n);
        }

        private GameObject OpenTab => Tab == InventoryTab.Loadout ? loadoutTab : Tab == InventoryTab.Vault ? vaultTab : Tab == InventoryTab.Bench ? benchTab : characterTab;

        private UITile NearestFocus()
        {
            var tab = OpenTab;
            if (tab == null) return null;
            UITile nearest = null;
            float best = float.MaxValue;
            foreach (var t in tab.GetComponentsInChildren<UITile>())
            {
                if (!t.IsInteractable() || t.navigation.mode == Navigation.Mode.None) continue;
                float away = (t.transform.position - focusAt).sqrMagnitude;
                if (away >= best) continue;
                best = away;
                nearest = t;
            }
            return nearest;
        }

        // Where the focus starts: the selected slot card, the first stat, or the first tile on the open tab.
        private UITile FirstFocus()
        {
            var tab = OpenTab;
            if (tab == null) return null;
            // Respec comes before the stats and doesn't ask first
            if (Tab == InventoryTab.Character) return tab.GetComponentInChildren<StatTile>();
            UITile first = null;
            foreach (var t in tab.GetComponentsInChildren<UITile>())
            {
                if (!t.IsInteractable() || t.navigation.mode == Navigation.Mode.None) continue;
                if (first == null) first = t;
                if (Tab == InventoryTab.Loadout && t.Item != null && t.Item == view.Equipped(Selected)) return t;
            }
            return first;
        }

        // ------------------------------------------------------------------ store and scrap

        // Store moves the target between carried and vault, or unequips it; holding Delete scraps it.
        private void ItemKeys()
        {
            var item = ActionTarget;
            if (input.UI.Store.WasPressedThisFrame() && item != null)
            {
                if (view.IsCarried(item)) MoveToVault(item);
                else if (view.IsVaulted(item)) MoveToCarried(item);
                else if (SlotOf(item) is SlotRef slot) Unequip(slot);
            }

            if (input.UI.Delete.WasPressedThisFrame() && item != null && !CanDelete(item) && IsEquipped(item))
                Say("Unequip it before scrapping.");

            // After a scrap, the key must be let go before the next item can be held.
            if (waitRelease)
            {
                if (!input.UI.Delete.IsPressed()) waitRelease = false;
                ResetHold();
                return;
            }

            if (GameSettings.PressInsteadOfHold.Value) { PressToScrap(item); return; }
            if (item == null || !CanDelete(item) || !input.UI.Delete.IsPressed()) { ResetHold(); return; }
            if (holdItem != item) { holdItem = item; held = 0f; }
            held += Time.unscaledDeltaTime;
            if (held >= HoldTime(item)) Delete(item);
        }

        private void PressToScrap(object item)
        {
            if (pressedItem != null && (pressedItem != item || Time.unscaledTime >= pressedUntil)) ResetHold();
            if (item == null || !CanDelete(item) || !input.UI.Delete.WasPressedThisFrame()) return;
            if (pressedItem == item) { Delete(item); return; }
            pressedItem = item;
            pressedUntil = Time.unscaledTime + SecondPressSeconds;
            Say("Press " + KeyNames.Of(input.UI.Delete, "X") + " again to scrap " + ItemText.Name(item) + ".");
        }

        private void ResetHold()
        {
            holdItem = pressedItem = null;
            held = 0f;
        }

        private float HoldTime(object item)
        {
            var r = ItemText.RarityOf(item);
            return r.HasValue && r.Value >= longHoldFrom ? GameSettings.ScrapHoldTimeBest.Value : GameSettings.ScrapHoldTime.Value;
        }

        // 0..1 for the item being held, 1 once pressed, else 0.
        public float DeleteProgress(object item)
            => item != null && item == pressedItem ? 1f : item != null && item == holdItem ? Mathf.Clamp01(held / HoldTime(item)) : 0f;

        public bool CanDelete(object item) => IsLive && (view.IsCarried(item) || view.IsVaulted(item));

        public bool IsEquipped(object item)
            => item is WeaponInstance w ? System.Array.IndexOf(view.Weapons, w) >= 0 : item is ArmorInstance a && view.Armor.Contains(a);

        // The slot an equipped item is in, else null.
        private SlotRef? SlotOf(object item)
        {
            int at = item is WeaponInstance w ? System.Array.IndexOf(view.Weapons, w) : item is ArmorInstance a ? view.Armor.IndexOf(a) : -1;
            if (at < 0) return null;
            return new SlotRef(item is WeaponInstance ? SlotKind.Weapon : SlotKind.Armor, at);
        }

        public void MoveToVault(object item)
        {
            if (!IsLive || inventory == null) return;
            if (vault == null) { Say("No vault on the player."); return; }

            if (item is WeaponInstance w && inventory.RemoveWeapon(w)) vault.TryAddWeapon(w);
            else if (item is ArmorInstance a && inventory.RemoveArmor(a)) vault.TryAddArmor(a);
        }

        public void MoveToCarried(object item)
        {
            if (!IsLive || inventory == null || vault == null) return;

            if (item is WeaponInstance w)
            {
                if (!inventory.HasWeaponSpaceFor(w)) { Say("Carried slot " + (w.Definition.InventorySlot + 1) + " is full."); return; }
                if (vault.RemoveWeapon(w)) inventory.TryAddWeapon(w);
            }
            else if (item is ArmorInstance a)
            {
                if (!inventory.HasArmorSpace(a.Slot)) { Say("Carried " + ItemText.SlotName(a.Slot) + " is full."); return; }
                if (vault.RemoveArmor(a)) inventory.TryAddArmor(a);
            }
        }

        // Vault tab double-click: to the other side.
        public void MoveAcross(object item)
        {
            if (view.IsCarried(item)) MoveToVault(item);
            else if (view.IsVaulted(item)) MoveToCarried(item);
        }

        // Vault tab click: select it and pin it in the detail panel.
        public void Pick(object item)
        {
            if (item == null || Picked == item) return;
            Picked = item;
            // A pending confirm belongs to the item picked before.
            PendingUpgrade = null;
            PendingRarity = null;
            Request();
        }

        // What scrapping the item returns; null without economy settings.
        public EconomySettingsSO.ScrapReturn? ScrapValue(object item)
        {
            var eco = wallet != null ? wallet.Economy : null;
            return eco != null ? eco.ScrapValue(item) : (EconomySettingsSO.ScrapReturn?)null;
        }

        // Scraps the item: removed, and its Gold and coins go to the wallet.
        public void Delete(object item)
        {
            ResetHold();
            waitRelease = true;
            if (!CanDelete(item)) return;
            var eco = wallet != null ? wallet.Economy : null;
            if (eco == null || eco.currencies == null) { Say("Scrapping is off: the wallet has no economy settings."); return; }
            if (ScrapNow(item, eco, out var value)) Say("Scrapped " + ItemText.Name(item) + ": " + eco.Describe(value), true);
        }

        private bool ScrapNow(object item, EconomySettingsSO eco, out EconomySettingsSO.ScrapReturn value)
        {
            value = eco.ScrapValue(item);
            bool gone = false;
            if (item is WeaponInstance w) gone = inventory.RemoveWeapon(w) || (vault != null && vault.RemoveWeapon(w));
            else if (item is ArmorInstance a) gone = inventory.RemoveArmor(a) || (vault != null && vault.RemoveArmor(a));
            if (!gone) return false;

            LastDeleted = item;
            if (Hovered == item) Hovered = null;
            if (Shown == item) Shown = null;
            if (Picked == item) Picked = null;
            wallet.Add(eco.currencies.gold, value.gold);
            wallet.Add(value.coin, value.coins);
            return true;
        }

        // ------------------------------------------------------------------ bulk scrap

        // A bulk scrap waiting for confirmation: the items and what they return in total.
        public sealed class BulkScrap
        {
            public Rarity UpTo;
            public readonly List<object> Items = new List<object>();
            public int Gold;
            public readonly Dictionary<CurrencySO, int> Coins = new Dictionary<CurrencySO, int>();
        }

        public BulkScrap PendingScrap { get; private set; }

        // Carried and vault items the vault filters show at or below the rarity; never equipped ones.
        public void AskBulkScrap(Rarity upTo)
        {
            var eco = wallet != null ? wallet.Economy : null;
            if (!IsLive || eco == null || eco.currencies == null) { Say("Scrapping is off: the wallet has no economy settings."); return; }

            var bulk = new BulkScrap { UpTo = upTo };
            var shown = new List<object>();
            Filter.Apply(view.CarriedWeapons, view.CarriedArmor, view.ArmorSlots, shown);
            bulk.Items.AddRange(shown);
            Filter.Apply(view.VaultWeapons, view.VaultArmor, view.ArmorSlots, shown);
            bulk.Items.AddRange(shown);
            bulk.Items.RemoveAll(i => !CanDelete(i) || IsEquipped(i) || (ItemText.RarityOf(i) ?? Rarity.Mythic) > upTo);
            if (bulk.Items.Count == 0) { Say("Nothing shown at or below " + upTo + " to scrap."); return; }

            foreach (var i in bulk.Items)
            {
                var v = eco.ScrapValue(i);
                bulk.Gold += v.gold;
                if (v.coin != null && v.coins > 0) bulk.Coins[v.coin] = (bulk.Coins.TryGetValue(v.coin, out var n) ? n : 0) + v.coins;
            }
            PendingScrap = bulk;
            Request();
        }

        public void ConfirmBulkScrap()
        {
            var bulk = PendingScrap;
            PendingScrap = null;
            var eco = wallet != null ? wallet.Economy : null;
            if (bulk == null || eco == null || eco.currencies == null) { Request(); return; }

            var got = new BulkScrap();
            int done = 0;
            foreach (var i in bulk.Items)
            {
                if (!CanDelete(i) || IsEquipped(i) || !ScrapNow(i, eco, out var v)) continue;
                done++;
                got.Gold += v.gold;
                if (v.coin != null && v.coins > 0) got.Coins[v.coin] = (got.Coins.TryGetValue(v.coin, out var n) ? n : 0) + v.coins;
            }
            LastDeleted = null;
            Say("Scrapped " + done + (done == 1 ? " item: " : " items: ") + ScrapTotal(got, eco.currencies), done > 0);
            Request();
        }

        // "+840 Gold, +5 Uncommon Coin, +2 Rare Coin", coins in currency order.
        public static string ScrapTotal(BulkScrap b, CurrencyDatabaseSO db)
        {
            var sb = new System.Text.StringBuilder("+" + PlayerWallet.Abbreviate(b.Gold) + " " + (db.gold != null ? db.gold.DisplayName : "Gold"));
            foreach (var c in db.Sorted())
                if (b.Coins.TryGetValue(c, out var n) && n > 0) sb.Append(", +").Append(n).Append(' ').Append(c.DisplayName);
            return sb.ToString();
        }

        public void CancelBulkScrap()
        {
            if (PendingScrap == null) return;
            PendingScrap = null;
            Request();
        }

        // ------------------------------------------------------------------ upgrade bench

        public EconomySettingsSO Economy => wallet != null ? wallet.Economy : null;

        // An Upgrade max waiting for confirmation, and the item it's for.
        public ItemUpgrade.Plan? PendingUpgrade { get; private set; }
        private object pendingItem;

        public Combat.Progression.XpTypeSO ItemXpType
        {
            get
            {
                var px = PlayerAttributes != null ? PlayerAttributes.Xp : null;
                return px != null && px.Settings != null ? px.Settings.item : null;
            }
        }

        // Opens the screen on the bench tab; only an upgrade bench calls this.
        public void OpenBench()
        {
            if (!IsLive) return;
            if (benchTab == null || upgradePanel == null) { Debug.LogWarning("[Inventory] No bench tab; run FPS0/Runs/Setup Hub."); return; }
            Tab = InventoryTab.Bench;
            BenchMode = BenchMode.Level;
            Picked = null;
            PendingScrap = null;
            PendingUpgrade = null;
            PendingRarity = null;
            if (open) Request();
            else SetOpen(true);
        }

        public BenchMode BenchMode { get; private set; }

        public void SetBenchMode(BenchMode mode)
        {
            if (BenchMode == mode) return;
            BenchMode = mode;
            PendingUpgrade = null;
            PendingRarity = null;
            Request();
        }

        // A rarity upgrade waiting for confirmation, and the item it's for.
        public ItemUpgrade.RarityPlan? PendingRarity { get; private set; }

        public ItemUpgrade.RarityPlan RarityPlan(object item, bool keep) => ItemUpgrade.ForRarity(Economy, item, keep);

        public bool CanAfford(ItemUpgrade.RarityPlan plan) => ItemUpgrade.CanAfford(Economy, plan, wallet);

        public void AskRarity(object item, bool keep)
        {
            var plan = RarityPlan(item, keep);
            if (!plan.Valid) return;
            if (!CanAfford(plan)) { Say("Not enough to raise its rarity."); return; }
            PendingUpgrade = null;
            PendingRarity = plan;
            pendingItem = item;
            Request();
        }

        public void ConfirmRarity()
        {
            var plan = PendingRarity;
            var item = pendingItem;
            PendingRarity = null;
            pendingItem = null;
            if (plan.HasValue && item != null && IsLive && view.Owns(item))
            {
                var eco = Economy;
                if (!ItemUpgrade.ApplyRarity(eco, plan.Value, item, wallet)) Say("Not enough to raise its rarity.");
                else
                {
                    ItemUpgrade.Refresh(loadout, item);
                    Changed();
                    Say("Raised " + ItemText.Name(item) + " to " + plan.Value.to + (plan.Value.keep ? "" : " (rerolled)") + ": -" + ItemUpgrade.Describe(plan.Value, eco.currencies), true);
                }
            }
            Request();
        }

        // One level at any price, or as many as the wallet and the cap allow.
        public ItemUpgrade.Plan UpgradePlan(object item, bool max)
            => ItemUpgrade.For(Economy, item, ItemUpgrade.Cap(), max ? int.MaxValue : 1, max ? wallet : null);

        public void Upgrade(object item) => DoUpgrade(item, UpgradePlan(item, false));

        public void AskUpgradeMax(object item)
        {
            var plan = UpgradePlan(item, true);
            if (plan.Levels <= 0) { Say("Not enough to upgrade it."); return; }
            PendingUpgrade = plan;
            pendingItem = item;
            Request();
        }

        public void ConfirmUpgrade()
        {
            var plan = PendingUpgrade;
            PendingUpgrade = null;
            if (plan.HasValue && pendingItem != null) DoUpgrade(pendingItem, plan.Value);
            pendingItem = null;
            Request();
        }

        // An item changed in place: cards are only rebuilt when their item moves, so every panel builds fresh,
        // the other tabs' included.
        private void Changed()
        {
            FullRebuild = true;
            Request();
        }

        // Closes either bench confirm card.
        public void CancelUpgrade()
        {
            if (!PendingUpgrade.HasValue && !PendingRarity.HasValue) return;
            PendingUpgrade = null;
            PendingRarity = null;
            pendingItem = null;
            Request();
        }

        private void DoUpgrade(object item, ItemUpgrade.Plan plan)
        {
            if (!IsLive || plan.Levels <= 0 || !view.Owns(item)) return;
            var eco = Economy;
            if (!ItemUpgrade.Apply(eco, plan, item, wallet, ItemXpType)) { Say("Not enough to upgrade it."); return; }
            ItemUpgrade.Refresh(loadout, item);
            Changed();
            Say("Upgraded " + ItemText.Name(item) + " to level " + plan.to + ": -" + ItemUpgrade.Describe(plan, eco.currencies), true);
            Request();
        }

        // ------------------------------------------------------------------ actions

        public void SetTab(InventoryTab tab)
        {
            if (Tab == tab) return;
            Tab = tab;
            hadFocus = false;
            PendingScrap = null;
            PendingUpgrade = null;
            PendingRarity = null;
            Hovered = Shown = null;
            if (tooltip != null) tooltip.Hide();
            Request();
        }

        public void Select(SlotRef slot)
        {
            Selected = slot;
            Shown = null;
            Request();
        }

        // Right-click on an equipped slot: send it to carried.
        public void Unequip(SlotRef slot)
        {
            if (!IsLive || loadout == null) return;
            string reason;
            bool ok = slot.Kind == SlotKind.Weapon ? loadout.TryClear(slot.Index, out reason) : loadout.TryClearArmor(slot.Index, out reason);
            if (!ok) Say(reason);
        }

        // Click on a carried item: equip into the selected slot if allowed, else its carried slot, else its first allowed slot.
        // Armor goes to its own slot. The slot it lands in becomes the selection.
        public void EquipAuto(object item)
        {
            if (!IsLive || loadout == null) return;
            string reason = null;
            bool ok = false;
            SlotRef landed = Selected;
            if (item is WeaponInstance w && w.Definition != null)
            {
                int slot = WeaponSlotFor(w);
                if (slot < 0) reason = "Not allowed in any loadout slot.";
                else
                {
                    ok = loadout.TryEquip(slot, w, out reason);
                    landed = new SlotRef(SlotKind.Weapon, slot);
                }
            }
            else if (item is ArmorInstance a)
            {
                ok = loadout.TryEquipArmor(a, out reason);
                landed = new SlotRef(SlotKind.Armor, Mathf.Max(0, view.ArmorSlots.IndexOf(a.Slot)));
            }
            if (!ok) { Say(reason); return; }
            Hovered = Shown = null;
            Select(landed);
        }

        private int WeaponSlotFor(WeaponInstance w)
        {
            var allowed = w.Definition.AllowedSlots;
            if (Selected.Kind == SlotKind.Weapon && LoadoutSlots.Allows(allowed, Selected.Index)) return Selected.Index;
            int own = w.Definition.InventorySlot;
            if (own >= 0 && own < LoadoutSlots.Count && LoadoutSlots.Allows(allowed, own)) return own;
            for (int i = 0; i < LoadoutSlots.Count; i++) if (LoadoutSlots.Allows(allowed, i)) return i;
            return -1;
        }

        // ------------------------------------------------------------------ drag and drop

        public object Dragging { get; private set; }
        private SlotRef? dragFrom;
        private RectTransform ghost, dragSource;
        private CanvasGroup sourceGroup;
        private DropTarget litTarget;

        public bool BeginDrag(object item, SlotRef? from, RectTransform source, Vector2 pointer)
        {
            if (!IsLive || item == null || content == null || style == null || Tab == InventoryTab.Bench) return false;
            EndDrag();
            Dragging = item;
            dragFrom = from;
            dragSource = source;
            sourceGroup = source.GetComponent<CanvasGroup>();
            if (sourceGroup == null) sourceGroup = source.gameObject.AddComponent<CanvasGroup>();
            sourceGroup.alpha = 0.4f;
            ghost = Ghost(item);
            MoveDrag(pointer);
            if (tooltip != null && !tooltip.IsPinned) tooltip.Hide();
            return true;
        }

        public void MoveDrag(Vector2 pointer)
        {
            if (ghost == null) return;
            var parent = (RectTransform)ghost.parent;
            var canvas = parent.GetComponentInParent<Canvas>();
            Camera cam = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, pointer, cam, out var local))
                ghost.anchoredPosition = local;
        }

        public void EndDrag()
        {
            if (ghost != null) UIKit.Destroy(ghost.gameObject);
            ghost = null;
            if (sourceGroup != null) sourceGroup.alpha = 1f;
            sourceGroup = null;
            dragSource = null;
            if (litTarget != null) litTarget.SetLit(false);
            litTarget = null;
            Dragging = null;
            dragFrom = null;
        }

        public void HoverDrop(DropTarget t)
        {
            if (Dragging == null) return;
            if (litTarget != null && litTarget != t) litTarget.SetLit(false);
            litTarget = t;
            t.SetLit(true);
        }

        public void LeaveDrop(DropTarget t)
        {
            if (litTarget != t) return;
            t.SetLit(false);
            litTarget = null;
        }

        // Whether the dragged item can land here.
        public bool CanDrop(DropKind kind, SlotRef slot)
        {
            var item = Dragging;
            if (item == null) return false;
            switch (kind)
            {
                case DropKind.VaultGrid: return dragFrom == null && view.IsCarried(item);
                case DropKind.CarriedGrid: return dragFrom == null && view.IsVaulted(item);
                case DropKind.LoadoutCarried: return dragFrom != null;
                default:
                    if (dragFrom != null || !view.IsCarried(item)) return false;
                    if (item is WeaponInstance w)
                        return slot.Kind == SlotKind.Weapon && w.Definition != null && LoadoutSlots.Allows(w.Definition.AllowedSlots, slot.Index);
                    return item is ArmorInstance a && slot.Kind == SlotKind.Armor && view.ArmorSlots.IndexOf(a.Slot) == slot.Index;
            }
        }

        public void Drop(DropKind kind, SlotRef slot)
        {
            var item = Dragging;
            if (item == null) return;
            if (!CanDrop(kind, slot))
            {
                if (kind == DropKind.Slot && dragFrom == null) Say("It doesn't fit that slot.");
                return;
            }
            switch (kind)
            {
                case DropKind.VaultGrid: MoveToVault(item); break;
                case DropKind.CarriedGrid: MoveToCarried(item); break;
                case DropKind.LoadoutCarried: Unequip(dragFrom.Value); break;
                default: EquipInto(item, slot); break;
            }
        }

        // Equips into one exact slot; the slot it lands in becomes the selection.
        public void EquipInto(object item, SlotRef slot)
        {
            if (!IsLive || loadout == null) return;
            string reason = null;
            bool ok = item is WeaponInstance w ? loadout.TryEquip(slot.Index, w, out reason)
                    : item is ArmorInstance a && loadout.TryEquipArmor(a, out reason);
            if (!ok) { Say(reason); return; }
            Hovered = Shown = null;
            Select(slot);
        }

        // Small copy of the item tile that follows the pointer.
        private RectTransform Ghost(object item)
        {
            var s = style;
            float size = s.gridTileSize * 0.8f;
            var box = UIKit.Box(content.transform, "DragGhost", s, s.tile, true, ItemText.BorderColor(s, item));
            var rt = box.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(size, size);
            UIKit.RarityWash(rt, s, ItemText.RarityOf(item));
            var t = UIKit.Text(rt, "Monogram", s, ItemText.Monogram(item), size * 0.3f, s.text, TMPro.TextAlignmentOptions.Center, role: TextRole.Title);
            UIKit.Stretch(t.rectTransform);
            var g = box.gameObject.AddComponent<CanvasGroup>();
            g.alpha = 0.85f;
            g.blocksRaycasts = false;
            g.interactable = false;
            rt.SetAsLastSibling();
            return rt;
        }

        public void HoverSlot(SlotRef slot, bool on)
        {
            if (on)
            {
                slotHoverClearAt = -1f;
                if (HoveredSlot.HasValue && HoveredSlot.Value.Is(slot.Kind, slot.Index)) return;
                HoveredSlot = slot;
            }
            else
            {
                if (!HoveredSlot.HasValue || !HoveredSlot.Value.Is(slot.Kind, slot.Index)) return;
                if (Application.isPlaying) { slotHoverClearAt = Time.unscaledTime + 0.12f; return; }
                HoveredSlot = null;
            }
            carriedDirty = true;
            if (!Application.isPlaying) Request();
        }

        public void OnTileHover(UITile tile, bool on)
        {
            if (building || tile == null) return;
            var before = Focus;
            if (on)
            {
                Hovered = tile.Item;
                if (tile.Item != null) Shown = tile.Item;
            }
            else if (Hovered == tile.Item) Hovered = null;
            else return;
            if (Focus != before) detailDirty = true;
            if (!Application.isPlaying) Request();
        }

        // Good messages (upgrades, scrap) show in the positive colour, the rest in the negative.
        public void Say(string message, bool good = false)
        {
            Message = string.IsNullOrEmpty(message) ? "" : message;
            MessageGood = good;
            messageUntil = Time.unscaledTime + messageTime;
            footerDirty = true;
        }

        // Stat layers for a weapon, with the current equipped armor.
        public WeaponStatPreview PreviewFor(WeaponInstance weapon)
        {
            if (!Application.isPlaying) StatBootstrap.EnsureRegistry();
            statPreview.Build(weapon, view.EquippedArmor(), statKeys, PlayerAttributes);
            return statPreview;
        }

        // Second preview, for the item being compared against.
        public WeaponStatPreview ComparePreviewFor(WeaponInstance weapon)
        {
            if (!Application.isPlaying) StatBootstrap.EnsureRegistry();
            comparePreview.Build(weapon, view.EquippedArmor(), statKeys, PlayerAttributes);
            return comparePreview;
        }

        // Third preview: the weapon at another item level, for the bench.
        public WeaponStatPreview LevelPreviewFor(WeaponInstance weapon, int level)
        {
            if (!Application.isPlaying) StatBootstrap.EnsureRegistry();
            levelPreview.Build(weapon, view.EquippedArmor(), statKeys, PlayerAttributes, level);
            return levelPreview;
        }

        public void ToggleCompare()
        {
            Compare = !Compare;
            Request();
        }

        // The equipped weapon it would replace: the selected slot on the loadout tab if allowed, else its carried slot.
        public WeaponInstance CompareTargetFor(WeaponInstance w)
        {
            if (w == null || w.Definition == null) return null;
            int slot = w.Definition.InventorySlot;
            if (Tab == InventoryTab.Loadout && Selected.Kind == SlotKind.Weapon && LoadoutSlots.Allows(w.Definition.AllowedSlots, Selected.Index))
                slot = Selected.Index;
            var other = slot >= 0 && slot < view.Weapons.Length ? view.Weapons[slot] : null;
            return other == w ? null : other;
        }

        public ArmorInstance CompareTargetFor(ArmorInstance a)
        {
            if (a == null) return null;
            int i = view.ArmorSlots.IndexOf(a.Slot);
            var other = i >= 0 && i < view.Armor.Count ? view.Armor[i] : null;
            return other == a ? null : other;
        }

        // Description context: style colours, keywords, and this weapon's live damage for real numbers.
        public DescribeContext ContextFor(object item)
        {
            var ctx = new DescribeContext();
            if (style != null)
            {
                ctx.Keywords = style.keywords;
                ctx.Number = style.text;
                ctx.Good = style.positive;
                ctx.Bad = style.negative;
            }
            if (item is WeaponInstance w && statKeys != null && statKeys.weaponDamage != null)
            {
                var p = PreviewFor(w);
                if (p.IsBuilt)
                {
                    ctx.DamageStat = statKeys.weaponDamage;
                    ctx.DamageValue = p.Get(statKeys.weaponDamage).Final;
                }
            }
            return ctx;
        }

        // ------------------------------------------------------------------ building

        public void RequestRebuild() => Request();

        private void Request()
        {
            dirty = true;
#if UNITY_EDITOR
            if (!Application.isPlaying) QueueEditorRebuild();
#endif
        }

        private void RebuildAll()
        {
            dirty = detailDirty = footerDirty = headerDirty = false;
            if (style == null) return;

            if (Application.isPlaying) view.FromLoadout(loadout);
            ClampSelection();
            if (!view.Owns(Hovered)) Hovered = null;
            if (!view.Owns(Shown)) Shown = null;
            if (!view.Owns(Picked)) Picked = null;
            if (FullRebuild) ClearAll();

            if (tooltip != null && !tooltip.IsPinned) tooltip.Hide();
            if (backdrop != null) backdrop.color = style.backdrop;
            if (loadoutTab != null) loadoutTab.SetActive(Tab == InventoryTab.Loadout);
            if (characterTab != null) characterTab.SetActive(Tab == InventoryTab.Character);
            if (vaultTab != null) vaultTab.SetActive(Tab == InventoryTab.Vault);
            if (benchTab != null) benchTab.SetActive(Tab == InventoryTab.Bench);

            Build(header);
            if (Tab == InventoryTab.Loadout)
            {
                Build(slotsPanel);
                Build(carriedPanel);
                Build(detailPanel);
            }
            else if (Tab == InventoryTab.Vault)
            {
                Build(filterBar);
                Build(vaultCarriedPanel);
                Build(vaultPanel);
                Build(vaultDetailPanel);
            }
            else if (Tab == InventoryTab.Bench)
            {
                Build(benchFilterBar);
                Build(benchGrid);
                Build(upgradePanel);
            }
            else Build(characterPanel);
            Build(footer);
            FullRebuild = false;
            LastDeleted = null;
        }

        private void RebuildDetail()
        {
            detailDirty = false;
            if (Tab == InventoryTab.Loadout) Build(detailPanel);
            else if (Tab == InventoryTab.Vault) Build(vaultDetailPanel);
        }

        private void RebuildFooter()
        {
            footerDirty = false;
            Build(footer);
        }

        private void Build(InventoryPanel panel)
        {
            if (panel == null) return;
            building = true;
            UIKit.Transient = !Application.isPlaying;
            try { panel.Rebuild(this); }
            finally
            {
                UIKit.Transient = false;
                building = false;
            }
        }

        private void ClampSelection()
        {
            int max = Selected.Kind == SlotKind.Weapon ? view.Weapons.Length : view.ArmorSlots.Count;
            if (max <= 0) Selected = new SlotRef(SlotKind.Weapon, 0);
            else if (Selected.Index >= max) Selected = new SlotRef(Selected.Kind, max - 1);
        }

        private void ClearAll()
        {
            foreach (var p in new InventoryPanel[] { header, slotsPanel, carriedPanel, detailPanel, footer, characterPanel, filterBar, vaultCarriedPanel, vaultPanel, vaultDetailPanel,
                                                     benchFilterBar, benchGrid, upgradePanel })
                if (p != null) p.Clear();
        }

        // ------------------------------------------------------------------ edit-mode preview

#if UNITY_EDITOR
        private void OnEnable()
        {
            if (!Application.isPlaying) QueueEditorRebuild();
        }

        private void OnValidate()
        {
            if (Application.isPlaying) { dirty = FullRebuild = true; return; }
            previewBuilt = false;
            QueueEditorRebuild();
        }

        private void QueueEditorRebuild()
        {
            EditorApplication.delayCall -= EditorRebuild;
            EditorApplication.delayCall += EditorRebuild;
        }

        private void EditorRebuild()
        {
            if (this == null || Application.isPlaying || !isActiveAndEnabled) return;

            if (!preview || style == null)
            {
                ClearAll();
                return;
            }

            if (!previewBuilt)
            {
                var slots = previewArmorSlots.Count > 0 ? previewArmorSlots : SceneArmorSlots();
                view.FromStarting(previewLoadout, slots);
                previewBuilt = true;
            }
            Tab = previewTab;
            RebuildAll();
        }

        private static IList<ArmorSlotSO> SceneArmorSlots()
        {
            var l = FindFirstObjectByType<PlayerLoadout>();
            return l != null ? new List<ArmorSlotSO>(l.ArmorSlots) : new List<ArmorSlotSO>();
        }

        [ContextMenu("Reroll Preview")]
        private void RerollPreview()
        {
            previewBuilt = false;
            QueueEditorRebuild();
        }

        [ContextMenu("Clear Generated")]
        private void ClearGenerated() => ClearAll();
#endif
    }
}
