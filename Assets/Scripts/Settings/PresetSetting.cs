using System;
using System.Collections.Generic;
using System.Linq;

// Sets a group of other settings at once. Nothing of its own is saved: it shows the preset their values match, or Custom.
public sealed class PresetSetting : GameSetting, IChoiceSetting
{
    private const int Custom = -1;

    // One setting the preset sets, with its value in every preset.
    public abstract class Part
    {
        internal abstract GameSetting Setting { get; }
        internal abstract bool Matches(int preset, bool applied);
        internal abstract void Set(int preset);
    }

    private sealed class Part<T> : Part
    {
        private readonly GameSetting<T> setting;
        private readonly T[] values;

        public Part(GameSetting<T> setting, T[] values)
        {
            this.setting = setting;
            this.values = values;
        }

        internal override GameSetting Setting => setting;
        internal override bool Matches(int preset, bool applied) =>
            EqualityComparer<T>.Default.Equals(applied ? setting.AppliedValue : setting.ShownValue, values[preset]);
        internal override void Set(int preset) => setting.Value = values[preset];
    }

    // Values go in the presets' order.
    public static Part Of<T>(GameSetting<T> setting, params T[] values) => new Part<T>(setting, values);

    private readonly int standard;
    private readonly Func<Part[]> list;
    private Part[] parts;
    private bool setting;

    // Custom isn't in here, because it can't be picked.
    public IReadOnlyList<string> Labels { get; }

    // standard = the preset that is every part's default. The parts come from a function because they are created after the preset, which is listed first.
    public PresetSetting(string id, SettingsTab tab, string group, string name, string[] labels, int standard, Func<Part[]> parts, string note)
        : base(id, tab, group, name, note)
    {
        Labels = labels;
        this.standard = standard;
        list = parts;
    }

    // Once every setting exists, before the file loads.
    internal override void Begin()
    {
        parts = list();
        foreach (var p in parts) p.Setting.Changed += PartChanged;
        if (Find(false) != standard) UnityEngine.Debug.LogError($"[Settings] {Id}: {Labels[standard]} isn't every setting's default.");
    }

    internal override bool IsStored => false;
    public override bool WasRead => parts.All(p => p.Setting.WasRead);

    public override bool IsDefault => Find(false) == standard;
    public override bool IsApplied => Find(false) == Find(true);
    public override string DefaultLabel => Labels[standard];
    public override string ShownLabel => Label(Find(false));
    public override string AppliedLabel => Label(Find(true));

    // -1 while it is Custom.
    public int Index
    {
        get => Find(false);
        set
        {
            if (value < 0 || value >= Labels.Count) return;
            setting = true;
            foreach (var p in parts) p.Set(value);
            setting = false;
            RaiseChanged();
        }
    }

    public override void Reset() => Index = standard;

    // The parts look after their own values.
    internal override void Keep() { }
    internal override void PutBack() { }
    internal override string ToText() => "";
    internal override bool TryLoad(string text) => true;

    private void PartChanged()
    {
        if (!setting) RaiseChanged();
    }

    private int Find(bool applied)
    {
        for (int i = 0; i < Labels.Count; i++)
            if (parts.All(p => p.Matches(i, applied))) return i;
        return Custom;
    }

    private string Label(int preset) => preset == Custom ? "Custom" : Labels[preset];
}
