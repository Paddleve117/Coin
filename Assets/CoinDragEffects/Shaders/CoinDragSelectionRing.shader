Shader "Coin/DragEffects/SelectionRing"
{
    Properties
    {
        _Color ("Ring Core Color", Color) = (0.62, 0.88, 1.0, 0.96)
        _GlowColor ("Outer Glow Color", Color) = (0.28, 0.68, 1.0, 0.55)
        _Emission ("HDR Emission", Range(0.5, 4.0)) = 1.35
        _InnerRadius ("Normalized Inner Radius", Range(0.35, 0.96)) = 0.78
        _RingWidth ("Normalized Ring Width", Range(0.005, 0.15)) = 0.032
        _GlowWidth ("Normalized Glow Width", Range(0.01, 0.30)) = 0.14
        _InnerFillAlpha ("Inner Fill Alpha", Range(0.0, 0.30)) = 0.045
        _Alpha ("Master Alpha", Range(0.0, 1.0)) = 1.0
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Transparent"
            "Queue" = "Transparent"
        }

        Pass
        {
            Name "SelectionRing"
            Tags { "LightMode" = "UniversalForward" }

            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Off
            Offset -1, -1

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag

            #include "CoinDragCueCommon.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Color;
                float4 _GlowColor;
                float _Emission;
                float _InnerRadius;
                float _RingWidth;
                float _GlowWidth;
                float _InnerFillAlpha;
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
                float midRadius = _InnerRadius + 0.5 * _RingWidth;
                float ringSdf = abs(r - midRadius) - 0.5 * _RingWidth;

                float coreMask = CueAaMask(ringSdf, 0.0);
                float glowMask = CueGlowFalloff(ringSdf, _GlowWidth);

                // Subtle soft tint inside coin perimeter to anchor selection without obscuring coin relief.
                float innerMask = CueAaMask(r - _InnerRadius, 0.015) * _InnerFillAlpha;

                float3 rgb = _GlowColor.rgb * (_Emission * 0.85) * glowMask +
                             _Color.rgb * _Emission * coreMask;
                float alpha = max(coreMask * _Color.a, glowMask * _GlowColor.a);
                alpha = max(alpha, innerMask) * _Alpha;

                if (alpha <= 0.001)
                    discard;

                return half4(rgb, alpha);
            }
            ENDHLSL
        }
    }
}
