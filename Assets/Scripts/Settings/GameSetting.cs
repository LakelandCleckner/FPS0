using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

public enum SettingsTab { Gameplay, Controls, KeyBindings, Controller, Graphics, Audio, Interface, Accessibility }

// One player setting. Creating it is all it takes to get saving, reset and a row in Settings Lab.
public abstract class GameSetting
{
    private static readonly List<GameSetting> registered = new List<GameSetting>();
    internal static IReadOnlyList<GameSetting> Registered => registered;

    // Fixed forever: the settings file stores values under it.
    public string Id { get; }
    public SettingsTab Tab { get; }
    public string Group { get; }
    public string Name { get; }
    public string Note { get; }

    public event Action Changed;

    // True once game code has read the value (editor only; Settings Lab lists the ones nothing reads).
    public virtual bool WasRead => wasRead;
    private bool wasRead;

    // False for a setting with nothing of its own to save, apply or count.
    internal virtual bool IsStored => true;

    public abstract bool IsDefault { get; }
    public abstract string DefaultLabel { get; }
    // The current value as a settings screen shows it.
    public abstract string ShownLabel { get; }
    // False while a change waits for Apply on the settings screen.
    public abstract bool IsApplied { get; }
    public abstract string AppliedLabel { get; }

    protected GameSetting(string id, SettingsTab tab, string group, string name, string note)
    {
        Id = id;
        Tab = tab;
        Group = group;
        Name = name;
        Note = note;
        foreach (var other in registered)
            if (other.Id == id) Debug.LogError($"[Settings] Two settings use the id {id}.");
        registered.Add(this);
    }

    // Runs once every setting exists, before the file loads.
    internal virtual void Begin() { }

    public abstract void Reset();
    // Makes the current value the applied one.
    internal abstract void Keep();
    // Goes back to the applied value.
    internal abstract void PutBack();

    // The value as written in the settings file.
    internal abstract string ToText();
    // False leaves the value alone. Doesn't raise Changed.
    internal abstract bool TryLoad(string text);

    [System.Diagnostics.Conditional("UNITY_EDITOR")]
    protected void MarkRead() => wasRead = true;

    protected void RaiseChanged()
    {
        GameSettings.SaveSoon();
        Changed?.Invoke();
    }
}

public abstract class GameSetting<T> : GameSetting
{
    private T current;
    // Only means something while the settings screen holds changes
    private T applied;

    public T Default { get; }

    // What the game reads. Setting it raises Changed and saves shortly after, or on Apply while the settings screen is open.
    public T Value
    {
        get { MarkRead(); return current; }
        set
        {
            value = Fit(value);
            if (Same(value, current)) return;
            current = value;
            RaiseChanged();
        }
    }

    // For settings screens: the same value, without counting as the game reading it.
    public T ShownValue => current;
    internal T AppliedValue => GameSettings.HoldingChanges ? applied : current;

    public override bool IsDefault => Same(current, Default);
    public override bool IsApplied => !GameSettings.HoldingChanges || Same(current, applied);

    public override string DefaultLabel => Label(Default);
    public override string ShownLabel => Label(current);
    public override string AppliedLabel => Label(AppliedValue);

    protected GameSetting(string id, SettingsTab tab, string group, string name, T defaultValue, string note)
        : base(id, tab, group, name, note)
    {
        Default = defaultValue;
        current = defaultValue;
    }

    public override void Reset() => Value = Default;
    internal override void Keep() => applied = current;
    internal override void PutBack() => Value = applied;

    internal override bool TryLoad(string text)
    {
        if (!TryParse(text, out T value)) return false;
        current = value;
        return true;
    }

    protected abstract string Label(T value);
    // Brings a new value into the allowed range.
    protected virtual T Fit(T value) => value;
    // False for text that isn't an allowed value.
    protected abstract bool TryParse(string text, out T value);

    private static bool Same(T a, T b) => EqualityComparer<T>.Default.Equals(a, b);
}

// A number on a slider. Step is only for sliders; typed values can fall between steps.
public sealed class NumberSetting : GameSetting<float>
{
    public float Low { get; }
    public float High { get; }
    public float Step { get; }
    public string Unit { get; }

    // For numbers where the low end means none: its own label, and the smallest number above it.
    private readonly string noneLabel;
    private readonly float smallest;

    public NumberSetting(string id, SettingsTab tab, string group, string name,
        float defaultValue, float low, float high, float step, string unit, string note,
        string noneLabel = null, float smallest = 0f)
        : base(id, tab, group, name, defaultValue, note)
    {
        this.noneLabel = noneLabel;
        this.smallest = smallest;
        Low = low;
        High = high;
        Step = step;
        Unit = unit;
    }

    public string RangeLabel => noneLabel == null ? Label(Low) + " to " + Label(High) : $"{Label(smallest)} to {Label(High)}, or {noneLabel.ToLowerInvariant()}";
    protected override string Label(float value) => noneLabel != null && value == Low ? noneLabel : value.ToString("0.####", CultureInfo.InvariantCulture) + Unit;

    // Nearest slider step. Rounded so 0.1 comes out as exactly 0.1 and still counts as the default.
    public float Snap(float value)
    {
        double steps = Math.Round((value - (double)Low) / Step);
        return Fit((float)Math.Round(Low + steps * Step, 4));
    }

    // One slider step up or down.
    public float Stepped(int by)
    {
        if (noneLabel != null && by > 0 && ShownValue == Low) return smallest;
        if (noneLabel != null && by < 0 && ShownValue <= smallest) return Low;
        return Snap(ShownValue + by * Step);
    }

    protected override float Fit(float value)
    {
        if (float.IsNaN(value)) return Default;
        value = Mathf.Clamp(value, Low, High);
        if (noneLabel == null || value >= smallest) return value;
        return value < (Low + smallest) * 0.5f ? Low : smallest;
    }

    internal override string ToText() => ShownValue.ToString("R", CultureInfo.InvariantCulture);

    protected override bool TryParse(string text, out float value) =>
        float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value) && Fit(value) == value;
}

public sealed class SwitchSetting : GameSetting<bool>
{
    public SwitchSetting(string id, SettingsTab tab, string group, string name, bool defaultValue, string note)
        : base(id, tab, group, name, defaultValue, note) { }

    protected override string Label(bool value) => value ? "On" : "Off";

    internal override string ToText() => ShownValue ? "on" : "off";

    protected override bool TryParse(string text, out bool value)
    {
        value = text == "on";
        return value || text == "off";
    }
}

// What a settings screen needs from a choice without knowing its type.
public interface IChoiceSetting
{
    IReadOnlyList<string> Labels { get; }
    int Index { get; set; }
}

// One of an enum's values. The file stores the enum name, so labels can be reworded but enum names can't.
public sealed class ChoiceSetting<T> : GameSetting<T>, IChoiceSetting where T : struct, Enum
{
    private static readonly T[] Values = (T[])Enum.GetValues(typeof(T));

    public IReadOnlyList<string> Labels { get; }

    // Labels go in the enum's order.
    public ChoiceSetting(string id, SettingsTab tab, string group, string name, T defaultValue, string[] labels, string note)
        : base(id, tab, group, name, defaultValue, note)
    {
        Labels = labels;
        if (labels.Length != Values.Length) Debug.LogError($"[Settings] {id} has {labels.Length} labels for {Values.Length} choices.");
    }

    public int Index
    {
        get => Array.IndexOf(Values, ShownValue);
        set => Value = Values[Mathf.Clamp(value, 0, Values.Length - 1)];
    }

    protected override string Label(T value) => Labels[Array.IndexOf(Values, value)];

    internal override string ToText() => ShownValue.ToString();

    protected override bool TryParse(string text, out T value) =>
        Enum.TryParse(text, out value) && Array.IndexOf(Values, value) >= 0;
}

// One of a list only known while the game runs, such as what the monitor supports. A saved value stays even when it isn't on the list right now.
public sealed class ListSetting : GameSetting<string>, IChoiceSetting
{
    private readonly Func<IEnumerable<string>> choices;
    private readonly Func<string, string> label;
    private readonly Func<string, bool> allowed;

    public ListSetting(string id, SettingsTab tab, string group, string name, string defaultValue,
        Func<IEnumerable<string>> choices, Func<string, string> label, Func<string, bool> allowed, string note)
        : base(id, tab, group, name, defaultValue, note)
    {
        this.choices = choices;
        this.label = label;
        this.allowed = allowed;
    }

    public IReadOnlyList<string> Labels => Values().ConvertAll(v => label(v));

    public int Index
    {
        get => Values().IndexOf(ShownValue);
        set
        {
            var values = Values();
            Value = values[Mathf.Clamp(value, 0, values.Count - 1)];
        }
    }

    private List<string> Values()
    {
        var values = new List<string>(choices());
        if (!values.Contains(ShownValue)) values.Add(ShownValue);
        return values;
    }

    protected override string Label(string value) => label(value);

    internal override string ToText() => ShownValue;

    protected override bool TryParse(string text, out string value)
    {
        value = text;
        return value == Default || !string.IsNullOrEmpty(value) && allowed(value);
    }
}
