using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

// Puts render scale, upscaling, edge smoothing and texture quality on the game.
public static class DetailSettings
{
    private static UniversalRenderPipelineAsset pipeline;

    private static GameSetting[] Settings => new GameSetting[] { GameSettings.RenderScale, GameSettings.Upscaling, GameSettings.UpscalingSharpness,
        GameSettings.EdgeSmoothing, GameSettings.TextureDetail, GameSettings.TextureSharpness };

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Begin()
    {
        pipeline = UniversalRenderPipeline.asset;
        if (pipeline == null) return;
        KeepProjectValues();
        foreach (var s in Settings) s.Changed += Show;
        SceneManager.sceneLoaded += (_, _) => ShowOnCameras();
        Show();
    }

    private static void KeepProjectValues()
    {
        float scale = pipeline.renderScale, sharpness = pipeline.fsrSharpness;
        var filter = pipeline.upscalingFilter;
        bool ownSharpness = pipeline.fsrOverrideSharpness;
        int samples = pipeline.msaaSampleCount, textureLimit = QualitySettings.globalTextureMipmapLimit;
        var angled = QualitySettings.anisotropicFiltering;
        ProjectValues.PutBackAfterPlay(() =>
        {
            pipeline.renderScale = scale;
            pipeline.upscalingFilter = filter;
            pipeline.fsrOverrideSharpness = ownSharpness;
            pipeline.fsrSharpness = sharpness;
            pipeline.msaaSampleCount = samples;
            QualitySettings.globalTextureMipmapLimit = textureLimit;
            QualitySettings.anisotropicFiltering = angled;
        });
    }

    private static void Show()
    {
        // Settings Lab can change settings after play has stopped
        if (!Application.isPlaying) return;
        pipeline.renderScale = GameSettings.RenderScale.Value / 100f;
        pipeline.upscalingFilter = Filter;
        pipeline.fsrOverrideSharpness = true;
        pipeline.fsrSharpness = GameSettings.UpscalingSharpness.Value / 100f;
        pipeline.msaaSampleCount = Samples;

        // Only when it changes, because every texture is loaded again
        int limit = GameSettings.TextureDetailLevel.Full - GameSettings.TextureDetail.Value;
        if (QualitySettings.globalTextureMipmapLimit != limit) QualitySettings.globalTextureMipmapLimit = limit;
        QualitySettings.anisotropicFiltering = Angled;
        ShowOnCameras();
    }

    // FXAA and SMAA are set on each camera. The weapon's camera follows the one it is stacked on.
    private static void ShowOnCameras()
    {
        if (!Application.isPlaying) return;
        foreach (var camera in Object.FindObjectsByType<Camera>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (camera.targetTexture != null || !camera.TryGetComponent(out UniversalAdditionalCameraData data) || data.renderType != CameraRenderType.Base) continue;
            data.antialiasing = CameraSmoothing;
            data.antialiasingQuality = GameSettings.EdgeSmoothing.Value == GameSettings.EdgeSmoothingKind.Medium ? AntialiasingQuality.Medium : AntialiasingQuality.High;
        }
    }

    private static AntialiasingMode CameraSmoothing
    {
        get
        {
            switch (GameSettings.EdgeSmoothing.Value)
            {
                case GameSettings.EdgeSmoothingKind.Fast: return AntialiasingMode.FastApproximateAntialiasing;
                case GameSettings.EdgeSmoothingKind.Medium:
                case GameSettings.EdgeSmoothingKind.High: return AntialiasingMode.SubpixelMorphologicalAntiAliasing;
                default: return AntialiasingMode.None;
            }
        }
    }

    // For MSAA; 1 is none.
    private static int Samples
    {
        get
        {
            switch (GameSettings.EdgeSmoothing.Value)
            {
                case GameSettings.EdgeSmoothingKind.TwoSamples: return 2;
                case GameSettings.EdgeSmoothingKind.FourSamples: return 4;
                case GameSettings.EdgeSmoothingKind.EightSamples: return 8;
                default: return 1;
            }
        }
    }

    private static UpscalingFilterSelection Filter
    {
        get
        {
            switch (GameSettings.Upscaling.Value)
            {
                case GameSettings.UpscalingKind.Smooth: return UpscalingFilterSelection.Linear;
                case GameSettings.UpscalingKind.SharpPixels: return UpscalingFilterSelection.Point;
                case GameSettings.UpscalingKind.SuperResolution: return UpscalingFilterSelection.FSR;
                default: return UpscalingFilterSelection.Auto;
            }
        }
    }

    private static AnisotropicFiltering Angled
    {
        get
        {
            switch (GameSettings.TextureSharpness.Value)
            {
                case GameSettings.AngledTextures.Off: return AnisotropicFiltering.Disable;
                case GameSettings.AngledTextures.On: return AnisotropicFiltering.Enable;
                default: return AnisotropicFiltering.ForceEnable;
            }
        }
    }
}
