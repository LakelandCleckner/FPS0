Shader "FPS0/BossWall"
{
    Properties
    {
        [HDR] _Color("Color", Color) = (1.6, 0.35, 0.2, 1)
        _Fill("Fill", Range(0, 1)) = 0.16
        _LineStrength("Line Strength", Range(0, 1)) = 0.35
        _LineSpacing("Line Spacing (m)", Float) = 1.5
        _LineSpeed("Line Speed (m per s)", Float) = 0.8
        _TopFade("Top Fade", Range(0.01, 1)) = 0.45
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }

        Pass
        {
            Name "Wall"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Back

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                half _Fill;
                half _LineStrength;
                float _LineSpacing;
                float _LineSpeed;
                half _TopFade;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float height : TEXCOORD1;
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                // 0 at the bottom of the cube, 1 at the top
                o.height = v.positionOS.y + 0.5;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float y = (i.positionWS.y - _Time.y * _LineSpeed) / max(_LineSpacing, 0.01);
                float d = abs(frac(y) - 0.5) * 2.0;
                half band = smoothstep(0.75, 1.0, d);
                half fade = saturate((1.0 - i.height) / _TopFade);
                half a = (_Fill + band * _LineStrength) * fade;
                return half4(_Color.rgb, saturate(a * _Color.a));
            }
            ENDHLSL
        }
    }
}
