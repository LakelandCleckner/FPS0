using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using Combat.Loot;
using Combat.Perks;
using Combat.Progression;
using Combat.Runs;

namespace Combat.UI
{
    // Run Stone panel: unlocked tiers, newest first, with enemy scaling, drop item levels and rarity odds. Start launches the selected tier.
    [RequireComponent(typeof(RectTransform))]
    public class TierPicker : MonoBehaviour
    {
        [SerializeField] private UIStyleSO style;

        [Header("Layout")]
        [SerializeField] private float width = 640f;
        [SerializeField] private float tierRowHeight = 80f;
        [SerializeField] private float footerHeight = 44f;

        public static TierPicker Active { get; private set; }
        public bool IsOpen { get; private set; }

        private readonly object uiOwner = new object();
        private readonly List<UITile> rows = new List<UITile>();
        private PlayerInputRouter input;
        private RectTransform root;
        private Image backdrop;
        private RectTransform list;
        private TMP_Text note;
        private TMP_Text hints;
        private int selected;
        private readonly float[] odds = new float[LootProgressionSO.RarityCount];
        private readonly float[] chestOdds = new float[LootProgressionSO.RarityCount];
        private static readonly string[] Letters = { "C", "U", "R", "L", "M" };

        private void Awake() => Active = this;

        private void OnDestroy()
        {
            if (Active == this) Active = null;
        }

        private void Start() => Build();

        private void OnDisable()
        {
            if (IsOpen) Close();
        }

        // ------------------------------------------------------------------ open and close

        public void Open()
        {
            if (IsOpen || root == null) return;
            input = PlayerInputRouter.Local;
            var run = RunManager.Active;
            int newest = (run != null ? run.HighestCleared : 0) + 1;
            note.text = run != null ? "Highest cleared " + run.HighestCleared : "";
            FillHints();
            ActiveDevice.Changed += FillHints;
            Fill(newest);
            backdrop.color = style.backdrop;

            root.gameObject.SetActive(true);
            IsOpen = true;
            if (input != null) input.PushUI(uiOwner);
            Select(newest);
            Focus(newest);
        }

        public void Close()
        {
            if (!IsOpen) return;
            IsOpen = false;
            ActiveDevice.Changed -= FillHints;
            if (root != null) root.gameObject.SetActive(false);
            if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
            if (input != null) input.PopUI(uiOwner);
        }

        private void Update()
        {
            if (!IsOpen || input == null) return;
            // The inventory opens on its own key; the picker steps aside.
            if (input.Menu.Inventory.WasPressedThisFrame() || input.UI.Cancel.WasPressedThisFrame()) { Close(); return; }
            if (input.UI.Submit.WasPressedThisFrame()) { StartSelected(); return; }
            // The pause menu has the focus while it is open
            if (GamePause.Paused || !ActiveDevice.UsingController || EventSystem.current == null) return;
            var current = EventSystem.current.currentSelectedGameObject;
            if (current == null || !current.activeInHierarchy) Focus(selected);
        }

        private void FillHints()
        {
            string back = KeyNames.Of(input != null ? input.UI.Cancel : null, "Escape");
            hints.text = ActiveDevice.UsingController && input != null ? $"{ButtonNames.Of(input.UI.Submit)} Start    {back} Back" : $"{back} Back    Double-click a tier to start";
        }

        private void StartSelected()
        {
            if (!IsOpen) return;
            int tier = selected;
            Close();
            RunStone.Launch(tier);
        }

        private void Select(int tier)
        {
            selected = tier;
            foreach (var r in rows) r.SetSelected(r.Index == tier);
        }

        private void Focus(int tier)
        {
            var es = EventSystem.current;
            if (es == null) return;
            foreach (var r in rows)
                if (r.Index == tier) { es.SetSelectedGameObject(r.gameObject); return; }
        }

        // ------------------------------------------------------------------ building

        private void Build()
        {
            if (style == null) return;
            var canvas = gameObject.AddComponent<Canvas>();
            canvas.overrideSorting = true;
            canvas.sortingOrder = 50;
            gameObject.AddComponent<GraphicRaycaster>();

            root = UIKit.Stretch(UIKit.Node(transform, "Picker"));
            backdrop = UIKit.Solid(root, "Backdrop", style.backdrop);
            backdrop.raycastTarget = true;
            UIKit.Stretch(backdrop.rectTransform);

            var panel = UIKit.Node(root, "Panel");
            UIKit.Anchor(panel, new Vector2(0.5f, 0.12f), new Vector2(0.5f, 0.88f), new Vector2(-width * 0.5f, 0f), new Vector2(width * 0.5f, 0f));
            var surface = UIKit.Box(panel, "Surface", style, style.panel, true, style.panelBorder);
            UIKit.Shade(surface, style);
            UIKit.Stretch(surface.rectTransform);

            float pad = style.padding;
            var eyebrow = UIKit.Label(panel, "Eyebrow", style, "Run Stone", style.accent);
            UIKit.Anchor(eyebrow.rectTransform, new Vector2(0f, 1f), Vector2.one, new Vector2(pad, -pad - 16f), new Vector2(-pad, -pad));
            float titleTop = pad + 20f, titleBottom = titleTop + style.titleSize + 8f;
            var title = UIKit.Text(panel, "Title", style, "Choose tier", style.titleSize, style.text, role: TextRole.Title);
            UIKit.Anchor(title.rectTransform, new Vector2(0f, 1f), Vector2.one, new Vector2(pad, -titleBottom), new Vector2(-pad, -titleTop));
            note = UIKit.Label(panel, "Note", style, "");
            note.alignment = TextAlignmentOptions.BottomRight;
            UIKit.Anchor(note.rectTransform, new Vector2(0f, 1f), Vector2.one, new Vector2(pad, -titleBottom), new Vector2(-pad, -titleTop));

            var area = UIKit.Node(panel, "List");
            UIKit.Anchor(area, Vector2.zero, Vector2.one, new Vector2(pad, pad + footerHeight + style.gap), new Vector2(-pad, -(titleBottom + style.gap)));
            list = UIKit.Scroll(area, style.gap * 0.6f);

            var footer = UIKit.Node(panel, "Footer");
            UIKit.Anchor(footer, Vector2.zero, new Vector2(1f, 0f), new Vector2(pad, pad), new Vector2(-pad, pad + footerHeight));
            hints = UIKit.Text(footer, "Hints", style, "", style.smallSize, style.textMuted);
            UIKit.Anchor(hints.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, new Vector2(-170f, 0f));
            StartButton(footer);

            root.gameObject.SetActive(false);
        }

        private void StartButton(RectTransform footer)
        {
            var a = style.accent;
            var normal = new Color(a.r, a.g, a.b, 0.16f);
            var fill = UIKit.Box(footer, "Start", style, normal, true, a, small: true);
            UIKit.Anchor(fill.rectTransform, new Vector2(1f, 0f), Vector2.one, new Vector2(-160f, 0f), Vector2.zero);
            var text = UIKit.Text(fill.transform, "Text", style, "Start", style.headingSize + 2f, a, TextAlignmentOptions.Center, heading: true);
            UIKit.Stretch(text.rectTransform);
            var tile = fill.gameObject.AddComponent<UITile>();
            tile.Setup(fill, null, null, normal, new Color(a.r, a.g, a.b, 0.3f), a, a);
            // Mouse only; Submit starts from anywhere.
            tile.navigation = new Navigation { mode = Navigation.Mode.None };
            tile.LeftClick += _ => StartSelected();
        }

        private void Fill(int newest)
        {
            rows.Clear();
            for (int i = list.childCount - 1; i >= 0; i--)
            {
                var old = list.GetChild(i).gameObject;
                old.SetActive(false);
                Destroy(old);
            }
            for (int t = newest; t >= 1; t--) rows.Add(Row(t, t == newest));
            list.anchoredPosition = Vector2.zero;
        }

        private UITile Row(int tier, bool newest)
        {
            var s = style;
            var fill = UIKit.Box(list, "Tier " + tier, s, s.tile);
            UIKit.Shade(fill, s);
            UIKit.Size(fill, height: tierRowHeight);
            var border = UIKit.Outline(fill.rectTransform, s, s.tileBorder);

            float inset = s.EdgeInset;
            var mark = UIKit.Solid(fill.rectTransform, "SelectedMark", s.accent);
            UIKit.Anchor(mark.rectTransform, Vector2.zero, new Vector2(0f, 1f), new Vector2(0f, inset), new Vector2(3f, -inset));
            UIKit.Ignore(mark);

            var name = UIKit.Text(fill.transform, "Tier", s, "Tier " + tier, s.bodySize + 2f, s.text, role: TextRole.Title);
            UIKit.Anchor(name.rectTransform, new Vector2(0f, 0.42f), new Vector2(0f, 1f), new Vector2(18f, 0f), new Vector2(170f, -6f));
            if (newest)
            {
                var tag = UIKit.Label(fill.transform, "Newest", s, "Newest", s.accent);
                UIKit.Anchor(tag.rectTransform, Vector2.zero, new Vector2(0f, 0.42f), new Vector2(18f, 6f), new Vector2(170f, 0f));
            }

            var enemies = UIKit.Text(fill.transform, "Enemies", s, EnemyLine(tier), s.smallSize, s.text, TextAlignmentOptions.MidlineRight);
            UIKit.Anchor(enemies.rectTransform, new Vector2(0f, 0.64f), Vector2.one, new Vector2(180f, 0f), new Vector2(-18f, -6f));
            var drops = UIKit.Text(fill.transform, "Drops", s, DropLine(tier), s.smallSize, s.textMuted, TextAlignmentOptions.MidlineRight);
            UIKit.Anchor(drops.rectTransform, new Vector2(0f, 0.34f), new Vector2(1f, 0.64f), new Vector2(180f, 0f), new Vector2(-18f, 0f));
            var rarity = UIKit.Text(fill.transform, "Rarity", s, RarityLine(tier), s.smallSize, s.textMuted, TextAlignmentOptions.MidlineRight);
            rarity.richText = true;
            UIKit.Anchor(rarity.rectTransform, Vector2.zero, new Vector2(1f, 0.34f), new Vector2(180f, 6f), new Vector2(-18f, 0f));

            var tile = fill.gameObject.AddComponent<UITile>();
            tile.Index = tier;
            tile.Setup(fill, border, mark, s.tile, s.tileHover, s.tileBorder, s.accent);
            tile.navigation = new Navigation { mode = Navigation.Mode.Vertical };
            tile.LeftClick += t => Select(t.Index);
            tile.DoubleClick += t => { Select(t.Index); StartSelected(); };
            // Keyboard and gamepad focus moves the selection; pointer hover doesn't.
            tile.HoverChanged += (t, on) =>
            {
                if (on && EventSystem.current != null && EventSystem.current.currentSelectedGameObject == t.gameObject) Select(t.Index);
            };
            return tile;
        }

        private static string EnemyLine(int tier)
        {
            var scaling = Tier.Scaling;
            if (scaling == null) return "Enemies at base strength";
            return $"Enemy health {Percent(scaling.HealthFactor(tier))}   damage {Percent(scaling.DamageFactor(tier))}";
        }

        private static string Percent(float factor) => "+" + Mathf.RoundToInt((factor - 1f) * 100f) + "%";

        // Best rarity enemies can drop, each rarity's odds, then the chest's chance at its best rarity.
        private string RarityLine(int tier)
        {
            var settings = RunManager.Active != null ? RunManager.Active.Settings : null;
            var enemy = settings != null ? settings.enemyLoot : null;
            if (enemy == null) return "";
            enemy.Odds(tier, odds);
            int best = Best(odds);
            var sb = new System.Text.StringBuilder(160);
            sb.Append(Colored((Rarity)best, ((Rarity)best).ToString())).Append("   ");
            for (int i = 0; i < odds.Length; i++)
            {
                if (odds[i] <= 0f) continue;
                float pct = odds[i] * 100f;
                sb.Append(Colored((Rarity)i, Letters[i] + " " + (pct < 1f ? "<1" : Mathf.RoundToInt(pct).ToString()) + "%")).Append("  ");
            }
            var chest = settings.chestLoot;
            if (chest != null)
            {
                chest.Odds(tier, chestOdds);
                int cb = Best(chestOdds);
                float cp = chestOdds[cb] * 100f;
                sb.Append(" chest ").Append(Colored((Rarity)cb, (Rarity)cb + " " + (cp < 1f ? "<1" : Mathf.RoundToInt(cp).ToString()) + "%"));
            }
            return sb.ToString().TrimEnd();
        }

        private static int Best(float[] o)
        {
            for (int i = o.Length - 1; i > 0; i--) if (o[i] > 0f) return i;
            return 0;
        }

        private string Colored(Rarity r, string text)
            => "<color=#" + ColorUtility.ToHtmlStringRGB(style.RarityColor(r)) + ">" + text + "</color>";

        private static string DropLine(int tier)
        {
            int lo = ItemScaling.Clamp(tier - Combat.Loot.LootTableSO.LevelBand), hi = ItemScaling.Clamp(tier);
            return lo == hi ? "Drops item level " + hi : $"Drops item level {lo} to {hi}";
        }
    }
}
