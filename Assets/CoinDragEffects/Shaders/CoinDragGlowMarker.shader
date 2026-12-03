Shader "Coin/DragEffects/GlowMarker"
{
    Properties
    {
        _CoreColor ("Core Color", Color) = (1.0, 0.97, 0.95, 1.0)
        _MidColor ("Mid Ring Color", Color) = (1.0, 0.16, 0.14, 1.0)
        _GlowColor ("Outer Glow Color", Color) = (1.0, 0.10, 0.08, 0.75)
        _ContrastColor ("Contrast Separator Color", Color) = (0.14, 0.05, 0.05, 0.90)
        _CoreEmission ("Core HDR Emission", Range(0.5, 5.0)) = 2.0
        _MidEmission ("Mid HDR Emission", Range(0.5, 4.0)) = 1.5
        _CoreRadius ("Core Radius", Range(0.05, 0.6)) = 0.24
        _MidRadius ("Mid Radius", Range(0.1, 0.85)) = 0.48
        _HollowRing ("Hollow Ring Mode", Range(0.0, 1.0)) = 0.0
        _Alpha ("Master Alpha", Range(0.0, 1.0)) = 1.0
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Transparent"
            "Queue" = "Transparent+4"
        }

        Pass
        {
            Name "GlowMarker"
            Tags { "LightMode" = "UniversalForward" }

            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Off
            Offset -2, -2

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag

            #include "CoinDragCueCommon.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _CoreColor;
                float4 _MidColor;
                float4 _GlowColor;
                float4 _ContrastColor;
                float _CoreEmission;
                float _MidEmission;
                float _CoreRadius;
                float _MidRadius;
                float _HollowRing;
                float _Alpha;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv * 2.0 - 1.0;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float r = length(input.uv);
                float midMask = CueAaMask(r - _MidRadius, 0.0);
                float coreMask = CueAaMask(r - _CoreRadius, 0.012);
                float glowMask = CueGlowFalloff(r - _MidRadius, 1.0 - _MidRadius);

                // In dot mode (_HollowRing=0): white-hot center -> vivid red ring -> soft red glow.
                // In target-ring mode (_HollowRing=1): center pip -> crisp contrast gap -> vivid outer ring -> soft glow.
                float innerGapStart = _CoreRadius * 0.72;
                float innerGapEnd = _CoreRadius + (_MidRadius - _CoreRadius) * 0.38;
                float pipMask = CueAaMask(r - innerGapStart, 0.01);
                float ringBand = CueAaMask(r - _MidRadius, 0.0) * (1.0 - CueAaMask(r - innerGapEnd, 0.0));
                float contrastBand = CueAaMask(r - innerGapEnd, 0.0) * (1.0 - pipMask);

                float3 dotRgb = lerp(_MidColor.rgb * _MidEmission, _CoreColor.rgb * _CoreEmission, coreMask);
                float3 ringRgb = _MidColor.rgb * _MidEmission * ringBand +
                                 _ContrastColor.rgb * contrastBand +
                                 _CoreColor.rgb * _CoreEmission * pipMask;

                float3 coreAndMidRgb = lerp(dotRgb, ringRgb, _HollowRing);
                float coreAndMidAlpha = lerp(midMask, saturate(ringBand + pipMask + contrastBand * _ContrastColor.a), _HollowRing);

                float3 finalRgb = lerp(_GlowColor.rgb * (_MidEmission * 0.8), coreAndMidRgb, coreAndMidAlpha);
                float finalAlpha = max(coreAndMidAlpha, glowMask * _GlowColor.a) * _Alpha;

                if (finalAlpha <= 0.001)
                    discard;

                return half4(finalRgb, finalAlpha);
            }
            ENDHLSL
        }
    }
}
