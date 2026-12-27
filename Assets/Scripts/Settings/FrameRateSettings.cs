using Combat.UI;
using UnityEngine;

// Puts vertical sync and the frame rate limits on the game, with the menu limit while it is paused.
public static class FrameRateSettings
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Begin()
    {
        GameSettings.VerticalSync.Changed += Show;
        GameSettings.FrameRateLimit.Changed += Show;
        GameSettings.MenuFrameRateLimit.Changed += Show;
        GamePause.Changed += Show;
#if UNITY_EDITOR
        // Or the editor would keep the limit after play mode
        int before = Application.targetFrameRate;
        Application.quitting += () => Application.targetFrameRate = before;
#endif
        Show();
    }

    private static void Show()
    {
#if !UNITY_EDITOR
        // In the editor this would change the project's quality settings
        QualitySettings.vSyncCount = (int)GameSettings.VerticalSync.Value;
#endif
        float limit = GameSettings.FrameRateLimit.Value;
        if (GamePause.Paused)
        {
            float menus = GameSettings.MenuFrameRateLimit.Value;
            limit = limit > 0f ? Mathf.Min(limit, menus) : menus;
        }
        Application.targetFrameRate = limit > 0f ? Mathf.RoundToInt(limit) : -1;
    }
}
