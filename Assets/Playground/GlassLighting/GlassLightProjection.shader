Shader "Coin/Playground/Glass Light Projection"
{
    Properties
    {
        [NoScaleOffset] _Transport ("Light loss (R) and concentration (G)", 2D) = "black" {}
        _Loss ("Transmitted shadow tint and strength", Vector) = (0.46, 0.32, 0.40, 0)
        _Gain ("Refracted light tint and strength", Vector) = (0.74, 1.27, 0.86, 0)
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent-20" "RenderType" = "Transparent" }
        Pass
        {
            Name "ProjectedGlassLight"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Cull Back
            ZWrite Off
            ZTest LEqual
            Blend DstColor Zero
            ColorMask RGB

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_Transport);
            SAMPLER(sampler_Transport);
            CBUFFER_START(UnityPerMaterial)
                float4x4 _WorldToReceiver;
                float4 _Footprint;
                float4 _LightPosition;
                float4 _LightForward;
                float4 _LightCone; // outer cosine, inner cosine, range, spot toggle
                half4 _Loss;
                half4 _Gain;
            CBUFFER_END

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
            };

            Varyings Vert(float3 positionOS : POSITION)
            {
                Varyings output;
                output.positionWS = TransformObjectToWorld(positionOS);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float2 receiver = mul(_WorldToReceiver, float4(input.positionWS, 1)).xz;
                clip(0.5 - max(abs(receiver.x), abs(receiver.y)));

                float3 fromLight = input.positionWS - _LightPosition.xyz;
                float distanceToLight = length(fromLight);
                float spot = smoothstep(_LightCone.x, max(_LightCone.x + 0.0001, _LightCone.y),
                    dot(fromLight / max(distanceToLight, 0.0001), _LightForward.xyz));
                float illumination = lerp(1, spot, _LightCone.w) *
                    (1 - smoothstep(_LightCone.z * 0.8, _LightCone.z, distanceToLight));
                float2 uv = (input.positionWS.xz - _Footprint.xy) / _Footprint.zw;
                half2 transport = SAMPLE_TEXTURE2D(_Transport, sampler_Transport, uv).rg;
                return half4(1.0h.xxx + (transport.g * _Gain.rgb - transport.r * _Loss.rgb) * illumination, 1);
            }
            ENDHLSL
        }
    }
}
