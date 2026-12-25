using System;
using System.Reflection;
using UnityEngine;
using UnityEngine.Rendering.Universal;

// Changes Unity's ambient occlusion while playing. Its values are private, so they are reached by name.
// Off only works in a build because the pipeline also lists PC_Renderer_NoCornerShading, which makes Unity keep the shaders without it.
public sealed class CornerShadingFeature
{
    // Unity's names for its blur choices, best first
    private const int BilateralBlur = 0, SimpleBlur = 2;

    private readonly ScreenSpaceAmbientOcclusion feature;
    private readonly object values;
    private readonly FieldInfo strength, halfSize, blur;

    private CornerShadingFeature(ScreenSpaceAmbientOcclusion feature, object values)
    {
        this.feature = feature;
        this.values = values;
        strength = Field("Intensity");
        halfSize = Field("Downsample");
        blur = Field("BlurQuality");
    }

    // Null if the pipeline has none, or if a Unity update renamed something.
    public static CornerShadingFeature Find(UniversalRenderPipelineAsset pipeline)
    {
        foreach (var renderer in pipeline.rendererDataList)
        {
            if (renderer == null) continue;
            foreach (var f in renderer.rendererFeatures)
            {
                if (!(f is ScreenSpaceAmbientOcclusion feature)) continue;
                var values = typeof(ScreenSpaceAmbientOcclusion).GetField("m_Settings", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(feature);
                var found = values != null ? new CornerShadingFeature(feature, values) : null;
                if (found != null && found.strength != null && found.halfSize != null && found.blur != null)
                {
                    found.KeepProjectValues();
                    return found;
                }
                Debug.LogWarning("[Settings] Corner shading can't be changed: Unity's ambient occlusion has different fields than expected.");
                return null;
            }
        }
        return null;
    }

    // Only half size and the blur change, because a build has the shaders for the project's own sample count alone.
    public void Show(GameSettings.CornerShadingLevel level, float amount)
    {
        feature.SetActive(level != GameSettings.CornerShadingLevel.Off);
        strength.SetValue(values, amount);
        halfSize.SetValue(values, level != GameSettings.CornerShadingLevel.High);
        SetBlur(level == GameSettings.CornerShadingLevel.Low ? SimpleBlur : BilateralBlur);
    }

    private void KeepProjectValues()
    {
        bool on = feature.isActive;
        object wasStrength = strength.GetValue(values), wasHalfSize = halfSize.GetValue(values), wasBlur = blur.GetValue(values);
        ProjectValues.PutBackAfterPlay(() =>
        {
            feature.SetActive(on);
            strength.SetValue(values, wasStrength);
            halfSize.SetValue(values, wasHalfSize);
            blur.SetValue(values, wasBlur);
        });
    }

    private void SetBlur(int quality) => blur.SetValue(values, Enum.ToObject(blur.FieldType, quality));

    private FieldInfo Field(string name) => values.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
}
