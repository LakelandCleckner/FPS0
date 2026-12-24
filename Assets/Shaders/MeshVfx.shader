Shader "FPS0/MeshVfx"
{
    Properties
    {
        _Mask1("Mask 1", 2D) = "white" {}
        _Mask1Remap("Mask 1 Remap (min, max)", Vector) = (0, 1, 0, 0)
        _Mask1Move("Mask 1 Scroll (xy), Half Turns (z)", Vector) = (0, 0, 0, 0)
        _Mask2("Mask 2", 2D) = "white" {}
        _Mask2Remap("Mask 2 Remap (min, max)", Vector) = (0, 1, 0, 0)
        _Mask2Move("Mask 2 Scroll (xy), Half Turns (z)", Vector) = (0, 0, 0, 0)
        _DissolveTex("Dissolve Texture", 2D) = "white" {}
        _DissolveMove("Dissolve Scroll (xy), Half Turns (z)", Vector) = (0, 0, 0, 0)
        [Toggle] _DissolveByTexture("Dissolve By Texture", Float) = 0
        _DissolveSmooth("Dissolve Smooth", Float) = 1
        _DissolveCurve("Dissolve Over Life (value, slope, value, slope)", Vector) = (0, 0, 0, 0)

        _ParticleColor("Particle Color", Vector) = (1, 1, 1, 1)
        _ParticleBoost("Particle Color Boost", Float) = 1
        _CustomColor("Custom Color", Vector) = (1, 1, 1, 1)
        [Toggle] _ConvertCustom("Custom Color Is Gamma", Float) = 0
        [Toggle] _CustomIsHigh("Custom Color Where Dense", Float) = 1
        [Toggle] _ColorByTexture("Color By Dissolve Texture", Float) = 0
        _ColorOffset("Color Offset", Float) = 0
        _ColorSmooth("Color Smooth", Float) = 1
        _AlphaBoost("Alpha Boost", Float) = 1
        _Fresnel("Fresnel (min, max, power, on)", Vector) = (0, 1, 5, 0)

        _WobbleTex("Wobble Texture", 2D) = "white" {}
        _WobbleMove("Wobble Scroll (xy), World UV (z)", Vector) = (0, 0, 0, 0)
        _WobbleStrength("Wobble Strength (m)", Float) = 0

        _Life("Copy Life (s)", Float) = 2
        _Rate("Copies Per Second", Float) = 6
        _Slots("Copies At Once", Float) = 12
        _Loop("Burst Interval (s)", Float) = 5
        _Speed("Speed", Float) = 1
        _Delay("Start Delay (s)", Float) = 0
        _FadePeak("Fade Peak (0 = no fade)", Range(0, 1)) = 0
        _SizeRange("Size (min, max)", Vector) = (1, 1, 0, 0)
        _SizeCurve("Size Over Life (value, slope, value, slope)", Vector) = (1, 0, 1, 0)
        _OffsetRange("UV Offset (min, max)", Vector) = (0, 0, 0, 0)
        _Spin("Spin (rad/s)", Float) = 0
        _SpinVary("Extra Random Spin (rad/s)", Float) = 0
        _Drift("Local Y Drift (m/s)", Float) = 0
        _Drag("Drift Drag", Float) = 0
        [Toggle] _OldestOnTop("Oldest On Top", Float) = 0
        [Enum(UnityEngine.Rendering.CullMode)] _Cull("Cull", Float) = 2
        [HideInInspector] _StartTime("Start Time", Float) = 0
        [HideInInspector] _Seed("Seed", Float) = 0
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }

        Pass
        {
            Name "MeshVfx"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
            ZWrite Off
            Cull [_Cull]

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"

            TEXTURE2D(_Mask1); SAMPLER(sampler_Mask1);
            TEXTURE2D(_Mask2); SAMPLER(sampler_Mask2);
            TEXTURE2D(_DissolveTex); SAMPLER(sampler_DissolveTex);
            TEXTURE2D(_WobbleTex); SAMPLER(sampler_WobbleTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _Mask1_ST;
                float4 _Mask2_ST;
                float4 _DissolveTex_ST;
                float4 _WobbleTex_ST;
                float4 _Mask1Remap;
                float4 _Mask1Move;
                float4 _Mask2Remap;
                float4 _Mask2Move;
                float4 _DissolveMove;
                float4 _DissolveCurve;
                float4 _ParticleColor;
                float4 _CustomColor;
                float4 _Fresnel;
                float4 _WobbleMove;
                float4 _SizeRange;
                float4 _SizeCurve;
                float4 _OffsetRange;
                float _DissolveByTexture;
                float _DissolveSmooth;
                float _ParticleBoost;
                float _ConvertCustom;
                float _CustomIsHigh;
                float _ColorByTexture;
                float _ColorOffset;
                float _ColorSmooth;
                float _AlphaBoost;
                float _WobbleStrength;
                float _Life;
                float _Rate;
                float _Slots;
                float _Loop;
                float _Speed;
                float _Delay;
                float _FadePeak;
                float _Spin;
                float _SpinVary;
                float _Drift;
                float _Drag;
                float _OldestOnTop;
                float _Cull;
                float _StartTime;
                float _Seed;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                float2 slot : TEXCOORD1;    // copy index, 1 for a burst copy
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float3 viewWS : TEXCOORD2;
                nointerpolation float3 copy : TEXCOORD3;    // dissolve, uv offset, alpha
            };

            // Every scroll speed in use repeats cleanly over this
            float ScrollTime() { return fmod(_Time.y, 20.0); }

            float Hash(float id, float seed)
            {
                return frac(sin(fmod(id, 1024.0) * 12.9898 + seed * 78.233 + _Seed * 37.719) * 43758.5453);
            }

            float Curve(float4 c, float t)
            {
                float t2 = t * t, t3 = t2 * t;
                return (2.0 * t3 - 3.0 * t2 + 1.0) * c.x + (t3 - 2.0 * t2 + t) * c.y
                     + (3.0 * t2 - 2.0 * t3) * c.z + (t3 - t2) * c.w;
            }

            // Smoothstep that also takes a falling edge
            float Step(float a, float b, float x)
            {
                float w = b - a;
                w = abs(w) < 1e-5 ? 1e-5 : w;
                float t = saturate((x - a) / w);
                return t * t * (3.0 - 2.0 * t);
            }

            float2 Scroll(float2 uv, float4 move, float offset)
            {
                float s, c;
                sincos(move.z * PI, s, c);
                uv -= 0.5;
                uv = float2(uv.x * c + uv.y * s, uv.y * c - uv.x * s) + 0.5;
                return uv + move.xy * ScrollTime() + offset;
            }

            Varyings vert(Attributes v)
            {
                Varyings o = (Varyings)0;

                float now = _Time.y - _StartTime;
                now = (now < 0.0 ? _Time.y : now) * _Speed - _Delay;

                // Slots are ranked by age, so the draw order never changes
                float age, id;
                bool alive;
                if (v.slot.y < 0.5)
                {
                    float rank = _OldestOnTop > 0.5 ? v.slot.x : _Slots - 1.0 - v.slot.x;
                    float total = now * _Rate;
                    id = floor(total) - rank;
                    age = (frac(total) + rank) / _Rate;
                    alive = id > 0.5;
                }
                else
                {
                    float loop = floor(now / _Loop);
                    id = loop * 8.0 + v.slot.x + 0.5;
                    age = now - loop * _Loop;
                    alive = true;
                }

                if (!alive || now < 0.0 || age >= _Life)
                {
                    o.positionCS = float4(2.0, 2.0, 2.0, 1.0);
                    return o;
                }

                float t = age / _Life;
                float size = lerp(_SizeRange.x, _SizeRange.y, Hash(id, 1.0)) * Curve(_SizeCurve, t);
                float s, c;
                sincos(Hash(id, 2.0) * TWO_PI + (_Spin + _SpinVary * Hash(id, 4.0)) * age, s, c);
                float3 p = v.positionOS.xyz * size;
                float3 n = v.normalOS;
                p = float3(c * p.x + s * p.z, p.y, c * p.z - s * p.x);
                n = float3(c * n.x + s * n.z, n.y, c * n.z - s * n.x);
                // Drag grows with speed squared, as in the particle system
                p.y += _Drag > 0.0 ? sign(_Drift) * log(1.0 + _Drag * abs(_Drift) * age) / _Drag : _Drift * age;

                float3 positionWS = TransformObjectToWorld(p);
                o.normalWS = TransformObjectToWorldNormal(n);

                float2 wobbleUV = (_WobbleMove.z > 0.5 ? positionWS.xy : v.uv) + _WobbleMove.xy * ScrollTime();
                float wobble = SAMPLE_TEXTURE2D_LOD(_WobbleTex, sampler_WobbleTex, TRANSFORM_TEX(wobbleUV, _WobbleTex), 0).r;
                positionWS += o.normalWS * (wobble * _WobbleStrength);

                float fade = _FadePeak <= 0.0 ? 1.0 : t < _FadePeak ? t / _FadePeak : (1.0 - t) / max(1e-4, 1.0 - _FadePeak);

                o.positionCS = TransformWorldToHClip(positionWS);
                o.viewWS = GetWorldSpaceViewDir(positionWS);
                o.uv = v.uv;
                o.copy = float3(Curve(_DissolveCurve, t), lerp(_OffsetRange.x, _OffsetRange.y, Hash(id, 3.0)), _ParticleColor.a * fade);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float dissolve = i.copy.x;

                float2 uv1 = TRANSFORM_TEX(Scroll(i.uv, _Mask1Move, i.copy.y), _Mask1);
                float2 uv2 = TRANSFORM_TEX(Scroll(i.uv, _Mask2Move, 0.0), _Mask2);
                float mask1 = lerp(_Mask1Remap.x, _Mask1Remap.y, SAMPLE_TEXTURE2D_LOD(_Mask1, sampler_Mask1, uv1, 0).r);
                float mask2 = lerp(_Mask2Remap.x, _Mask2Remap.y, SAMPLE_TEXTURE2D_LOD(_Mask2, sampler_Mask2, uv2, 0).r);
                float mask = saturate(mask1 * mask2);

                if (_Fresnel.w > 0.5)
                {
                    float rim = pow(1.0 - saturate(dot(normalize(i.normalWS), normalize(i.viewWS))), _Fresnel.z);
                    mask = saturate(mask + lerp(_Fresnel.x, _Fresnel.y, rim));
                }

                float2 uvD = TRANSFORM_TEX(Scroll(i.uv, _DissolveMove, i.copy.y), _DissolveTex);
                float tex = SAMPLE_TEXTURE2D(_DissolveTex, sampler_DissolveTex, uvD).r;
                float density = _DissolveByTexture > 0.5 ? tex : mask;
                float alpha = Step(dissolve, dissolve + dissolve * _DissolveSmooth, density) * mask;
                alpha = saturate(_AlphaBoost * i.copy.z * alpha);

                float edge = dissolve + dissolve * _ColorOffset;
                float k = Step(edge, edge + edge * _ColorSmooth, _ColorByTexture > 0.5 ? tex : mask);
                float3 particle = SRGBToLinear(_ParticleColor.rgb) * _ParticleBoost;
                float3 custom = _ConvertCustom > 0.5 ? SRGBToLinear(_CustomColor.rgb) : _CustomColor.rgb;
                float3 high = _CustomIsHigh > 0.5 ? custom : particle;
                float3 low = _CustomIsHigh > 0.5 ? particle : custom;
                return half4(lerp(low, high, k), alpha);
            }
            ENDHLSL
        }
    }
}
