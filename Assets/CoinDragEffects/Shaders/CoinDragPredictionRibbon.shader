Shader "Coin/DragEffects/PredictionRibbon"
{
    Properties
    {
        _Color ("Line Color", Color) = (0.26, 0.76, 1.0, 1.0)
        _GlowColor ("Glow Color", Color) = (0.12, 0.54, 1.0, 0.55)
        _CoreColor ("Arrow Core Highlight", Color) = (0.78, 0.95, 1.0, 1.0)
        _Emission ("HDR Emission", Range(0.5, 4.0)) = 1.45
        _LineHalfWidth ("Dash Half Width (World)", Float) = 0.021
        _GlowWidth ("Glow Width (World)", Float) = 0.032
        _DashLength ("Dash Length (World)", Float) = 0.11
        _GapLength ("Gap Length (World)", Float) = 0.065
        _ChevronSkew ("Chevron Forward Skew", Range(0.0, 1.5)) = 0.48
        _ScrollSpeed ("Pulse Scroll Speed", Float) = 0.0
        _BodyLength ("Body Arc Length (World)", Float) = 1.0
        _Alpha ("Master Alpha", Range(0.0, 1.0)) = 1.0
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Transparent"
            "Queue" = "Transparent+1"
        }

        Pass
        {
            Name "PredictionRibbon"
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
                float4 _CoreColor;
                float _Emission;
                float _LineHalfWidth;
                float _GlowWidth;
                float _DashLength;
                float _GapLength;
                float _ChevronSkew;
                float _ScrollSpeed;
                float _BodyLength;
                float _Alpha;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv0 : TEXCOORD0;
                float2 uv1 : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv0 : TEXCOORD0;
                float2 uv1 : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv0 = input.uv0;
                output.uv1 = input.uv1;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                bool isArrowhead = input.uv1.x > 0.5;
                float sdf;
                float glowWidth;
                float coreAccent = 0.0;

                if (isArrowhead)
                {
                    // uv0 in [-1, 1] local arrowhead space: tip at y = +0.72, base at y = -0.68.
                    float2 p = float2(input.uv0.x, 0.72 - input.uv0.y);
                    float tri = CueIsoscelesTriangleSdf(p, float2(0.68, 1.38));

                    // Subtle recessed tail notch for a sleek directional arrowhead silhouette.
                    float2 notchP = float2(input.uv0.x, -0.44 - input.uv0.y);
                    float notch = CueIsoscelesTriangleSdf(notchP, float2(0.36, 0.32));
                    sdf = max(tri, -notch);
                    glowWidth = 0.24;
                    coreAccent = CueAaMask(sdf + 0.08, 0.02) * 0.45;
                }
                else
                {
                    float u = input.uv0.x;
                    float v = input.uv0.y;
                    float scroll = _Time.y * _ScrollSpeed;
                    float dashSdf = CuePeriodicDashSdf(u - scroll, v, _LineHalfWidth, _DashLength, _GapLength, _ChevronSkew);
                    float spanClip = max(-u, u - _BodyLength);
                    sdf = max(dashSdf, spanClip);
                    glowWidth = _GlowWidth;
                }

                float coreMask = CueAaMask(sdf, 0.0);
                float glowMask = CueGlowFalloff(sdf, glowWidth);

                float3 mainRgb = lerp(_Color.rgb, _CoreColor.rgb, coreAccent) * _Emission;
                float3 rgb = _GlowColor.rgb * (_Emission * 0.85) * glowMask * (1.0 - coreMask) + mainRgb * coreMask;
                float alpha = max(coreMask * _Color.a, glowMask * _GlowColor.a) * _Alpha;

                if (alpha <= 0.001)
                    discard;

                return half4(rgb, alpha);
            }
            ENDHLSL
        }
    }
}
