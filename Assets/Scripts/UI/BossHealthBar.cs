using TMPro;
using UnityEngine;
using Combat.Enemies;
using Combat.Runs;

namespace Combat.UI
{
    // Boss health bar along the top of the HUD: rank icon and name over a wide bar. Hidden while no boss is alive, or while a run's boss waits for its fight.
    [RequireComponent(typeof(RectTransform))]
    public class BossHealthBar : MonoBehaviour
    {
        [SerializeField] private UIStyleSO style;

        [Header("Layout")]
        [Range(0.1f, 1f)] [SerializeField] private float width = 0.5f;
        [SerializeField] private float height = 12f;
        [SerializeField] private float top = 40f;
        [SerializeField] private Color fillColor = new Color(0.86f, 0.25f, 0.22f, 1f);

        private RectTransform root;
        private RectTransform fill;
        private TMP_Text nameLabel;
        private TMP_Text valueLabel;
        private EnemyDefinitionApplier shown;
        private float shownFraction = -1f;

        private void Start()
        {
            Build();
            if (root != null) root.gameObject.SetActive(false);
        }

        private void OnEnable()
        {
            ColorSets.Watch(ShowColor);
            ShowColor();
        }

        private void OnDisable() => ColorSets.Unwatch(ShowColor);

        private void ShowColor()
        {
            if (nameLabel != null) nameLabel.color = style.RankColor(EnemyRank.Boss);
        }

        private void Build()
        {
            if (style == null) return;
            root = UIKit.Node(transform, "Boss");
            UIKit.Anchor(root, new Vector2(0.5f - width * 0.5f, 1f), new Vector2(0.5f + width * 0.5f, 1f),
                         new Vector2(0f, -top - height), new Vector2(0f, -top));
            var track = UIKit.Box(root, "Track", style, style.barTrack, small: true);
            track.raycastTarget = false;
            UIKit.Stretch(track.rectTransform);
            var f = UIKit.Solid(root, "Fill", fillColor);
            f.raycastTarget = false;
            fill = f.rectTransform;
            UIKit.Anchor(fill, Vector2.zero, new Vector2(1f, 1f), Vector2.zero, Vector2.zero);

            nameLabel = UIKit.Text(root, "Name", style, "", style.headingSize, style.RankColor(EnemyRank.Boss), TextAlignmentOptions.Bottom, heading: true);
            nameLabel.raycastTarget = false;
            UIKit.Anchor(nameLabel.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, 3f), new Vector2(0f, 26f));

            valueLabel = UIKit.Text(root, "Value", style, "", style.labelSize, style.textMuted, TextAlignmentOptions.Top);
            valueLabel.raycastTarget = false;
            UIKit.Anchor(valueLabel.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, -20f), new Vector2(0f, -2f));
        }

        private void Update()
        {
            if (root == null) return;
            var boss = FindBoss();
            if (boss != shown)
            {
                shown = boss;
                shownFraction = -1f;
                root.gameObject.SetActive(boss != null);
                if (boss != null) nameLabel.text = boss.DisplayName;
            }
            if (boss == null) return;

            float max = Mathf.Max(1f, boss.Health.MaxHealth);
            float cur = Mathf.Max(0f, boss.Health.CurrentHealth);
            float frac = cur / max;
            if (Mathf.Approximately(frac, shownFraction)) return;
            shownFraction = frac;
            var a = fill.anchorMax;
            a.x = frac;
            fill.anchorMax = a;
            valueLabel.text = $"{Mathf.CeilToInt(cur)} / {Mathf.CeilToInt(max)}";
        }

        // The first living boss-rank enemy.
        private static EnemyDefinitionApplier FindBoss()
        {
            var run = RunManager.Active;
            if (run != null && run.Current == RunManager.State.Running) return null;
            var active = EnemyDefinitionApplier.Active;
            for (int i = 0; i < active.Count; i++)
            {
                var e = active[i];
                if (e != null && e.Rank == EnemyRank.Boss && e.Health != null && e.Health.CurrentHealth > 0f) return e;
            }
            return null;
        }
    }
}
