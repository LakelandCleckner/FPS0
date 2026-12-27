using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

// Puts the monitor, window mode, resolution and refresh rate on the game window. Builds only: in the editor the window belongs to Unity.
public static class DisplaySettings
{
    public const string Automatic = "automatic";

    private const int SmallestWidth = 1024;
    private const int SmallestHeight = 720;
    // Share of the monitor an Automatic window takes
    private const float WindowShare = 0.75f;

    private static int lastShow;

    private static GameSetting[] Settings => new GameSetting[] { GameSettings.Monitor, GameSettings.WindowMode, GameSettings.Resolution, GameSettings.RefreshRate };

    // True while a change on the settings screen hasn't been applied.
    public static bool Waiting => Settings.Any(s => !s.IsApplied);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Begin()
    {
        if (Application.isEditor) return;
        foreach (var s in Settings) s.Changed += ShowUnlessHeld;
        // Launch options the player typed win until something is changed
        if (!HasLaunchOption()) Show();
    }

    // The settings screen shows a new display itself, on Apply.
    private static void ShowUnlessHeld()
    {
        if (!GameSettings.HoldingChanges) Show();
    }

    // Puts the applied values back, on screen too.
    public static void GoBack()
    {
        foreach (var s in Settings) s.PutBack();
        Show();
    }

    public static async void Show()
    {
        if (Application.isEditor) return;
        int show = ++lastShow;
        if (IsShown()) return;

        // Full screen changes the monitor's own resolution, so its real size is only known after leaving it
        if (Screen.fullScreenMode == FullScreenMode.ExclusiveFullScreen)
        {
            Screen.SetResolution(Screen.width, Screen.height, FullScreenMode.FullScreenWindow);
            for (int i = 0; i < 3; i++) await Awaitable.NextFrameAsync();
            if (show != lastShow) return;
        }

        var monitor = ChosenMonitor();
        if (!monitor.Equals(Screen.mainWindowDisplayInfo))
        {
            var corner = Screen.fullScreen ? Vector2Int.zero : new Vector2Int(Mathf.Max(0, (monitor.width - Screen.width) / 2), Mathf.Max(0, (monitor.height - Screen.height) / 2));
            var move = Screen.MoveMainWindowTo(monitor, corner);
            while (!move.isDone) await Awaitable.NextFrameAsync();
            if (show != lastShow) return;
        }

        var size = ChosenSize(monitor);
        if (GameSettings.WindowMode.Value == GameSettings.WindowKind.FullScreen)
            Screen.SetResolution(size.x, size.y, FullScreenMode.ExclusiveFullScreen, ChosenRate(size));
        else
            Screen.SetResolution(size.x, size.y, Mode);
    }

    private static FullScreenMode Mode
    {
        get
        {
            switch (GameSettings.WindowMode.Value)
            {
                case GameSettings.WindowKind.FullScreen: return FullScreenMode.ExclusiveFullScreen;
                case GameSettings.WindowKind.Window: return FullScreenMode.Windowed;
                default: return FullScreenMode.FullScreenWindow;
            }
        }
    }

    // Full screen always counts as not shown, because its refresh rate can't be told from here.
    private static bool IsShown()
    {
        if (Mode == FullScreenMode.ExclusiveFullScreen || Screen.fullScreenMode != Mode) return false;
        var monitor = ChosenMonitor();
        return monitor.Equals(Screen.mainWindowDisplayInfo) && ChosenSize(monitor) == new Vector2Int(Screen.width, Screen.height);
    }

    private static bool HasLaunchOption() => Environment.GetCommandLineArgs().Any(a =>
        a.StartsWith("-screen-", StringComparison.OrdinalIgnoreCase) || a.Equals("-monitor", StringComparison.OrdinalIgnoreCase)
        || a.Equals("-popupwindow", StringComparison.OrdinalIgnoreCase) || a.Equals("-window-mode", StringComparison.OrdinalIgnoreCase));

    // ------------------------------------------------------------------ monitors

    public static IEnumerable<string> Monitors() => Enumerable.Range(1, Mathf.Max(1, Connected().Count)).Select(n => n.ToString());

    public static bool IsMonitor(string text) => int.TryParse(text, out int n) && n > 0;

    public static string MonitorLabel(string text)
    {
        int at = int.Parse(text) - 1;
        var monitors = Connected();
        if (at < monitors.Count) return $"Monitor {text} ({monitors[at].width} x {monitors[at].height})";
        return at == 0 ? "Monitor 1" : $"Monitor {text} (not connected)";
    }

    private static List<DisplayInfo> Connected()
    {
        var monitors = new List<DisplayInfo>();
        Screen.GetDisplayLayout(monitors);
        return monitors;
    }

    // The first one while the chosen monitor isn't connected.
    private static DisplayInfo ChosenMonitor()
    {
        var monitors = Connected();
        if (monitors.Count == 0) return Screen.mainWindowDisplayInfo;
        int at = int.Parse(GameSettings.Monitor.Value) - 1;
        return monitors[at < monitors.Count ? at : 0];
    }

    // ------------------------------------------------------------------ resolutions

    public static IEnumerable<string> Resolutions() => new[] { Automatic }.Concat(Screen.resolutions
        .Where(r => r.width >= SmallestWidth && r.height >= SmallestHeight)
        .Select(r => new Vector2Int(r.width, r.height)).Distinct()
        .OrderBy(s => s.x).ThenBy(s => s.y).Select(s => $"{s.x}x{s.y}"));

    public static bool IsResolution(string text) => TryGetSize(text, out _);

    public static string ResolutionLabel(string text) => TryGetSize(text, out var size) ? $"{size.x} x {size.y}" : "Automatic";

    private static bool TryGetSize(string text, out Vector2Int size)
    {
        size = default;
        var parts = text.Split('x');
        if (parts.Length != 2 || !int.TryParse(parts[0], out int width) || !int.TryParse(parts[1], out int height)) return false;
        size = new Vector2Int(width, height);
        return width >= SmallestWidth && height >= SmallestHeight;
    }

    // Automatic if this monitor doesn't support the chosen one.
    private static Vector2Int ChosenSize(DisplayInfo monitor)
    {
        if (TryGetSize(GameSettings.Resolution.Value, out var size) && Screen.resolutions.Any(r => r.width == size.x && r.height == size.y)) return size;
        size = new Vector2Int(monitor.width, monitor.height);
        return Mode == FullScreenMode.Windowed ? Vector2Int.RoundToInt((Vector2)size * WindowShare) : size;
    }

    // ------------------------------------------------------------------ refresh rates

    // The ones the chosen resolution supports, or all of them for Automatic.
    public static IEnumerable<string> RefreshRates()
    {
        bool any = !TryGetSize(GameSettings.Resolution.ShownValue, out var size);
        return new[] { Automatic }.Concat(Screen.resolutions
            .Where(r => any || r.width == size.x && r.height == size.y)
            .Select(r => Hertz(r)).Distinct().OrderBy(n => n).Select(n => n.ToString()));
    }

    public static bool IsRefreshRate(string text) => int.TryParse(text, out int n) && n > 0;

    public static string RefreshRateLabel(string text) => text == Automatic ? "Highest" : text + " Hz";

    // Monitors report 59.94 beside 60; both are 60 here.
    private static int Hertz(Resolution r) => Mathf.RoundToInt((float)r.refreshRateRatio.value);

    // The highest if the resolution doesn't support the chosen one.
    private static RefreshRate ChosenRate(Vector2Int size)
    {
        var rates = Screen.resolutions.Where(r => r.width == size.x && r.height == size.y).OrderByDescending(r => r.refreshRateRatio.value).ToList();
        if (rates.Count == 0) return Screen.currentResolution.refreshRateRatio;
        int at = int.TryParse(GameSettings.RefreshRate.Value, out int wanted) ? rates.FindIndex(r => Hertz(r) == wanted) : 0;
        return rates[Mathf.Max(0, at)].refreshRateRatio;
    }
}
