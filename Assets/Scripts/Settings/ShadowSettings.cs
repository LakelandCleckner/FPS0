using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

// Puts the sun shadow and corner shading settings on the game.
public static class ShadowSettings
{
    private static UniversalRenderPipelineAsset pipeline;
    private static CornerShadingFeature corners;
    // The lights that cast a sun shadow when their scene loads
    private static readonly List<Light> suns = new List<Light>();

    private static GameSetting[] Settings => new GameSetting[] { GameSettings.SunShadows, GameSettings.ShadowSharpness, GameSettings.ShadowDistance,
        GameSettings.ShadowSteps, GameSettings.ShadowEdges, GameSettings.CornerShading, GameSettings.CornerShadingStrength };

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Begin()
    {
        pipeline = UniversalRenderPipeline.asset;
        if (pipeline == null) return;
        corners = CornerShadingFeature.Find(pipeline);
        KeepProjectValues();
        foreach (var s in Settings) s.Changed += Show;
        SceneManager.sceneLoaded += (scene, _) => FindSuns(scene);
        Show();
    }

    private static void KeepProjectValues()
    {
        int size = pipeline.mainLightShadowmapResolution, steps = pipeline.shadowCascadeCount;
        float distance = pipeline.shadowDistance;
        ProjectValues.PutBackAfterPlay(() =>
        {
            pipeline.mainLightShadowmapResolution = size;
            pipeline.shadowCascadeCount = steps;
            pipeline.shadowDistance = distance;
        });
    }

    private static void FindSuns(Scene scene)
    {
        suns.RemoveAll(s => s == null);
        foreach (var root in scene.GetRootGameObjects())
            foreach (var light in root.GetComponentsInChildren<Light>(true))
                if (light.type == LightType.Directional && light.shadows != LightShadows.None) suns.Add(light);
        ShowOnSuns();
    }

    private static void Show()
    {
        // Settings Lab can change settings after play has stopped
        if (!Application.isPlaying) return;
        pipeline.mainLightShadowmapResolution = 1024 << (int)GameSettings.ShadowSharpness.Value;
        pipeline.shadowDistance = GameSettings.ShadowDistance.Value;
        pipeline.shadowCascadeCount = 1 << (int)GameSettings.ShadowSteps.Value;
        ShowOnSuns();
        if (corners != null) corners.Show(GameSettings.CornerShading.Value, GameSettings.CornerShadingStrength.Value / 100f);
    }

    // Set on the light, not the pipeline: a build leaves out the shaders for a pipeline without shadows.
    private static void ShowOnSuns()
    {
        var edges = GameSettings.ShadowEdges.Value;
        foreach (var sun in suns)
        {
            if (sun == null) continue;
            sun.shadows = !GameSettings.SunShadows.Value ? LightShadows.None
                : edges == GameSettings.ShadowEdgeKind.Hard ? LightShadows.Hard : LightShadows.Soft;
            if (edges != GameSettings.ShadowEdgeKind.Hard) sun.GetUniversalAdditionalLightData().softShadowQuality = Softness(edges);
        }
    }

    private static SoftShadowQuality Softness(GameSettings.ShadowEdgeKind edges)
    {
        switch (edges)
        {
            case GameSettings.ShadowEdgeKind.High: return SoftShadowQuality.High;
            case GameSettings.ShadowEdgeKind.Medium: return SoftShadowQuality.Medium;
            default: return SoftShadowQuality.Low;
        }
    }
}
