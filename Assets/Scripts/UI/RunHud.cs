using TMPro;
using UnityEngine;
using Combat.Enemies;
using Combat.Runs;

namespace Combat.UI
{
    // Run panel in the top-right corner (tier, timer, progress) and run messages through the pickup toast.
    [RequireComponent(typeof(RectTransform))]
    public class RunHud : MonoBehaviour
    {
        [SerializeField] private UIStyleSO style;
        [Tooltip("Found in the scene if empty.")]
        [SerializeField] private RunManager run;
        [Tooltip("Run messages go here. Found in the scene if empty.")]
        [SerializeField] private PickupToast toast;

        [Header("Layout")]
        [SerializeField] private float width = 200f;
        [SerializeField] private float height = 70f;
        [SerializeField] private float margin = 16f;
        [SerializeField] private Color fillColor = new Color(0.86f, 0.7f, 0.42f, 1f);

        private RectTransform root;
        private RectTransform fill;
        private TMP_Text tierLabel;
        private TMP_Text timerLabel;
        private TMP_Text progressLabel;
        private int shownSeconds = -1;
        private float shownProgress = -1f;
        private RunManager.State shownState;
        private int shownTier = -1;

        private void Start()
        {
            if (run == null) run = RunManager.Active != null ? RunManager.Active : FindFirstObjectByType<RunManager>();
            if (toast == null) toast = FindFirstObjectByType<PickupToast>();
            Build();
            if (root != null) root.gameObject.SetActive(false);
            if (run == null) return;
            if (style != null) BossMarker.Create(transform, style, run);
            run.Started += HandleStarted;
            run.ProgressFilled += HandleFilled;
            run.BossStarted += HandleBoss;
            run.Died += HandleDied;
            run.Cleared += HandleCleared;
            run.Failed += HandleFailed;
        }

        private void OnDestroy()
        {
            if (run == null) return;
            run.Started -= HandleStarted;
            run.ProgressFilled -= HandleFilled;
            run.BossStarted -= HandleBoss;
            run.Died -= HandleDied;
            run.Cleared -= HandleCleared;
            run.Failed -= HandleFailed;
        }

        private void Build()
        {
            if (style == null) return;
            root = UIKit.Node(transform, "Run");
            UIKit.Anchor(root, Vector2.one, Vector2.one, new Vector2(-margin - width, -margin - height), new Vector2(-margin, -margin));
            UIKit.Stretch(UIKit.Box(root, "Back", style, style.panel, true, style.panelBorder).rectTransform);

            tierLabel = UIKit.Text(root, "Tier", style, "", style.headingSize, style.text, TextAlignmentOptions.MidlineLeft, heading: true);
            UIKit.Anchor(tierLabel.rectTransform, new Vector2(0f, 1f), Vector2.one, new Vector2(12f, -30f), new Vector2(-12f, -6f));
            timerLabel = UIKit.Text(root, "Timer", style, "", style.bodySize, style.text, TextAlignmentOptions.MidlineRight, role: TextRole.Number);
            UIKit.Anchor(timerLabel.rectTransform, new Vector2(0f, 1f), Vector2.one, new Vector2(12f, -30f), new Vector2(-12f, -6f));

            var track = UIKit.Box(root, "Track", style, style.barTrack, small: true);
            UIKit.Anchor(track.rectTransform, new Vector2(0f, 1f), Vector2.one, new Vector2(12f, -42f), new Vector2(-12f, -36f));
            var f = UIKit.Solid(track.transform, "Fill", fillColor);
            fill = f.rectTransform;
            UIKit.Anchor(fill, Vector2.zero, new Vector2(0f, 1f), Vector2.zero, Vector2.zero);

            progressLabel = UIKit.Text(root, "Progress", style, "", style.labelSize, style.textMuted, TextAlignmentOptions.MidlineLeft, heading: true);
            UIKit.Anchor(progressLabel.rectTransform, new Vector2(0f, 1f), Vector2.one, new Vector2(12f, -64f), new Vector2(-12f, -46f));
        }

        private void Update()
        {
            if (root == null || run == null) return;
            bool show = run.InRun && GameSettings.RunProgress.Value;
            if (root.gameObject.activeSelf != show) root.gameObject.SetActive(show);
            if (!show) return;

            if (run.RunTier != shownTier) { shownTier = run.RunTier; tierLabel.text = "Tier " + shownTier; }

            int seconds = Mathf.CeilToInt(Mathf.Max(0f, run.TimeLeft));
            if (seconds != shownSeconds) { shownSeconds = seconds; timerLabel.text = Clock(seconds); }

            float p = run.ProgressFraction;
            if (Mathf.Approximately(p, shownProgress) && run.Current == shownState) return;
            shownProgress = p;
            shownState = run.Current;
            var a = fill.anchorMax;
            a.x = run.Current == RunManager.State.Boss ? 1f : p;
            fill.anchorMax = a;
            progressLabel.text = run.Current == RunManager.State.Boss
                ? "Boss"
                : OnMap && run.ProgressFull ? "Find the boss"
                : $"{Mathf.FloorToInt(run.Progress)} / {Mathf.CeilToInt(run.ProgressTarget)}";
        }

        private static string Clock(int seconds) => $"{seconds / 60:00}:{seconds % 60:00}";

        private void Message(string title, string sub, Color color)
        {
            if (toast != null) toast.ShowMessage(title, sub, color);
        }

        private Color Accent => style != null ? style.accent : Color.white;
        private Color BossColor => style != null ? style.RankColor(EnemyRank.Boss) : Color.white;

        private void HandleStarted(RunManager r)
        {
            shownTier = -1;
            shownSeconds = -1;
            shownProgress = -1f;
            Message("Tier " + r.RunTier, "Run started  " + Clock(Mathf.CeilToInt(r.TimeLeft)), Accent);
        }

        private bool OnMap => run.Space is RunMaps;

        private void HandleFilled(RunManager r)
        {
            if (OnMap) Message("The boss is here", "Follow the marker", BossColor);
            else Message("Boss room ahead", "Progress full", Accent);
        }

        private void HandleBoss(RunManager r)
        {
            var boss = r.Space != null ? r.Space.Boss : null;
            var applier = boss != null ? boss.GetComponent<EnemyDefinitionApplier>() : null;
            Message("Boss", applier != null ? applier.DisplayName : null, BossColor);
        }

        private void HandleDied(RunManager r)
        {
            var s = r.Settings;
            if (s == null) return;
            float penalty = r.Current == RunManager.State.Boss ? s.bossDeathPenalty : s.deathPenalty;
            Message("-" + Mathf.RoundToInt(penalty) + " s", "Died", BossColor);
        }

        private void HandleCleared(RunManager r)
        {
            string deaths = r.Deaths == 1 ? "1 death" : r.Deaths + " deaths";
            Message("Tier " + r.RunTier + " cleared", Clock(Mathf.CeilToInt(r.TimeLeft)) + " left, " + deaths,
                    style != null ? style.positive : Color.green);
        }

        private void HandleFailed(RunManager r)
            => Message("Run failed", r.GaveUp ? "You gave up" : r.TimeLeft <= 0f ? "Out of time" : "Run ended", style != null ? style.negative : Color.red);
    }
}
