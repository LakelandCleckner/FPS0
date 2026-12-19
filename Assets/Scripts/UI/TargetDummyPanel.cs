using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Combat.Core;
using Combat.Runs;

namespace Combat.UI
{
    // Compact target dummy readout in the top-right corner: session stats, damage split, last direct hit, statuses, recent hits, time to kill and per weapon.
    // Shown while a dummy is in the scene and its readout is toggled on.
    [RequireComponent(typeof(RectTransform))]
    public class TargetDummyPanel : MonoBehaviour
    {
        [SerializeField] private UIStyleSO style;

        [Header("Layout")]
        [SerializeField] private float colWidth = 70f;
        [SerializeField] private float colGap = 8f;
        [Tooltip("Gap to the screen's top and right edges.")]
        [SerializeField] private float edgeGap = 8f;
        [SerializeField] private float pad = 4f;
        [SerializeField] private float textSize = 8f;
        [SerializeField] private float headSize = 7f;
        [Tooltip("Seconds between text refreshes.")]
        [Min(0f)] [SerializeField] private float refreshInterval = 0.1f;

        private sealed class ListRow
        {
            public GameObject Go;
            public Image Swatch;   // element icon
            public TMP_Text Label, Value;
        }

        private RectTransform root;
        private TMP_Text hint, dpsLabel, bestLabel, resists, resistHint;
        private TMP_Text health, dps, best, average, total, time, lastHit;
        private TMP_Text hits, shots, accuracy, critRate, critMult, precision, perShot;
        private TMP_Text direct, ticks, chains;
        private RectTransform typeList;
        private readonly List<ListRow> typeRows = new List<ListRow>();
        private readonly List<ListRow> statusRows = new List<ListRow>();
        private readonly List<ListRow> recentRows = new List<ListRow>();
        private readonly List<Combat.Status.StatusSO> activeStatuses = new List<Combat.Status.StatusSO>();
        private TMP_Text lastDamage, lastFactors, lastBase;
        private RectTransform statusList, recentList, killList, weaponList;
        private readonly List<ListRow> killRows = new List<ListRow>();
        private readonly List<ListRow> weaponRows = new List<ListRow>();
        private TMP_Text killHead;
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
            resists.text = "Resists: " + d.PresetName(d.ResistPreset);
            string rk = d.ResistKeyName;
            resistHint.text = string.IsNullOrEmpty(rk) ? "" : $"[{rk}] change";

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
                var row = i < typeRows.Count ? typeRows[i] : AddRow(typeList, typeRows);
                row.Go.SetActive(true);
                var t = types[i].Type;
                row.Label.text = t != null ? t.displayName : "Untyped";
                SetIcon(row.Swatch, t);
                row.Value.text = Share(types[i].Damage, s.Total);
            }
            for (int i = types.Count; i < typeRows.Count; i++) typeRows[i].Go.SetActive(false);

            FillLastHit(s);
            FillStatuses(d, s);
            FillRecent(s);
            FillKill(d, s);
            FillWeapons(s);
        }

        // Minor rank at highest cleared + 1: average DPS / best DPS, adjusted to each archetype's resistances.
        private void FillKill(TargetDummy d, DummySession s)
        {
            int tier = TargetDummy.KillTier;
            killHead.text = $"Kill T{tier} avg/best";
            var arch = d.Archetypes;
            int shown = Mathf.Max(1, arch.Count);
            for (int i = 0; i < shown; i++)
            {
                var row = i < killRows.Count ? killRows[i] : AddRow(killList, killRows, false);
                var a = i < arch.Count ? arch[i] : null;
                row.Go.SetActive(a != null || arch.Count == 0);
                if (a == null) { row.Label.text = "No archetypes"; row.Value.text = ""; continue; }
                float hp = d.HealthAt(a, tier);
                float f = d.DamageFactorAgainst(a);
                row.Label.text = a.StatSourceLabel;
                row.Value.text = $"{Ttk(hp, s.AverageDps * f)}/{Ttk(hp, s.BestDps * f)}";
            }
            for (int i = shown; i < killRows.Count; i++) killRows[i].Go.SetActive(false);
        }

        private void FillWeapons(DummySession s)
        {
            var w = s.ByWeapon;
            int shown = Mathf.Max(1, w.Count);
            for (int i = 0; i < shown; i++)
            {
                var row = i < weaponRows.Count ? weaponRows[i] : AddRow(weaponList, weaponRows, false);
                row.Go.SetActive(true);
                if (w.Count == 0) { row.Label.text = "None"; row.Value.text = ""; continue; }
                row.Label.text = w[i].Name;
                row.Value.text = $"{Num(w[i].Damage)} {Share(w[i].Damage, s.DirectDamage)}";
            }
            for (int i = shown; i < weaponRows.Count; i++) weaponRows[i].Go.SetActive(false);
        }

        // Seconds to kill, or "-" without damage.
        private static string Ttk(float hp, float dps)
        {
            if (hp <= 0f || dps <= 0f) return "-";
            float t = hp / dps;
            return t >= 100f ? "99+" : t.ToString(t >= 10f ? "0" : "0.0");
        }

        private void FillLastHit(DummySession s)
        {
            if (!s.HasLastDirect) { lastDamage.text = "-"; lastFactors.text = ""; lastBase.text = "-"; return; }
            var lt = s.LastDirectType;
            string icon = lt != null && style.inlineIcons != null ? lt.InlineIcon() : "";
            string type = lt == null ? "" : icon.Length > 0 ? icon : lt.displayName + " ";
            lastDamage.text = type + Num(s.LastDirectDamage) + Tags(s.LastDirectCrit, s.LastDirectPrecision);
            var sb = new System.Text.StringBuilder(64);
            var f = s.LastFactors;
            for (int i = 0; i < f.Count; i++)
            {
                if (i > 0) sb.Append("  ");
                sb.Append(f[i].Name).Append(" x").Append(f[i].Value.ToString("0.00"));
            }
            lastFactors.text = f.Count > 0 ? sb.ToString() : "No multipliers";
            lastBase.text = "~" + Num(s.LastDirectBase);
        }

        private void FillStatuses(TargetDummy d, DummySession s)
        {
            activeStatuses.Clear();
            if (d.Statuses != null) d.Statuses.GetActive(activeStatuses);
            int shown = Mathf.Max(1, activeStatuses.Count);
            for (int i = 0; i < shown; i++)
            {
                var row = i < statusRows.Count ? statusRows[i] : AddRow(statusList, statusRows);
                row.Go.SetActive(true);
                if (activeStatuses.Count == 0)
                {
                    SetIcon(row.Swatch, null, false);
                    row.Label.text = "None";
                    row.Value.text = "";
                    continue;
                }
                var st = activeStatuses[i];
                SetIcon(row.Swatch, st.damageType);
                row.Label.text = $"{st.name} x{d.Statuses.Stacks(st)} {d.Statuses.Remaining(st):0.0}s";
                float dmg = s.StatusDamage(st);
                row.Value.text = dmg > 0f ? Num(dmg) : "-";
            }
            for (int i = shown; i < statusRows.Count; i++) statusRows[i].Go.SetActive(false);
        }

        private void FillRecent(DummySession s)
        {
            for (int i = 0; i < DummySession.RecentCount; i++)
            {
                var row = recentRows[i];
                if (i >= s.RecentStored)
                {
                    SetIcon(row.Swatch, null, false);
                    row.Label.text = i == 0 ? "None" : "";
                    row.Value.text = "";
                    continue;
                }
                var r = s.Recent(i);
                SetIcon(row.Swatch, r.Type);
                row.Label.text = r.Status != null ? r.Status.name : r.Source == HitSource.Chain ? "Chain" : "Hit";
                row.Value.text = Num(r.Damage) + Tags(r.Crit, r.Precision);
            }
        }

        // The type's icon in its colour; a plain block in its colour when it has no icon, nothing when hidden.
        private void SetIcon(Image img, DamageTypeSO type, bool visible = true)
        {
            img.sprite = type != null ? type.icon : null;
            img.color = !visible ? Color.clear : type != null ? type.color : style.textMuted;
        }

        // " C" for a crit, " P" for a precision hit
        private static string Tags(bool crit, bool precision)
            => (crit ? " C" : "") + (precision ? " P" : "");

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
            rowHeight = UIKit.LineHeight(textSize);

            var box = UIKit.Box(transform, "DummyReadout", style, style.panel, true, style.panelBorder, small: true);
            root = box.rectTransform;
            root.anchorMin = root.anchorMax = root.pivot = Vector2.one;
            root.anchoredPosition = new Vector2(-edgeGap, -edgeGap);
            root.sizeDelta = new Vector2(colWidth * 2f + colGap + (pad + 2f) * 2f, 0f);
            UIKit.VStack(box, 2f, UIKit.Pad(pad + 2f, pad + 2f, pad, pad));
            var fit = root.gameObject.AddComponent<ContentSizeFitter>();
            fit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            var head = UIKit.Node(root, "Header");
            UIKit.HStack(head, 4f);
            UIKit.Size(head, height: UIKit.LineHeight(textSize));
            var title = UIKit.Text(head, "Title", style, "Target Dummy", textSize, style.accent, heading: true);
            UIKit.Size(title, flexWidth: 1f);
            hint = UIKit.Text(head, "Hint", style, "", headSize, style.textFaint, TextAlignmentOptions.MidlineRight);
            UIKit.Size(hint, flexWidth: 1f);

            var resistLine = UIKit.Node(root, "Resists");
            UIKit.HStack(resistLine, 4f);
            UIKit.Size(resistLine, height: rowHeight);
            resists = UIKit.Text(resistLine, "Preset", style, "", textSize, style.textMuted);
            UIKit.Size(resists, flexWidth: 2f);
            resistHint = UIKit.Text(resistLine, "Hint", style, "", headSize, style.textFaint, TextAlignmentOptions.MidlineRight);
            UIKit.Size(resistHint, flexWidth: 1f);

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

            Block("Last direct hit");
            lastDamage = Row(root, "Damage", out _);
            lastFactors = UIKit.Text(root, "Factors", style, "", headSize, style.textFaint, wrap: true);
            lastBase = Row(root, "Base", out _);

            Columns("Detail", out statusList, out recentList);
            Heading(statusList, "Statuses");
            Heading(recentList, "Recent");
            for (int i = 0; i < DummySession.RecentCount; i++) AddRow(recentList, recentRows);

            Columns("Kill", out killList, out weaponList);
            killHead = Heading(killList, "Kill");
            Heading(weaponList, "Per weapon");

            root.gameObject.SetActive(false);
        }

        // Two equal columns side by side.
        private void Columns(string name, out RectTransform left, out RectTransform right)
        {
            var row = UIKit.Node(root, name);
            var h = UIKit.HStack(row, colGap, null, TextAnchor.UpperLeft);
            h.childForceExpandWidth = true;
            left = Column(row, "Left");
            right = Column(row, "Right");
        }

        private RectTransform Column(RectTransform parent, string name)
        {
            var col = UIKit.Node(parent, name);
            UIKit.VStack(col, 0f);
            UIKit.Size(col, width: colWidth, flexWidth: 1f);
            return col;
        }

        private TMP_Text Heading(RectTransform col, string label)
        {
            var t = UIKit.Text(col, label, style, label, headSize, style.accent, heading: true);
            UIKit.Size(t, height: UIKit.LineHeight(headSize) + 2f);
            var rule = UIKit.Solid(col, "Rule", style.divider);
            UIKit.Size(rule, height: 1f);
            return t;
        }

        private TMP_Text Row(RectTransform parent, string label, out TMP_Text labelText)
        {
            var line = UIKit.Node(parent, label);
            UIKit.HStack(line, 2f);
            UIKit.Size(line, height: rowHeight);
            labelText = UIKit.Text(line, "Label", style, label, textSize, style.textMuted);
            UIKit.Size(labelText, flexWidth: 1f);
            var value = UIKit.Text(line, "Value", style, "-", textSize, style.text, TextAlignmentOptions.MidlineRight, role: TextRole.Number);
            UIKit.Size(value, flexWidth: 1f);
            return value;
        }

        // Full-width heading between blocks.
        private void Block(string label)
        {
            var gap = UIKit.Node(root, "Gap");
            UIKit.Size(gap, height: 2f);
            Heading(root, label);
        }

        // Element icon, label and value; pooled per list.
        private ListRow AddRow(RectTransform parent, List<ListRow> into, bool icon = true)
        {
            var row = new ListRow();
            var line = UIKit.Node(parent, "Row");
            UIKit.HStack(line, 2f);
            UIKit.Size(line, height: rowHeight);
            row.Go = line.gameObject;
            if (icon)
            {
                row.Swatch = UIKit.Solid(line, "Icon", Color.white);
                row.Swatch.preserveAspect = true;
                UIKit.Size(row.Swatch, rowHeight, rowHeight);
            }
            row.Label = UIKit.Text(line, "Label", style, "", textSize, style.textMuted);
            UIKit.Size(row.Label, flexWidth: 1f);
            row.Value = UIKit.Text(line, "Value", style, "-", textSize, style.text, TextAlignmentOptions.MidlineRight, role: TextRole.Number);
            UIKit.Size(row.Value, flexWidth: 1f);
            into.Add(row);
            return row;
        }
    }
}