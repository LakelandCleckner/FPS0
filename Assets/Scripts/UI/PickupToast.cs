using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Combat.Economy;
using Combat.Loadout;
using Combat.Loot;
using Combat.Perks;

namespace Combat.UI
{
    // Stacking HUD rows for picked-up items: rarity bar, name in its rarity colour, kind line, and a Vault tag on overflow.
    [RequireComponent(typeof(RectTransform))]
    public class PickupToast : MonoBehaviour
    {
        [SerializeField] private UIStyleSO style;
        [Tooltip("Only this inventory's pickups show. Found on the local player if empty.")]
        [SerializeField] private PlayerInventory inventory;

        [Header("Timing")]
        [Tooltip("Pickups of the same currency within this many seconds add to one row.")]
        [Min(0f)] [SerializeField] private float coinMergeWindow = 1.5f;
        [Min(0f)] [SerializeField] private float fadeOut = 0.4f;
        [Min(0f)] [SerializeField] private float slideIn = 0.15f;

        [Header("Layout")]
        [Min(1)] [SerializeField] private int maxRows = 5;
        [SerializeField] private float rowHeight = 54f;
        [SerializeField] private float spacing = 6f;
        [Tooltip("How far rows slide in from the right.")]
        [SerializeField] private float slideDistance = 40f;

        private sealed class Row
        {
            public RectTransform Rect;
            public CanvasGroup Group;
            public float Age;
            public float Y;
            // Coin rows only.
            public CurrencySO Currency;
            public long Amount;
            public float LastAdd;
            public TMP_Text Title, Sub;
            public Image Border, Bar;
            // Item rows only
            public GameObject VaultTag;
        }

        private static float Lifetime => GameSettings.PickupMessageTime.Value;

        private readonly List<Row> rows = new List<Row>();   // newest first
        // Hidden rows waiting to be shown again; item rows wrap their name and carry the Vault tag
        private readonly Stack<Row> freeMessages = new Stack<Row>();
        private readonly Stack<Row> freeItems = new Stack<Row>();

        private void Awake()
        {
            if (style == null) return;
            for (int i = 0; i < maxRows; i++)
            {
                Park(NewRow(false));
                Park(NewRow(true));
            }
        }

        private void OnEnable()
        {
            ItemDrop.Collected += HandleCollected;
            CoinDrop.Collected += HandleCoins;
        }

        private void OnDisable()
        {
            ItemDrop.Collected -= HandleCollected;
            CoinDrop.Collected -= HandleCoins;
        }

        private void HandleCoins(PlayerWallet wallet, CurrencySO currency, int amount)
        {
            if (!GameSettings.PickupMessages.Value) return;
            if (inventory == null) inventory = LocalInventory();
            if (inventory != null && wallet.GetComponent<PlayerInventory>() != inventory) return;
            ShowCoins(currency, amount, wallet.Amount(currency));
        }

        // "+142 Gold" in the currency colour over the new total; adds to a recent row of the same currency.
        public void ShowCoins(CurrencySO currency, int amount, long total)
        {
            if (style == null || currency == null || amount <= 0) return;
            float now = Time.unscaledTime;
            foreach (var r in rows)
            {
                if (r.Currency != currency || now - r.LastAdd > coinMergeWindow || r.Age >= Lifetime - fadeOut) continue;
                r.Amount += amount;
                r.LastAdd = now;
                r.Age = Mathf.Min(r.Age, slideIn);
                CoinText(r, total);
                return;
            }

            while (rows.Count >= maxRows) Remove(rows.Count - 1);
            var row = BuildMessage("", "", currency.color);
            row.Currency = currency;
            row.Amount = amount;
            row.LastAdd = now;
            CoinText(row, total);
            rows.Insert(0, row);
            Place(row, 0f, true);
        }

        private static void CoinText(Row r, long total)
        {
            r.Title.text = "+" + PlayerWallet.Abbreviate(r.Amount) + " " + r.Currency.DisplayName;
            r.Sub.text = PlayerWallet.Abbreviate(total) + " total";
        }

        private void HandleCollected(PlayerInventory from, object item, bool toVault)
        {
            if (!GameSettings.PickupMessages.Value || ItemText.RarityOf(item) < GameSettings.PickupMessagesFrom.Value) return;
            if (inventory == null) inventory = LocalInventory();
            if (inventory != null && from != inventory) return;
            Show(item, toVault);
        }

        private static PlayerInventory LocalInventory()
        {
            var router = PlayerInputRouter.Local;
            if (router != null)
            {
                var inv = router.GetComponentInParent<PlayerInventory>();
                if (inv == null) inv = router.GetComponentInChildren<PlayerInventory>();
                if (inv != null) return inv;
            }
            return FindFirstObjectByType<PlayerInventory>();
        }

        public void Show(object item, bool toVault)
        {
            if (style == null || item == null) return;

            while (rows.Count >= maxRows) Remove(rows.Count - 1);
            var row = Build(item, toVault);
            rows.Insert(0, row);
            Place(row, 0f, true);
        }

        private void Update()
        {
            float dt = Time.unscaledDeltaTime;
            for (int i = rows.Count - 1; i >= 0; i--)
            {
                var r = rows[i];
                r.Age += dt;
                if (r.Age >= Lifetime) { Remove(i); continue; }

                float fadeIn = slideIn > 0f ? Mathf.Clamp01(r.Age / slideIn) : 1f;
                float fade = fadeOut > 0f ? Mathf.Clamp01((Lifetime - r.Age) / fadeOut) : 1f;
                r.Group.alpha = Mathf.Min(fadeIn, fade);
            }

            bool slides = GameSettings.MenuAnimations.Value;
            for (int i = 0; i < rows.Count; i++)
            {
                var r = rows[i];
                float target = i * (rowHeight + spacing);
                r.Y = slides ? Mathf.Lerp(r.Y, target, 1f - Mathf.Exp(-18f * dt)) : target;
                Place(r, slides && slideIn > 0f ? 1f - Mathf.Clamp01(r.Age / slideIn) : 0f, false);
            }
        }

        // A text row in the same stack: title in the given colour over a muted line, e.g. level-ups.
        public void ShowMessage(string title, string sub, Color color)
        {
            if (style == null || string.IsNullOrEmpty(title)) return;
            while (rows.Count >= maxRows) Remove(rows.Count - 1);
            var row = BuildMessage(title, sub, color);
            rows.Insert(0, row);
            Place(row, 0f, true);
        }

        private Row BuildMessage(string title, string sub, Color color)
        {
            var r = Rent(false, color);
            r.Title.color = color;
            r.Title.text = title;
            r.Sub.text = sub ?? "";
            return r;
        }

        // An empty row; texts and colours are set each time it is shown
        private Row NewRow(bool item)
        {
            var s = style;
            var rt = UIKit.Node(transform, item ? "Pickup" : "Message");
            rt.anchorMin = new Vector2(0f, 0f);
            rt.anchorMax = new Vector2(1f, 0f);
            rt.pivot = new Vector2(1f, 0f);
            rt.sizeDelta = new Vector2(0f, rowHeight);
            var group = rt.gameObject.AddComponent<CanvasGroup>();
            group.alpha = 0f;
            group.blocksRaycasts = false;
            group.interactable = false;

            var back = UIKit.Stretch(UIKit.Box(rt, "Back", s, s.panel).rectTransform);
            var border = UIKit.Outline(back, s, s.tileBorder);
            var bar = UIKit.Solid(rt, "Bar", s.text);
            UIKit.Anchor(bar.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(0f, 6f), new Vector2(4f, -6f));

            var row = new Row { Rect = rt, Group = group, Border = border, Bar = bar };
            row.Title = UIKit.Text(rt, "Title", s, "", s.bodySize, s.text, lines: item ? 2 : 1);
            row.Sub = UIKit.Text(rt, "Sub", s, "", s.smallSize - 1f, s.textMuted);
            PlaceTexts(row, 16f);

            if (item)
            {
                var tag = UIKit.Box(rt, "Vault", s, new Color(s.accent.r, s.accent.g, s.accent.b, 0.16f), true, s.accent);
                UIKit.Anchor(tag.rectTransform, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-80f, -12f), new Vector2(-12f, 12f));
                var t = UIKit.Text(tag.transform, "Text", s, "Vault", s.labelSize, s.accent, TextAlignmentOptions.Center, heading: true);
                t.characterSpacing = 2f;
                UIKit.Stretch(t.rectTransform);
                row.VaultTag = tag.gameObject;
            }
            return row;
        }

        // Title over the muted line, stopping this far short of the right edge
        private static void PlaceTexts(Row r, float right)
        {
            UIKit.Anchor(r.Title.rectTransform, new Vector2(0f, 0.5f), new Vector2(1f, 1f), new Vector2(18f, 0f), new Vector2(-right, -4f));
            UIKit.Anchor(r.Sub.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 0.5f), new Vector2(18f, 4f), new Vector2(-right, 0f));
        }

        // Bottom-right anchored, stacking upward; slide is 1 at spawn and 0 once in place.
        private void Place(Row r, float slide, bool snap)
        {
            if (snap) r.Y = 0f;
            float ease = slide * slide;
            r.Rect.anchoredPosition = new Vector2(ease * slideDistance, r.Y);
        }

        private void Remove(int index)
        {
            var r = rows[index];
            rows.RemoveAt(index);
            if (r.Rect != null) Park(r);
        }

        private void Park(Row r)
        {
            r.Rect.gameObject.SetActive(false);
            (r.VaultTag != null ? freeItems : freeMessages).Push(r);
        }

        // A clean row, drawn over the others, its bar and border in the given colour
        private Row Rent(bool item, Color color)
        {
            var free = item ? freeItems : freeMessages;
            var r = free.Count > 0 ? free.Pop() : NewRow(item);
            r.Age = 0f;
            r.Currency = null;
            r.Amount = 0;
            r.LastAdd = 0f;
            r.Group.alpha = 0f;
            r.Bar.color = color;
            r.Border.color = new Color(color.r, color.g, color.b, style.rarityBorderAlpha);
            r.Rect.SetAsLastSibling();
            r.Rect.gameObject.SetActive(true);
            return r;
        }

        private Row Build(object item, bool toVault)
        {
            var s = style;
            var rarity = ItemText.RarityOf(item);
            Color rc = rarity.HasValue ? s.RarityColor(rarity.Value) : s.text;

            var r = Rent(true, rc);
            PlaceTexts(r, toVault ? 92f : 16f);
            r.VaultTag.SetActive(toVault);

            r.Title.color = rarity.HasValue && rarity.Value != Rarity.Common ? rc : s.text;
            r.Title.text = ItemText.Name(item) ?? "";
            string kind = ItemText.Kind(item);
            r.Sub.text = (rarity.HasValue ? rarity.Value + (string.IsNullOrEmpty(kind) ? "" : "  /  " + kind) : kind) ?? "";
            return r;
        }
    }
}
