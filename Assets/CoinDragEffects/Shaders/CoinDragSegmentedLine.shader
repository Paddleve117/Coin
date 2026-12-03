Shader "Coin/DragEffects/SegmentedLine"
{
    Properties
    {
        _Color ("Dash Color", Color) = (1.0, 0.20, 0.18, 1.0)
        _GlowColor ("Glow Color", Color) = (1.0, 0.10, 0.08, 0.55)
        _TailColor ("Tail Dot Core Color", Color) = (1.0, 0.92, 0.90, 1.0)
        _Emission ("HDR Emission", Range(0.5, 4.0)) = 1.5
        _LineHalfWidth ("Dash Half Width (World)", Float) = 0.020
        _GlowWidth ("Glow Width (World)", Float) = 0.030
        _DashLength ("Dash Length (World)", Float) = 0.085
        _GapLength ("Gap Length (World)", Float) = 0.055
        _TailDotRadius ("Tail Dot Radius (World)", Float) = 0.044
        _LineLength ("Line Length (World)", Float) = 1.0
        _StartOffset ("Start Clear Offset (World)", Float) = 0.06
        _Alpha ("Master Alpha", Range(0.0, 1.0)) = 1.0
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Transparent"
            "Queue" = "Transparent+2"
        }

        Pass
        {
            Name "SegmentedLine"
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
                float4 _TailColor;
                float _Emission;
                float _LineHalfWidth;
                float _GlowWidth;
                float _DashLength;
                float _GapLength;
                float _TailDotRadius;
                float _LineLength;
                float _StartOffset;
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
                output.uv = input.uv;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float u = input.uv.x;
                float v = input.uv.y;

                // Stop dashes slightly before the tail dot so the end dot reads distinctly.
                float dashMaxU = max(_StartOffset, _LineLength - _TailDotRadius * 1.45);
                float dashSdf = CuePeriodicDashSdf(u - _StartOffset, v, _LineHalfWidth, _DashLength, _GapLength, 0.0);
                float spanClip = max(_StartOffset - u, u - dashMaxU);
                dashSdf = max(dashSdf, spanClip);

                float tailDist = length(float2(u - _LineLength, v));
                float tailSdf = tailDist - _TailDotRadius;
                float tailCoreMask = CueAaMask(tailDist - _TailDotRadius * 0.48, 0.005);

                float combinedSdf = min(dashSdf, tailSdf);
                float coreMask = CueAaMask(combinedSdf, 0.0);
                float glowMask = CueGlowFalloff(combinedSdf, _GlowWidth);

                float3 bodyRgb = lerp(_Color.rgb * _Emission, _TailColor.rgb * (_Emission * 1.15), tailCoreMask);
                float3 rgb = _GlowColor.rgb * (_Emission * 0.85) * glowMask * (1.0 - coreMask) + bodyRgb * coreMask;
                float alpha = max(coreMask * _Color.a, glowMask * _GlowColor.a) * _Alpha;

                if (alpha <= 0.001)
                    discard;

                return half4(rgb, alpha);
            }
            ENDHLSL
        }
    }
}
