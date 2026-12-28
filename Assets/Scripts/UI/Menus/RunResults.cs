using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Combat.Economy;
using Combat.Feedback;
using Combat.Loadout;
using Combat.Perks;
using Combat.Runs;

namespace Combat.UI
{
    // The screen after a run launched from the Hub: how it went, what was earned, and every item found next to what is equipped.
    // Leads to the inventory, the same tier, the next one or the Hub. Made when the run ends and gone with the scene.
    public class RunResults : MonoBehaviour
    {
        private const string PrefabPath = "Menus/RunResults";
        // With the pause menu: above every game panel, under the loading screen
        private const int SortingOrder = 1000;
        private const float Side = 120f;
        private const float PanelTop = 236f;
        private const float PanelBottom = 150f;
        // Right edges of the first two panels, as shares of the width
        private const float RunEdge = 0.3f;
        private const float EarnedEdge = 0.56f;
        private const float Gap = 20f;
        // Seconds the buttons ignore, so a jump or a shot at the end of the run doesn't press one
        private const float ButtonDelay = 0.8f;
        // Units a second with the stick fully pushed
        private const float StickScrollSpeed = 1400f;
        // The level bar waits, then moves for this long however many levels it passes
        private const float BarDelay = 0.4f;
        private const float BarSeconds = 2.5f;
        // As on the HUD's XP bar
        private static readonly Color XpColor = new Color(0.62f, 0.52f, 0.95f, 1f);

        [SerializeField] private UIStyleSO style;

        private RunManager run;
        private RunRecord record;
        private PlayerInputRouter input;
        private PlayerLoadout loadout;
        private RectTransform root, runList, earnedList;
        private CanvasGroup page;
        private TMP_Text note, levelText, xpText;
        private RectTransform levelFill;
        // Seconds into the bar's move; it plays once
        private float barTime;
        private UITile itemsButton, hubButton;
        private float readyAt;
        // The inventory is open on top of nothing; the results come back when it closes
        private bool browsing;
        private bool leaving;

        // False when it can't be shown, and the caller has to lead on instead.
        public static bool Show(RunManager run, RunRecord record)
        {
            var input = PlayerInputRouter.Local;
            var prefab = Resources.Load<RunResults>(PrefabPath);
            if (prefab == null || prefab.style == null) Debug.LogWarning($"[RunResults] No prefab with a style at Resources/{PrefabPath}; there is no results screen.");
            if (input == null || prefab == null || prefab.style == null) return false;
            var screen = Instantiate(prefab);
            screen.name = prefab.name;
            screen.Begin(run, record, input);
            return true;
        }

        private void Awake()
        {
            var canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = SortingOrder;
            var scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            MenuScale.Follow(scaler);
            gameObject.AddComponent<GraphicRaycaster>();
        }

        private void Begin(RunManager run, RunRecord record, PlayerInputRouter input)
        {
            this.run = run;
            this.record = record;
            this.input = input;
            loadout = FindFirstObjectByType<PlayerLoadout>();
            // Time can run out with the inventory open
            if (InventoryScreen.Active != null) InventoryScreen.Active.SetOpen(false);
            input.PushUI(this);
            GamePause.Push(this);
            readyAt = Time.unscaledTime + ButtonDelay;

            root = UIKit.Stretch(UIKit.Node(transform, "Results"));
            var dark = style.backdrop;
            var cover = UIKit.Solid(root, "Cover", new Color(dark.r, dark.g, dark.b, 1f));
            cover.raycastTarget = true;
            UIKit.Stretch(cover.rectTransform);
        }

        private void OnDisable()
        {
            if (input != null) input.PopUI(this);
            GamePause.Pop(this);
        }

        // Filled at the end of the frame, once everything that reacts to the end of the run has handed out its rewards.
        private void LateUpdate()
        {
            if (page != null || browsing) return;
            BuildPage();
            page.interactable = false;
        }

        private void Update()
        {
            if (leaving)
            {
                // Still here once the loader is done: the save failed and it went nowhere
                if (SceneLoader.Busy) return;
                leaving = false;
                GamePause.Push(this);
                Say("The game couldn't be saved, so nothing was loaded. Try again.");
                return;
            }
            if (browsing)
            {
                var inventory = InventoryScreen.Active;
                if (inventory == null || !inventory.IsOpen) EndBrowsing();
                return;
            }
            if (page != null) MoveBar();
            if (page == null || Time.unscaledTime < readyAt) return;
            if (!page.interactable)
            {
                page.interactable = true;
                MenuParts.Focus(hubButton);
            }
            MenuParts.KeepFocus(input, hubButton);
            ScrollWithStick();
        }

        // The focus never reaches these two lists, and with large text they can be longer than the screen.
        private void ScrollWithStick()
        {
            float push = ActiveDevice.UsingController ? ControllerSticks.Scroll : 0f;
            if (push == 0f) return;
            Scroll(runList, push);
            Scroll(earnedList, push);
        }

        private static void Scroll(RectTransform list, float push)
        {
            float hidden = Mathf.Max(0f, list.rect.height - ((RectTransform)list.parent).rect.height);
            float y = list.anchoredPosition.y - push * StickScrollSpeed * Time.unscaledDeltaTime;
            list.anchoredPosition = new Vector2(0f, Mathf.Clamp(y, 0f, hidden));
        }

        // ------------------------------------------------------------------ actions

        private void Leave(Func<bool> travel)
        {
            if (leaving || SceneLoader.Busy) return;
            // The next scene has to start unpaused
            GamePause.Pop(this);
            leaving = travel();
            if (leaving) return;
            GamePause.Push(this);
            Say("That couldn't be started.");
        }

        private void ToHub() => Leave(() => SceneLoader.Travel(RunLaunch.HubScene, cut: true));
        private void ToTier(int tier) => Leave(() => RunStone.Launch(tier, cut: true));

        // On the item's own details when one was picked. The game goes on behind the inventory, which has no keys while it is paused.
        private void Browse(object item)
        {
            var inventory = InventoryScreen.Active;
            if (inventory == null || leaving) return;
            browsing = true;
            MenuParts.ClearFocus();
            root.gameObject.SetActive(false);
            GamePause.Pop(this);
            inventory.SetTab(item != null ? InventoryTab.Vault : InventoryTab.Loadout);
            inventory.SetOpen(true);
            if (item != null) inventory.Pick(item);
        }

        // Built again, because the comparisons change with what was equipped.
        private void EndBrowsing()
        {
            browsing = false;
            GamePause.Push(this);
            root.gameObject.SetActive(true);
            barTime = BarDelay + BarSeconds;
            page.gameObject.SetActive(false);
            UIKit.Destroy(page.gameObject);
            BuildPage();
            MenuParts.Focus(itemsButton);
        }

        private void Say(string problem) => note.text = problem;

        // ------------------------------------------------------------------ building

        private void BuildPage()
        {
            var s = style;
            bool cleared = run.Current == RunManager.State.Cleared;
            var body = UIKit.Stretch(UIKit.Node(root, "Page"));
            page = body.gameObject.AddComponent<CanvasGroup>();

            var head = UIKit.Node(body, "Head");
            UIKit.Anchor(head, new Vector2(0f, 1f), Vector2.one, new Vector2(Side, -PanelTop + 30f), new Vector2(-Side, -90f));
            UIKit.VStack(head, 4f);
            UIKit.Text(head, "Eyebrow", s, cleared ? "Run cleared" : run.TimeLeft <= 0f ? "Out of time" : "Run failed", MenuParts.SmallSize,
                       cleared ? s.positive : s.negative, heading: true);
            UIKit.Text(head, "Title", s, "Tier " + run.RunTier, MenuParts.TitleSize, s.text, role: TextRole.Title);

            runList = Panel(body, "The run", 0f, RunEdge);
            BuildRun(runList, cleared);
            earnedList = Panel(body, "Earned", RunEdge, EarnedEdge);
            BuildEarned(earnedList);
            var rows = BuildItems(Panel(body, "Items found", EarnedEdge, 1f));
            BuildButtons(body, cleared, rows);
        }

        // A framed column with a heading; returns the scrolling area under it.
        private RectTransform Panel(RectTransform parent, string title, float from, float to)
        {
            var s = style;
            var area = UIKit.Node(parent, title);
            // The gaps go between the panels, not outside them
            UIKit.Anchor(area, Vector2.zero, Vector2.one, new Vector2(Side, PanelBottom), new Vector2(-Side, -PanelTop));
            var box = UIKit.Box(area, "Panel", s, s.panel, true, s.panelBorder).rectTransform;
            UIKit.Anchor(box, new Vector2(from, 0f), new Vector2(to, 1f), new Vector2(from > 0f ? Gap : 0f, 0f), Vector2.zero);
            var heading = UIKit.Text(box, "Heading", s, title, MenuParts.SmallSize, s.accent, heading: true);
            UIKit.Anchor(heading.rectTransform, new Vector2(0f, 1f), Vector2.one, new Vector2(30f, -58f), new Vector2(-30f, -24f));
            var list = UIKit.Stretch(UIKit.Node(box, "List"), 30f, 66f, 30f, 24f);
            return UIKit.Scroll(list, 0f);
        }

        private void BuildRun(RectTransform list, bool cleared)
        {
            var s = style;
            MenuParts.StatRow(list, s, "Time left", Clock(Mathf.CeilToInt(run.TimeLeft)));
            MenuParts.StatRow(list, s, "Deaths", run.Deaths.ToString());
            if (run.Deaths > 0) MenuParts.StatRow(list, s, "Time lost to deaths", Clock(Mathf.RoundToInt(run.TimeLostToDeaths)));
            MenuParts.StatRow(list, s, "Enemies killed", run.Kills.ToString());
            MenuParts.StatRow(list, s, "Majors", record.Majors.ToString());
            MenuParts.StatRow(list, s, "Elites", record.Elites.ToString());
            if (record.Minibosses > 0) MenuParts.StatRow(list, s, "Minibosses", record.Minibosses.ToString());
            if (record.HighestHit > 0f) MenuParts.StatRow(list, s, "Highest hit", DamageNumberFormatter.Format(record.HighestHit));
            if (record.MapLabel != null) MenuParts.StatRow(list, s, "Map", record.MapLabel);

            string closing = Closing(cleared);
            if (closing == null) return;
            UIKit.Size(UIKit.Node(list, "Gap"), height: 22f);
            UIKit.Text(list, "Closing", s, closing, MenuParts.TextSize, cleared ? s.positive : s.text, wrap: true);
        }

        private string Closing(bool cleared)
        {
            if (cleared) return run.NewBest ? $"New best. Tier {run.RunTier + 1} is open." : null;
            if (record.ReachedBoss) return $"The boss had {Mathf.CeilToInt(record.BossHealth * 100f)}% health left.";
            if (run.ProgressFull) return "The bar was full, but you never reached the boss.";
            return $"The bar was {Mathf.FloorToInt(run.ProgressFraction * 100f)}% full.";
        }

        private void BuildEarned(RectTransform list)
        {
            var s = style;
            BuildLevel(list);
            foreach (var coin in record.Coins.OrderBy(c => c.Key.sortOrder))
                MenuParts.StatRow(list, s, coin.Key.DisplayName, "+" + PlayerWallet.Abbreviate(coin.Value));
            if (record.AttributePoints > 0) MenuParts.StatRow(list, s, "Attribute points", "+" + record.AttributePoints);
            foreach (var m in record.Mastery)
            {
                string name = string.IsNullOrWhiteSpace(m.Key.displayName) ? m.Key.name : m.Key.displayName;
                MenuParts.StatRow(list, s, name + " mastery", m.Value == 1 ? "+1 level" : $"+{m.Value} levels");
            }
        }

        // The level counting up over a bar that fills once per level, and where the XP came from.
        private void BuildLevel(RectTransform list)
        {
            var s = style;
            var top = UIKit.Node(list, "Level");
            UIKit.HStack(top, 20f);
            levelText = UIKit.Text(top, "Now", s, "", MenuParts.ButtonSize, s.text, role: TextRole.Title);
            UIKit.Spacer(top);
            int gained = record.LevelAfter - record.LevelBefore;
            string side = record.MaxLevel ? "Max level" : gained == 1 ? "+1 level" : gained > 1 ? $"+{gained} levels" : null;
            if (side != null) UIKit.Text(top, "Gained", s, side, MenuParts.TextSize, XpColor, TextAlignmentOptions.MidlineRight, role: TextRole.Number);

            UIKit.Size(UIKit.Node(list, "Gap"), height: 8f);
            var track = UIKit.Solid(list, "LevelBar", s.barTrack);
            UIKit.Size(track, height: 14f);
            levelFill = UIKit.Solid(track.transform, "Fill", XpColor).rectTransform;
            UIKit.Size(UIKit.Node(list, "Gap"), height: 6f);
            xpText = UIKit.Text(list, "Xp", s, "", MenuParts.SmallSize, s.textMuted, TextAlignmentOptions.MidlineRight, role: TextRole.Number);
            UIKit.Size(xpText, height: UIKit.LineHeight(xpText.fontSizeMax));
            UIKit.Size(UIKit.Node(list, "Gap"), height: 8f);
            if (!GameSettings.MenuAnimations.Value) barTime = BarDelay + BarSeconds;
            ShowBar();

            var clear = record.ClearXp;
            XpRow(list, "XP from kills", record.XpGained - clear.Total);
            XpRow(list, "Clear bonus", clear.Clear);
            XpRow(list, "No deaths", clear.Deathless);
            XpRow(list, "New highest tier", clear.NewBest);
        }

        private void XpRow(RectTransform list, string label, float amount)
        {
            int whole = Mathf.RoundToInt(amount);
            if (whole > 0) MenuParts.StatRow(list, style, label, $"+{PlayerWallet.Abbreviate(whole)} XP");
        }

        private void MoveBar()
        {
            if (barTime >= BarDelay + BarSeconds) return;
            // Capped, so a long frame at the end of the run doesn't skip the move
            barTime += Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            ShowBar();
        }

        private void ShowBar()
        {
            int level = record.LevelAfter;
            float full = record.LevelProgressAfter;
            float t = Mathf.Clamp01((barTime - BarDelay) / BarSeconds);
            if (t < 1f)
            {
                // Whole levels plus how full the last one is
                float at = Mathf.Lerp(record.LevelBefore + record.LevelProgressBefore, level + full, Mathf.SmoothStep(0f, 1f, t));
                level = Mathf.Min(Mathf.FloorToInt(at), level);
                full = Mathf.Clamp01(at - level);
            }
            levelText.text = "Level " + level;
            UIKit.Anchor(levelFill, Vector2.zero, new Vector2(full, 1f), Vector2.zero, Vector2.zero);
            // XP into this level out of what it takes, rolling with the bar; nothing to reach at the max level
            float needed = record.XpNeeded(level);
            xpText.text = record.MaxLevel && level == record.LevelAfter ? "" : $"{Whole(full * needed + 0.01f)} / {Whole(Mathf.Ceil(needed))} XP";
        }

        private static string Whole(float v) => ((long)v).ToString("N0", CultureInfo.InvariantCulture);

        // Best first; returns the rows for the focus to move through.
        private List<UITile> BuildItems(RectTransform list)
        {
            var s = style;
            var rows = new List<UITile>();
            if (record.Items.Count == 0)
            {
                UIKit.Text(list, "None", s, "Nothing this time.", MenuParts.TextSize, s.textMuted);
                return rows;
            }
            list.GetComponent<VerticalLayoutGroup>().spacing = 10f;
            var view = new LoadoutView();
            view.FromLoadout(loadout);
            var inventory = InventoryScreen.Active;
            var comparison = new ItemComparison(view, inventory != null ? inventory.StatKeys : null, inventory != null ? inventory.PlayerAttributes : null);
            foreach (var item in record.Items.OrderByDescending(ItemText.RarityOf).ThenByDescending(ItemText.LevelOf))
                rows.Add(ItemRow(list, item, view, comparison));
            return rows;
        }

        private UITile ItemRow(Transform parent, object item, LoadoutView view, ItemComparison comparison)
        {
            var s = style;
            bool owned = view.Owns(item), equipped = comparison.IsEquipped(item);
            var rarity = ItemText.RarityOf(item) ?? Rarity.Common;
            var color = s.RarityColor(rarity);

            var fill = UIKit.Box(parent, "Item_" + ItemText.Name(item), s, s.tile, small: true);
            var border = UIKit.Outline(fill.rectTransform, s, ItemText.BorderColor(s, item), small: true);
            UIKit.VStack(fill, 3f, UIKit.Pad(20f, 20f, 12f, 12f));

            var top = UIKit.Node(fill.transform, "Top");
            UIKit.HStack(top, 16f);
            var name = UIKit.Text(top, "Name", s, ItemText.Name(item), MenuParts.TextSize, ItemText.NameColor(s, item, s.text), role: TextRole.Title);
            UIKit.Size(name, flexWidth: 1f);
            string state = !owned ? "Scrapped" : equipped ? "Equipped" : view.IsVaulted(item) ? "In the vault" : null;
            if (state != null) UIKit.Text(top, "State", s, state, MenuParts.SmallSize, equipped ? s.accent : s.textMuted, TextAlignmentOptions.MidlineRight);

            var kind = UIKit.Node(fill.transform, "Kind");
            UIKit.HStack(kind, 12f);
            if (GameSettings.RarityDots.Value) Dots(kind, rarity, color);
            UIKit.Text(kind, "Rarity", s, rarity.ToString(), MenuParts.SmallSize, color);
            UIKit.Text(kind, "Type", s, $"{ItemText.Kind(item)}, level {ItemText.LevelOf(item)}", MenuParts.SmallSize, s.textMuted);

            if (owned && !equipped)
            {
                string compared = comparison.Describe(item, out bool better);
                UIKit.Text(fill.transform, "Compared", s, compared, MenuParts.SmallSize, better ? s.positive : s.textMuted);
            }

            var tile = fill.gameObject.AddComponent<UITile>();
            tile.Setup(fill, border, null, s.tile, s.tileHover, border.color, s.accent);
            if (owned) tile.LeftClick += _ => Browse(item);
            return tile;
        }

        // One filled square per rarity step, so rarity doesn't rest on color alone.
        private void Dots(Transform parent, Rarity rarity, Color color)
        {
            var row = UIKit.Node(parent, "Dots");
            UIKit.HStack(row, 4f);
            for (int i = 0; i <= (int)Rarity.Mythic; i++)
                UIKit.Size(UIKit.Solid(row, "Dot", i <= (int)rarity ? color : style.barTrack), 9f, 9f);
        }

        private void BuildButtons(RectTransform body, bool cleared, List<UITile> rows)
        {
            var s = style;
            var foot = UIKit.Node(body, "Foot");
            UIKit.Anchor(foot, Vector2.zero, new Vector2(1f, 0f), new Vector2(Side, 70f), new Vector2(-Side, 116f));
            UIKit.HStack(foot, 14f);
            note = UIKit.Text(foot, "Note", s, "", MenuParts.SmallSize, s.negative);
            UIKit.Size(note, flexWidth: 1f);

            var buttons = new List<UITile>();
            UITile Add(string label, bool strong, Action onClick)
            {
                var b = MenuParts.Button(foot, s, label, strong);
                b.LeftClick += _ => onClick();
                buttons.Add(b);
                return b;
            }
            int tier = run.RunTier;
            itemsButton = InventoryScreen.Active != null ? Add("Look through items", false, () => Browse(null)) : null;
            Add(cleared ? "Repeat tier " + tier : "Try again", false, () => ToTier(tier));
            if (cleared) Add("Start tier " + (tier + 1), false, () => ToTier(tier + 1));
            hubButton = Add("Return to the Hub", true, ToHub);

            // Set by hand, because rows scrolled out of sight lie behind the buttons
            for (int i = 0; i < buttons.Count; i++)
                buttons[i].navigation = Lead(up: rows.Count > 0 ? rows[0] : null, left: i > 0 ? buttons[i - 1] : null, right: i < buttons.Count - 1 ? buttons[i + 1] : null);
            for (int i = 0; i < rows.Count; i++)
                rows[i].navigation = Lead(up: i > 0 ? rows[i - 1] : null, down: i < rows.Count - 1 ? rows[i + 1] : hubButton);
        }

        private static Navigation Lead(Selectable up = null, Selectable down = null, Selectable left = null, Selectable right = null)
            => new Navigation { mode = Navigation.Mode.Explicit, selectOnUp = up, selectOnDown = down, selectOnLeft = left, selectOnRight = right };

        private static string Clock(int seconds) => $"{seconds / 60:00}:{seconds % 60:00}";
    }
}
