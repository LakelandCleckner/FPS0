using TMPro;
using UnityEngine;
using Combat.Progression;
using Combat.Weapons;

namespace Combat.UI
{
    // Player XP bar along the bottom of the HUD, and level-up messages through the pickup toast.
    [RequireComponent(typeof(RectTransform))]
    public class XpBar : MonoBehaviour
    {
        [SerializeField] private UIStyleSO style;
        [Tooltip("Found on the local player if empty.")]
        [SerializeField] private PlayerXp xp;
        [Tooltip("Level-up messages go here. Found in the scene if empty.")]
        [SerializeField] private PickupToast toast;

        [Header("Layout")]
        [Range(0.1f, 1f)] [SerializeField] private float width = 0.4f;
        [SerializeField] private float height = 6f;
        [SerializeField] private float bottom = 10f;
        [SerializeField] private Color fillColor = new Color(0.62f, 0.52f, 0.95f, 1f);

        private GearXp gear;
        private RectTransform root;
        private RectTransform fill;
        private TMP_Text label;
        private float shown = -1f;
        private int shownLevel = -1;

        private void Start()
        {
            if (xp == null) xp = FindFirstObjectByType<PlayerXp>();
            if (toast == null) toast = FindFirstObjectByType<PickupToast>();
            gear = xp != null ? xp.GetComponent<GearXp>() : null;
            Build();
            GameSettings.ExperienceBar.Changed += Show;
            Show();
            if (xp != null) xp.LevelledUp += HandlePlayerLevel;
            if (gear != null)
            {
                gear.ItemLevelledUp += HandleItemLevel;
                gear.MasteryLevelledUp += HandleMasteryLevel;
            }
        }

        private void OnDestroy()
        {
            GameSettings.ExperienceBar.Changed -= Show;
            if (xp != null) xp.LevelledUp -= HandlePlayerLevel;
            if (gear != null)
            {
                gear.ItemLevelledUp -= HandleItemLevel;
                gear.MasteryLevelledUp -= HandleMasteryLevel;
            }
        }

        private void Show()
        {
            if (root != null) root.gameObject.SetActive(GameSettings.ExperienceBar.Value);
        }

        private void Build()
        {
            if (style == null) return;
            root = UIKit.Node(transform, "Xp");
            UIKit.Anchor(root, new Vector2(0.5f - width * 0.5f, 0f), new Vector2(0.5f + width * 0.5f, 0f),
                         new Vector2(0f, bottom), new Vector2(0f, bottom + height));
            var track = UIKit.Box(root, "Track", style, style.barTrack, small: true);
            track.raycastTarget = false;
            UIKit.Stretch(track.rectTransform);
            var f = UIKit.Solid(root, "Fill", fillColor);
            f.raycastTarget = false;
            fill = f.rectTransform;
            UIKit.Anchor(fill, Vector2.zero, new Vector2(0f, 1f), Vector2.zero, Vector2.zero);

            label = UIKit.Text(root, "Level", style, "", style.labelSize, style.textMuted, TextAlignmentOptions.BottomLeft, heading: true);
            label.raycastTarget = false;
            UIKit.Anchor(label.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, 2f), new Vector2(0f, 20f));
        }

        private void Update()
        {
            if (xp == null || xp.Player == null || fill == null) return;
            float p = xp.Player.Progress;
            int level = xp.Player.Level;
            if (Mathf.Approximately(p, shown) && level == shownLevel) return;
            shown = p;
            shownLevel = level;
            var max = fill.anchorMax;
            max.x = p;
            fill.anchorMax = max;
            label.text = $"Lv {level}    {Mathf.FloorToInt(xp.Player.Xp)} / {Mathf.CeilToInt(xp.Player.Needed)} XP";
        }

        private void HandlePlayerLevel(int level)
        {
            if (toast == null) return;
            toast.ShowMessage("Level " + level, xp.AttributePoints > 0 ? xp.AttributePoints + " attribute points to spend" : null, fillColor);
        }

        private void HandleItemLevel(object item, int level)
        {
            if (toast == null || style == null) return;
            var rarity = ItemText.RarityOf(item);
            toast.ShowMessage(ItemText.Name(item) + "  Lv " + level, "Item level up", rarity.HasValue ? style.RarityColor(rarity.Value) : style.text);
        }

        private void HandleMasteryLevel(WeaponArchetypeSO archetype, int level)
        {
            if (toast == null || archetype == null) return;
            string name = string.IsNullOrEmpty(archetype.displayName) ? archetype.name : archetype.displayName;
            toast.ShowMessage(name + " mastery " + level, "Mastery level up", style != null ? style.accent : Color.white);
        }
    }
}
