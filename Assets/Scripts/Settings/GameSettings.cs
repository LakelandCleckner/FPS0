using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;

// Every player setting. Each tab's settings are in their own GameSettings file.
// The settings file loads the first time anything here is used.
public static partial class GameSettings
{
    private const int SaveDelayMilliseconds = 500;

    // By tab, then in the order they're written in code.
    public static IReadOnlyList<GameSetting> All { get; }

    // What went wrong when the file loaded; null if nothing did.
    public static string LoadProblem { get; private set; }

    public static bool SaveWaiting { get; private set; }

    // True while the settings screen is open: changes work right away, but only Apply keeps and saves them.
    public static bool HoldingChanges { get; private set; }
    public static IEnumerable<GameSetting> Unapplied => All.Where(s => s.IsStored && !s.IsApplied);

    // Saved values this version has no setting for. Written back so switching branches loses nothing.
    private static readonly List<SettingsFile.Entry> unknown = new List<SettingsFile.Entry>();
    private static int lastChange;

    // Runs after every setting above and in the other files exists.
    static GameSettings()
    {
        All = GameSetting.Registered.OrderBy(s => s.Tab).ToArray();
        foreach (var s in All) s.Begin();
        Load();
        Application.quitting += SaveNow;
#if UNITY_EDITOR
        UnityEditor.AssemblyReloadEvents.beforeAssemblyReload += SaveNow;
        UnityEditor.EditorApplication.quitting += SaveNow;
#endif
    }

    // Loads at startup on the main thread, before any scene can ask from somewhere else.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void LoadAtStartup() { }

    public static int ChangedCount
    {
        get
        {
            int n = 0;
            foreach (var s in All) if (s.IsStored && !s.IsDefault) n++;
            return n;
        }
    }

    public static void ResetTab(SettingsTab tab)
    {
        foreach (var s in All) if (s.Tab == tab) s.Reset();
    }

    public static void ResetAll()
    {
        foreach (var s in All) s.Reset();
    }

    public static void HoldChanges()
    {
        if (HoldingChanges) return;
        // Changes from before still save as usual
        SaveNow();
        foreach (var s in All) s.Keep();
        HoldingChanges = true;
    }

    public static void ApplyChanges()
    {
        if (!Unapplied.Any()) return;
        foreach (var s in All) s.Keep();
        SaveWaiting = true;
        SaveNow();
    }

    // Puts back every change that wasn't applied.
    public static void StopHoldingChanges()
    {
        if (!HoldingChanges) return;
        foreach (var s in All) s.PutBack();
        HoldingChanges = false;
    }

    // Saves half a second after the last change, so dragging a slider writes once.
    internal static async void SaveSoon()
    {
        if (HoldingChanges) return;
        SaveWaiting = true;
        int change = ++lastChange;
        await Task.Delay(SaveDelayMilliseconds);
        if (change == lastChange) SaveNow();
    }

    public static void SaveNow()
    {
        if (!SaveWaiting) return;
        var entries = new List<SettingsFile.Entry>();
        foreach (var s in All)
            if (s.IsStored && !s.IsDefault) entries.Add(new SettingsFile.Entry { id = s.Id, value = s.ToText() });
        entries.AddRange(unknown);
        // A failed write is logged there; the next change tries again.
        SettingsFile.Write(entries);
        SaveWaiting = false;
    }

    private static void Load()
    {
        var entries = SettingsFile.Read(out string problem);
        LoadProblem = problem;

        foreach (var e in entries)
        {
            var setting = Find(e.id);
            if (setting == null) unknown.Add(e);
            else if (!setting.TryLoad(e.value))
                LoadProblem = (LoadProblem == null ? "" : LoadProblem + "\n") + $"{setting.Name} had a value that isn't allowed ({e.value}), so it is back to its default.";
        }
        if (LoadProblem != null) Debug.LogWarning("[Settings] " + LoadProblem);
    }

    private static GameSetting Find(string id)
    {
        foreach (var s in All) if (s.Id == id) return s;
        return null;
    }
}
