using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// Puts brightness, contrast and color strength on the picture, over whatever the scene's own volume does. Menus aren't affected.
public static class PictureSettings
{
    // Above every volume in the scenes
    private const float Priority = 1000f;

    private static Volume volume;
    private static LiftGammaGain light;
    private static ColorAdjustments color;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Begin()
    {
        var profile = ScriptableObject.CreateInstance<VolumeProfile>();
        light = profile.Add<LiftGammaGain>();
        color = profile.Add<ColorAdjustments>();
        var holder = new GameObject("Picture Settings");
        Object.DontDestroyOnLoad(holder);
        volume = holder.AddComponent<Volume>();
        volume.isGlobal = true;
        volume.priority = Priority;
        volume.sharedProfile = profile;

        GameSettings.Brightness.Changed += Show;
        GameSettings.Contrast.Changed += Show;
        GameSettings.ColorStrength.Changed += Show;
        Show();
    }

    private static void Show()
    {
        // Can be gone while play mode is stopping
        if (volume == null) return;
        light.gamma.Override(new Vector4(1f, 1f, 1f, GameSettings.Brightness.Value / 100f));
        color.contrast.Override(GameSettings.Contrast.Value);
        color.saturation.Override(GameSettings.ColorStrength.Value);
        volume.enabled = !(GameSettings.Brightness.IsDefault && GameSettings.Contrast.IsDefault && GameSettings.ColorStrength.IsDefault);
    }
}
