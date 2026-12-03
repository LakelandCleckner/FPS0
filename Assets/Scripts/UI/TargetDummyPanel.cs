using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Combat.Core;
using Combat.Runs;

namespace Combat.UI
{
    // Compact target dummy readout in the top-right corner: two columns of session stats, then the damage split.
    // Shown while a dummy is in the scene and its readout is toggled on.
    [RequireComponent(typeof(RectTransform))]
    public class TargetDummyPanel : MonoBehaviour
    {
        [SerializeField] private UIStyleSO style;

        [Header("Layout")]
        [SerializeField] private float columnWidth = 125f;
        [SerializeField] private float columnGap = 14f;
        [Tooltip("Gap to the screen's top and right edges.")]
        [SerializeField] private float screenGap = 12f;
        [SerializeField] private float boxPadding = 7f;
        [SerializeField] private float fontSize = 11f;
        [SerializeField] private float headingSize = 9f;
        [Tooltip("Seconds between text refreshes.")]
        [Min(0f)] [SerializeField] private float refreshInterval = 0.1f;

        private sealed class TypeRow
        {
            public GameObject Go;
            public Image Swatch;
            public TMP_Text Label, Value;
        }

        private RectTransform root;
        private TMP_Text hint, dpsLabel, bestLabel;
        private TMP_Text health, dps, best, average, total, time, lastHit;
        private TMP_Text hits, shots, accuracy, critRate, critMult, precision, perShot;
        private TMP_Text direct, ticks, chains;
        private RectTransform typeList;
        private readonly List<TypeRow> typeRows = new List<TypeRow>();
        private float nextRefresh;
        private float rowHeight;

        private void Start() => Build();

        private void LateUpdate()
        {
            if (root == null) return;
            var dummy = TargetDummy.Active.Count > 0 ? TargetDummy.Active[0] : null;
            bool show = dummy != null && dummy.Session != null && TargetDummy.ReadoutVisible;
            if (root.gameObject.activeSelf != show) { root.gameObject.SetActive(show); nextRefresh = 0f; }
            if (!show || Time.unscaledTime < nextRefresh) return;
            nextRefresh = Time.unscaledTime + refreshInterval;
            Fill(dummy);
        }

        private void Fill(TargetDummy d)
        {
            var s = d.Session;
            string key = d.ResetKeyName;
            hint.text = string.IsNullOrEmpty(key) ? "" : $"[{key}] reset";

            string w = s.Window.ToString("0.#");
            dpsLabel.text = $"DPS {w}s";
            bestLabel.text = $"Best {w}s";
            health.text = $"{Num(d.Health.CurrentHealth)}/{Num(d.Health.MaxHealth)}";
            dps.text = Num(s.Dps);
            best.text = s.BestDps > 0f ? Num(s.BestDps) : "-";
            average.text = s.Started ? Num(s.AverageDps) : "-";
            total.text = Num(s.Total);
            time.text = s.Started ? Seconds(s.Duration) : "-";
            lastHit.text = s.LastHit > 0f ? Num(s.LastHit) : "-";

            hits.text = s.Hits.ToString();
            shots.text = $"{s.ShotsHit}/{s.ShotsFired}";
            accuracy.text = s.ShotsFired > 0 ? Percent(s.Accuracy) : "-";
            critRate.text = s.DirectHits > 0 ? Percent(s.CritRate) : "-";
            critMult.text = s.Crits > 0 ? "x" + s.AverageCritMultiplier.ToString("0.00") : "-";
            precision.text = s.DirectHits > 0 ? Percent(s.PrecisionRate) : "-";
            perShot.text = s.ShotsHit > 0 ? Num(s.DamagePerShot) : "-";

            direct.text = Share(s.SourceDamage(HitSource.Direct), s.Total);
            ticks.text = Share(s.SourceDamage(HitSource.StatusTick), s.Total);
            chains.text = Share(s.SourceDamage(HitSource.Chain), s.Total);

            var types = s.ByType;
            for (int i = 0; i < types.Count; i++)
            {
                var row = i < typeRows.Count ? typeRows[i] : AddTypeRow();
                row.Go.SetActive(true);
                var t = types[i].Type;
                row.Label.text = t != null ? t.displayName : "Untyped";
                row.Swatch.color = t != null ? t.color : style.textMuted;
                row.Value.text = Share(types[i].Damage, s.Total);
            }
            for (int i = types.Count; i < typeRows.Count; i++) typeRows[i].Go.SetActive(false);
        }

        private static string Num(float v)
        {
            if (v >= 1000000f) return (v / 1000000f).ToString("0.##") + "m";
            if (v >= 10000f) return (v / 1000f).ToString("0.#") + "k";
            return v.ToString("0");
        }

        private static string Percent(float f) => (f * 100f).ToString("0") + "%";

        private static string Share(float part, float total) => total > 0f && part > 0f ? Percent(part / total) : "-";

        private static string Seconds(float t)
            => t >= 60f ? $"{Mathf.FloorToInt(t / 60f)}:{Mathf.FloorToInt(t % 60f):00}" : t.ToString("0.0") + "s";

        // ------------------------------------------------------------------ build

        private void Build()
        {
            if (style == null) return;
            rowHeight = UIKit.LineHeight(fontSize);

            var box = UIKit.Box(transform, "DummyReadout", style, style.panel, true, style.panelBorder, small: true);
            root = box.rectTransform;
            root.anchorMin = root.anchorMax = root.pivot = Vector2.one;
            root.anchoredPosition = new Vector2(-screenGap, -screenGap);
            root.sizeDelta = new Vector2(columnWidth * 2f + columnGap + (boxPadding + 2f) * 2f, 0f);
            UIKit.VStack(box, 3f, UIKit.Pad(boxPadding + 2f, boxPadding + 2f, boxPadding, boxPadding));
            var fit = root.gameObject.AddComponent<ContentSizeFitter>();
            fit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            var head = UIKit.Node(root, "Header");
            UIKit.HStack(head, 6f);
            UIKit.Size(head, height: UIKit.LineHeight(fontSize));
            var title = UIKit.Text(head, "Title", style, "Target Dummy", fontSize, style.accent, heading: true);
            UIKit.Size(title, flexWidth: 1f);
            hint = UIKit.Text(head, "Hint", style, "", headingSize, style.textFaint, TextAlignmentOptions.MidlineRight);
            UIKit.Size(hint, flexWidth: 1f);

            Columns("Stats", out var left, out var right);
            Heading(left, "Damage");
            health = Row(left, "Health", out _);
            dps = Row(left, "DPS", out dpsLabel);
            best = Row(left, "Best", out bestLabel);
            average = Row(left, "Average", out _);
            total = Row(left, "Total", out _);
            time = Row(left, "Time", out _);
            lastHit = Row(left, "Last hit", out _);

            Heading(right, "Hits");
            hits = Row(right, "Hits", out _);
            shots = Row(right, "Shots", out _);
            accuracy = Row(right, "Accuracy", out _);
            critRate = Row(right, "Crit", out _);
            critMult = Row(right, "Avg crit", out _);
            precision = Row(right, "Precision", out _);
            perShot = Row(right, "Per shot", out _);

            Columns("Split", out var source, out typeList);
            Heading(source, "Source");
            direct = Row(source, "Direct", out _);
            ticks = Row(source, "Ticks", out _);
            chains = Row(source, "Chains", out _);
            Heading(typeList, "Type");

            root.gameObject.SetActive(false);
        }

        // Two equal columns side by side.
        private void Columns(string name, out RectTransform left, out RectTransform right)
        {
            var row = UIKit.Node(root, name);
            var h = UIKit.HStack(row, columnGap, null, TextAnchor.UpperLeft);
            h.childForceExpandWidth = true;
            left = Column(row, "Left");
            right = Column(row, "Right");
        }

        private RectTransform Column(RectTransform parent, string name)
        {
            var col = UIKit.Node(parent, name);
            UIKit.VStack(col, 0f);
            UIKit.Size(col, width: columnWidth, flexWidth: 1f);
            return col;
        }

        private void Heading(RectTransform col, string label)
        {
            var t = UIKit.Text(col, label, style, label, headingSize, style.accent, heading: true);
            UIKit.Size(t, height: UIKit.LineHeight(headingSize) + 2f);
            var rule = UIKit.Solid(col, "Rule", style.divider);
            UIKit.Size(rule, height: 1f);
        }

        private TMP_Text Row(RectTransform parent, string label, out TMP_Text labelText)
        {
            var line = UIKit.Node(parent, label);
            UIKit.HStack(line, 4f);
            UIKit.Size(line, height: rowHeight);
            labelText = UIKit.Text(line, "Label", style, label, fontSize, style.textMuted);
            UIKit.Size(labelText, flexWidth: 1f);
            var value = UIKit.Text(line, "Value", style, "-", fontSize, style.text, TextAlignmentOptions.MidlineRight, role: TextRole.Number);
            UIKit.Size(value, flexWidth: 1f);
            return value;
        }

        private TypeRow AddTypeRow()
        {
            var row = new TypeRow();
            var line = UIKit.Node(typeList, "Type");
            UIKit.HStack(line, 4f);
            UIKit.Size(line, height: rowHeight);
            row.Go = line.gameObject;
            row.Swatch = UIKit.Solid(line, "Swatch", Color.white);
            UIKit.Size(row.Swatch, 6f, 6f);
            row.Label = UIKit.Text(line, "Label", style, "", fontSize, style.textMuted);
            UIKit.Size(row.Label, flexWidth: 1f);
            row.Value = UIKit.Text(line, "Value", style, "-", fontSize, style.text, TextAlignmentOptions.MidlineRight, role: TextRole.Number);
            UIKit.Size(row.Value, flexWidth: 1f);
            typeRows.Add(row);
            return row;
        }
    }
}