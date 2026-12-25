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
    public bool WasRead { get; private set; }

    public abstract bool IsDefault { get; }
    public abstract string DefaultLabel { get; }
    // The current value as a settings screen shows it.
    public abstract string ShownLabel { get; }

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

    public abstract void Reset();

    // The value as written in the settings file.
    internal abstract string ToText();
    // False leaves the value alone. Doesn't raise Changed.
    internal abstract bool TryLoad(string text);

    [System.Diagnostics.Conditional("UNITY_EDITOR")]
    protected void MarkRead() => WasRead = true;

    protected void RaiseChanged()
    {
        GameSettings.SaveSoon();
        Changed?.Invoke();
    }
}

public abstract class GameSetting<T> : GameSetting
{
    private T current;

    public T Default { get; }

    // What the game reads. Setting it saves shortly after and raises Changed.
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

    public override bool IsDefault => Same(current, Default);

    protected GameSetting(string id, SettingsTab tab, string group, string name, T defaultValue, string note)
        : base(id, tab, group, name, note)
    {
        Default = defaultValue;
        current = defaultValue;
    }

    public override void Reset() => Value = Default;

    internal override bool TryLoad(string text)
    {
        if (!TryParse(text, out T value)) return false;
        current = value;
        return true;
    }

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

    public NumberSetting(string id, SettingsTab tab, string group, string name,
        float defaultValue, float low, float high, float step, string unit, string note)
        : base(id, tab, group, name, defaultValue, note)
    {
        Low = low;
        High = high;
        Step = step;
        Unit = unit;
    }

    public override string DefaultLabel => Label(Default);
    public override string ShownLabel => Label(ShownValue);
    public string RangeLabel => Label(Low) + " to " + Label(High);
    private string Label(float value) => value.ToString("0.####", CultureInfo.InvariantCulture) + Unit;

    // Nearest slider step. Rounded so 0.1 comes out as exactly 0.1 and still counts as the default.
    public float Snap(float value)
    {
        double steps = Math.Round((value - (double)Low) / Step);
        return Fit((float)Math.Round(Low + steps * Step, 4));
    }

    protected override float Fit(float value) => float.IsNaN(value) ? Default : Mathf.Clamp(value, Low, High);

    internal override string ToText() => ShownValue.ToString("R", CultureInfo.InvariantCulture);

    protected override bool TryParse(string text, out float value) =>
        float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value) && value >= Low && value <= High;
}

public sealed class SwitchSetting : GameSetting<bool>
{
    public SwitchSetting(string id, SettingsTab tab, string group, string name, bool defaultValue, string note)
        : base(id, tab, group, name, defaultValue, note) { }

    public override string DefaultLabel => Default ? "On" : "Off";
    public override string ShownLabel => ShownValue ? "On" : "Off";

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

    public override string DefaultLabel => Labels[Array.IndexOf(Values, Default)];
    public override string ShownLabel => Labels[Index];

    internal override string ToText() => ShownValue.ToString();

    protected override bool TryParse(string text, out T value) =>
        Enum.TryParse(text, out value) && Array.IndexOf(Values, value) >= 0;
}
