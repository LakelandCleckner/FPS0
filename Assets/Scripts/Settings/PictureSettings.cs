using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// Puts brightness, contrast, color strength, the screen effects and the world color filter on the picture, over whatever the scene's own volume does. Menus aren't affected.
public static class PictureSettings
{
    // Above every volume in the scenes
    private const float Priority = 1000f;

    private static Volume volume;
    private static LiftGammaGain light;
    private static ColorAdjustments color;
    private static Bloom glow;
    private static Vignette corners;
    private static MotionBlur blur;
    private static ChannelMixer filter;
    // The game's own look, which 100% stands for
    private static float glowNormal, cornersNormal;

    private static GameSetting[] Settings => new GameSetting[] { GameSettings.Brightness, GameSettings.Contrast, GameSettings.ColorStrength,
        GameSettings.Glow, GameSettings.DarkCorners, GameSettings.MotionBlur,
        GameSettings.WorldFilter, GameSettings.WorldFilterStrength };

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Begin()
    {
        var profile = ScriptableObject.CreateInstance<VolumeProfile>();
        light = profile.Add<LiftGammaGain>();
        color = profile.Add<ColorAdjustments>();
        glow = profile.Add<Bloom>();
        corners = profile.Add<Vignette>();
        blur = profile.Add<MotionBlur>();
        filter = profile.Add<ChannelMixer>();
        ReadNormal();
        var holder = new GameObject("Picture Settings");
        Object.DontDestroyOnLoad(holder);
        volume = holder.AddComponent<Volume>();
        volume.isGlobal = true;
        volume.priority = Priority;
        volume.sharedProfile = profile;

        foreach (var s in Settings) s.Changed += Show;
        Show();
    }

    // Every scene uses the profile that is also set on the pipeline.
    private static void ReadNormal()
    {
        var look = UniversalRenderPipeline.asset != null ? UniversalRenderPipeline.asset.volumeProfile : null;
        if (look == null) return;
        if (look.TryGet(out Bloom bloom)) glowNormal = bloom.intensity.value;
        if (look.TryGet(out Vignette vignette)) cornersNormal = vignette.intensity.value;
    }

    private static void Show()
    {
        // Can be gone while play mode is stopping
        if (volume == null) return;
        light.gamma.Override(new Vector4(1f, 1f, 1f, GameSettings.Brightness.Value / 100f));
        color.contrast.Override(GameSettings.Contrast.Value);
        color.saturation.Override(GameSettings.ColorStrength.Value);
        Scale(glow.intensity, glowNormal, GameSettings.Glow);
        Scale(corners.intensity, cornersNormal, GameSettings.DarkCorners);
        blur.intensity.Override(GameSettings.MotionBlur.Value / 100f);
        WorldColorFilter.Show(filter);
        volume.enabled = Settings.Any(s => !s.IsDefault);
    }

    // Left to the scene at 100%.
    private static void Scale(FloatParameter shown, float normal, NumberSetting percent)
    {
        shown.Override(normal * percent.Value / 100f);
        shown.overrideState = !percent.IsDefault;
    }
}
