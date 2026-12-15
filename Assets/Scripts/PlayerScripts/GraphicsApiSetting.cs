using System;
using System.Text;
using UnityEngine;
using UnityEngine.Rendering;
using Process = System.Diagnostics.Process;
using ProcessStartInfo = System.Diagnostics.ProcessStartInfo;

// Graphics API the game runs on (Windows players only). Saved, and applied by relaunching with the matching launch flag.
public static class GraphicsApiSetting
{
    public enum Api { DirectX12, DirectX11, Vulkan }

    private const string PrefKey = "FPS0.GraphicsApi";
    // Added to our own relaunch so it can never loop
    private const string RelaunchFlag = "-fps0-relaunched";

    // The API this run is using
    public static Api Running
    {
        get
        {
            switch (SystemInfo.graphicsDeviceType)
            {
                case GraphicsDeviceType.Direct3D11: return Api.DirectX11;
                case GraphicsDeviceType.Vulkan: return Api.Vulkan;
                default: return Api.DirectX12;
            }
        }
    }

    // The player's choice; DirectX 12 until they pick one
    public static Api Saved
    {
        get
        {
            int v = PlayerPrefs.GetInt(PrefKey, (int)Api.DirectX12);
            return Enum.IsDefined(typeof(Api), v) ? (Api)v : Api.DirectX12;
        }
        private set
        {
            PlayerPrefs.SetInt(PrefKey, (int)value);
            PlayerPrefs.Save();
        }
    }

    // Saved choice differs from the running API, so it applies after a restart
    public static bool NeedsRestart => Saved != Running;

    // Only a Windows player can relaunch itself
    public static bool CanRestart => Application.platform == RuntimePlatform.WindowsPlayer;

    // Saves the choice; restart = relaunch on it now
    public static void Choose(Api api, bool restart)
    {
        Saved = api;
        if (restart && CanRestart && NeedsRestart) Relaunch(api);
    }

    // A launch flag the player typed wins; otherwise relaunch once on the saved choice
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSplashScreen)]
    private static void CheckAtStartup()
    {
        if (!CanRestart) return;
        // Checked first: our own relaunch also carries a force flag
        if (HasArg(RelaunchFlag))
        {
            // Relaunched but the API still differs: the machine can't run it, so keep what works
            if (NeedsRestart) Saved = Running;
            return;
        }
        if (HasForceFlag()) return;
        if (NeedsRestart) Relaunch(Saved);
    }

    private static string Flag(Api api)
    {
        switch (api)
        {
            case Api.DirectX11: return "-force-d3d11";
            case Api.Vulkan: return "-force-vulkan";
            default: return "-force-d3d12";
        }
    }

    // Starts a new copy with the API flag and the original arguments, then quits this one
    private static void Relaunch(Api api)
    {
        try
        {
            var args = new StringBuilder(Flag(api)).Append(' ').Append(RelaunchFlag);
            var original = Environment.GetCommandLineArgs();
            for (int i = 1; i < original.Length; i++)
            {
                string a = original[i];
                if (IsForceFlag(a) || a == RelaunchFlag) continue;
                args.Append(' ').Append(a.IndexOf(' ') >= 0 ? "\"" + a + "\"" : a);
            }
            string exe = Process.GetCurrentProcess().MainModule.FileName;
            Process.Start(new ProcessStartInfo(exe, args.ToString()) { UseShellExecute = false });
            Application.Quit();
        }
        catch (Exception e) { Debug.LogException(e); }
    }

    private static bool HasForceFlag()
    {
        foreach (var a in Environment.GetCommandLineArgs()) if (IsForceFlag(a)) return true;
        return false;
    }

    private static bool HasArg(string flag)
    {
        foreach (var a in Environment.GetCommandLineArgs()) if (a == flag) return true;
        return false;
    }

    private static bool IsForceFlag(string a) => a.StartsWith("-force-d3d", StringComparison.OrdinalIgnoreCase)
        || a.StartsWith("-force-vulkan", StringComparison.OrdinalIgnoreCase)
        || a.StartsWith("-force-gl", StringComparison.OrdinalIgnoreCase);
}
