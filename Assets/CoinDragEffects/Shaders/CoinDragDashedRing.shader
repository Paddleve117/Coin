Shader "Coin/DragEffects/DashedRing"
{
    Properties
    {
        _Color ("Dash Color", Color) = (1.0, 0.22, 0.20, 0.98)
        _GlowColor ("Glow Color", Color) = (1.0, 0.12, 0.10, 0.50)
        _FillColor ("Inner Fill Color", Color) = (1.0, 0.16, 0.16, 0.10)
        _Emission ("HDR Emission", Range(0.5, 4.0)) = 1.45
        _RingRadiusNorm ("Normalized Ring Radius", Range(0.2, 0.95)) = 0.86
        _WorldRadius ("Current World Radius", Float) = 0.35
        _RingHalfThickness ("Ring Half Thickness (World)", Float) = 0.014
        _GlowWidth ("Glow Width (World)", Float) = 0.024
        _DashCount ("Dash Count", Float) = 24.0
        _DashDuty ("Dash Duty Ratio", Range(0.2, 0.85)) = 0.56
        _FillAlpha ("Inner Fill Alpha", Range(0.0, 1.0)) = 0.0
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
            Name "DashedRing"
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
                float4 _FillColor;
                float _Emission;
                float _RingRadiusNorm;
                float _WorldRadius;
                float _RingHalfThickness;
                float _GlowWidth;
                float _DashCount;
                float _DashDuty;
                float _FillAlpha;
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
                float safeRadius = max(_WorldRadius, 1e-4);
                float worldScale = safeRadius / max(_RingRadiusNorm, 1e-4);
                float rWorld = length(input.uv) * worldScale;

                float theta = atan2(input.uv.y, input.uv.x);
                if (theta < 0.0)
                    theta += TWO_PI;

                float circumference = TWO_PI * safeRadius;
                float dashCount = max(round(_DashCount), 4.0);
                float period = circumference / dashCount;
                float dashLen = period * clamp(_DashDuty, 0.15, 0.90);
                float gapLen = period - dashLen;

                float arcU = (theta / TWO_PI) * circumference;
                float radialV = rWorld - safeRadius;
                float dashSdf = CuePeriodicDashSdf(arcU, radialV, _RingHalfThickness, dashLen, gapLen, 0.0);

                float coreMask = CueAaMask(dashSdf, 0.0);
                float glowMask = CueGlowFalloff(dashSdf, _GlowWidth);

                float fillMask = CueAaMask(rWorld - safeRadius, 0.004) * _FillColor.a * _FillAlpha;

                float3 rgb = _GlowColor.rgb * (_Emission * 0.8) * glowMask +
                             _Color.rgb * _Emission * coreMask +
                             _FillColor.rgb * fillMask * (1.0 - coreMask);
                float alpha = max(max(coreMask * _Color.a, glowMask * _GlowColor.a), fillMask) * _Alpha;

                if (alpha <= 0.001)
                    discard;

                return half4(rgb, alpha);
            }
            ENDHLSL
        }
    }
}
