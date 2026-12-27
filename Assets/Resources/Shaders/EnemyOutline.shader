// Draws enemies into a mask, then a line around the mask. Used by EnemyOutlineView.
Shader "Hidden/FPS0/EnemyOutline"
{
    Properties
    {
        _OutlineColor("Color", Color) = (1, 0, 0, 1)
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        Cull Off
        ZWrite Off

        Pass
        {
            Name "Mask"
            ZTest LEqual
            Offset -1, -1

            HLSLPROGRAM
            #pragma vertex MaskVertex
            #pragma fragment MaskFragment
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            float4 MaskVertex(float3 positionOS : POSITION) : SV_POSITION
            {
                return TransformObjectToHClip(positionOS);
            }

            half4 MaskFragment() : SV_Target { return 1; }
            ENDHLSL
        }

        Pass
        {
            Name "Line"
            ZTest Always
            Blend SrcAlpha OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment LineFragment
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

            half4 _OutlineColor;
            float4 _OutlineStep;

            half Mask(float2 uv)
            {
                return SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_LinearClamp, uv, 0).r;
            }

            half4 LineFragment(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv = input.texcoord;
                float2 s = _OutlineStep.xy;
                float2 d = s * 0.7071;
                half around = max(max(Mask(uv + float2(s.x, 0)), Mask(uv - float2(s.x, 0))), max(Mask(uv + float2(0, s.y)), Mask(uv - float2(0, s.y))));
                around = max(around, max(max(Mask(uv + d), Mask(uv - d)), max(Mask(uv + float2(d.x, -d.y)), Mask(uv + float2(-d.x, d.y)))));
                return half4(_OutlineColor.rgb, around * (1 - Mask(uv)));
            }
            ENDHLSL
        }
    }
}
