Shader "Coin/Playground/Wired Frosted Glass"
{
    Properties
    {
        _Transmission ("Transmission Tint per Thickness", Vector) = (0.947, 0.994, 0.958, 0)
        _Scattering ("Frost Scatter Color", Color) = (0.57, 0.68, 0.65, 1)
        _Frost ("Frost Amount", Range(0, 1)) = 0.48
        _Roughness ("Reflection Roughness", Range(0.08, 0.9)) = 0.35
        _ReliefSheen ("Relief Highlight", Range(0, 1)) = 0
        _IOR ("Index of Refraction", Range(1, 1.8)) = 1.48
        _Distortion ("Screen Refraction", Range(0, 0.1)) = 0.034
        _Blur ("Blur Radius at One Diameter", Range(0, 0.05)) = 0.023
        [NoScaleOffset] _Peel ("Linear Pressed Glass Slopes (RG)", 2D) = "gray" {}
        _PeelTiling ("Pressed Glass Tiles per Diameter", Range(0.25, 12)) = 4
        _PeelStrength ("Pressed Glass Relief", Range(0, 0.6)) = 0.20
        _WireColor ("Embedded Steel", Color) = (0.20, 0.24, 0.22, 1)
        _WirePitch ("Wire Spacing / Diameter", Range(0.02, 0.25)) = 0.104
        _WireRadius ("Wire Radius / Diameter", Range(0.0005, 0.012)) = 0.0020
        _WireInset ("Wire Radius Limit / Coin Radius", Range(0.4, 0.99)) = 0.91
        _Center ("Glass Center (Mesh Coordinates)", Vector) = (0, 0, 0, 0)
        _FaceAxis ("Axis Across Thickness (Mesh Coordinates)", Vector) = (0, 0, 1, 0)
        _Diameter ("Glass Diameter (Mesh Units)", Float) = 1
        _Thickness ("Glass Thickness (Mesh Units)", Float) = 0.10
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" "Queue" = "Transparent" "DisableBatching" = "True" }

        Pass
        {
            Name "Glass"
            Tags { "LightMode" = "UniversalForwardOnly" }

            // The shader returns the composite with opaque scene color. Depth selects the nearest
            // surface across the body, edge and relief submeshes regardless of their draw order.
            Blend One Zero
            ZWrite On
            ZTest LEqual
            Cull Back

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            TEXTURE2D(_Peel);
            SAMPLER(sampler_Peel);

            CBUFFER_START(UnityPerMaterial)
                float4 _Transmission, _Scattering, _WireColor, _Center, _FaceAxis;
                float _Frost, _Roughness, _ReliefSheen, _IOR, _Distortion, _Blur;
                float _PeelTiling, _PeelStrength, _WirePitch, _WireRadius, _WireInset, _Diameter, _Thickness;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float3 positionOS : TEXCOORD2;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionOS = input.positionOS.xyz;
                output.positionWS = TransformObjectToWorld(output.positionOS);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                return output;
            }

            float2 PeelSlope(float2 uv)
            {
                // Center exactly on the neutral 8-bit texel to prevent tiling drift at distant mips.
                return SAMPLE_TEXTURE2D(_Peel, sampler_Peel, uv).rg * 2.0 - (256.0 / 255.0);
            }

            float3 PressedNormal(float3 position, float3 normal)
            {
                float3 weight = pow(abs(normal), 4.0);
                weight /= dot(weight, 1.0.xxx);
                float3 p = position * _PeelTiling;
                float3 slope = float3(0, PeelSlope(p.yz)) * weight.x;
                slope += float3(PeelSlope(p.xz), 0).xzy * weight.y;
                slope += float3(PeelSlope(p.xy), 0) * weight.z;
                slope -= normal * dot(slope, normal);
                return normalize(normal - slope * _PeelStrength);
            }

            float SceneEyeDepth(float2 uv)
            {
                float raw = SampleSceneDepth(uv);
                return unity_OrthoParams.w > 0.5 ? LinearDepthToEyeDepth(raw) : LinearEyeDepth(raw, _ZBufferParams);
            }

            float2 BehindGlass(float2 tapUV, float2 fallbackUV, float surfaceDepth)
            {
                return SceneEyeDepth(tapUV) > surfaceDepth ? tapUV : fallbackUV;
            }

            float3 FrostedBackground(float2 uv, float2 offset, float2 radius, float surfaceDepth)
            {
                float2 center = BehindGlass(uv + offset, uv, surfaceDepth);
                float2 x = float2(radius.x, 0);
                float2 y = float2(0, radius.y);
                float3 color = SampleSceneColor(center) * 4.0;
                color += SampleSceneColor(BehindGlass(center + x, center, surfaceDepth)) * 2.0;
                color += SampleSceneColor(BehindGlass(center - x, center, surfaceDepth)) * 2.0;
                color += SampleSceneColor(BehindGlass(center + y, center, surfaceDepth)) * 2.0;
                color += SampleSceneColor(BehindGlass(center - y, center, surfaceDepth)) * 2.0;
                color += SampleSceneColor(BehindGlass(center + x + y, center, surfaceDepth));
                color += SampleSceneColor(BehindGlass(center - x + y, center, surfaceDepth));
                color += SampleSceneColor(BehindGlass(center + x - y, center, surfaceDepth));
                color += SampleSceneColor(BehindGlass(center - x - y, center, surfaceDepth));
                return color * (1.0 / 16.0);
            }

            float2 EmbeddedWire(float3 position, float3 incoming, float3 axis, float diameter)
            {
                // Both faces and all material slots intersect the same bounded mid-plane.
                float approach = dot(incoming, axis);
                float distanceToWire = -dot(position, axis) * sign(approach) / max(abs(approach), 0.001);
                float3 hit = position + incoming * max(distanceToWire, 0.0);
                float3 reference = abs(axis.y) > 0.9 ? float3(0, 0, 1) : float3(0, 1, 0);
                float3 right = normalize(cross(reference, axis));
                float2 coordinates = float2(dot(hit, right), dot(hit, cross(axis, right)));
                float2 grid = float2(coordinates.x + coordinates.y, coordinates.y - coordinates.x) * 0.70710678;
                grid = grid * rcp(_WirePitch) + float2(0.21, 0.38);
                float2 lineDistance = abs(frac(grid + 0.5) - 0.5);
                float2 width = max(fwidth(grid) * 0.65, 0.001);
                float radius = _WireRadius / _WirePitch;
                float2 wire = 1.0 - smoothstep(radius - width, radius + width, lineDistance);
                float2 core = 1.0 - smoothstep(radius * 0.42 - width, radius * 0.42 + width, lineDistance);
                float hitRadius = length(coordinates);
                float rim = 0.5 * _WireInset;
                float inside = (1.0 - smoothstep(rim - 0.009, rim, hitRadius))
                    * smoothstep(0.0, 0.004, distanceToWire)
                    * smoothstep(0.02, 0.09, abs(approach));
                float softening = exp(-distanceToWire * diameter / max(_Thickness, 0.000001) * 0.35);
                return float2(max(wire.x, wire.y), max(core.x, core.y)) * inside * softening;
            }

            float DirectHighlight(float3 normal, float3 view, float3 lightDirection, float roughness, float f0)
            {
                float3 h = SafeNormalize(view + lightDirection);
                float nh = saturate(dot(normal, h));
                float nv = saturate(dot(normal, view));
                float nl = saturate(dot(normal, lightDirection));
                float alpha = roughness * roughness;
                float alpha2 = alpha * alpha;
                float d = nh * nh * (alpha2 - 1.0) + 1.0;
                float distribution = alpha2 / max(PI * d * d, 0.00001);
                float visibility = 0.5 / max(nl * lerp(nv, 1.0, alpha) + nv * lerp(nl, 1.0, alpha), 0.01);
                float grazing = 1.0 - saturate(dot(view, h));
                float fresnel = f0 + (1.0 - f0) * Pow4(grazing) * grazing;
                return min(distribution * visibility * fresnel * nl, 1.6);
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float diameter = max(_Diameter, 0.000001);
                float3 position = (input.positionOS - _Center.xyz) / diameter;
                float3 geomOS = TransformWorldToObjectNormal(normalize(input.normalWS));
                float3 smoothWS = normalize(input.normalWS);
                float3 normalWS = TransformObjectToWorldNormal(PressedNormal(position, geomOS));
                float3 viewWS = GetWorldSpaceNormalizeViewDir(input.positionWS);
                float3 rayWS = refract(-viewWS, smoothWS, rcp(_IOR));
                float3 wireRayWS = refract(-viewWS, normalize(lerp(smoothWS, normalWS, 0.38)), rcp(_IOR));
                float3 axis = normalize(_FaceAxis.xyz);
                float2 wire = EmbeddedWire(position, TransformWorldToObjectDir(wireRayWS), axis, diameter);

                float2 uv = GetNormalizedScreenSpaceUV(input.positionCS);
                float surfaceDepth = -TransformWorldToView(input.positionWS).z;
                float diameterWS = length(TransformObjectToWorldDir(float3(diameter, 0, 0), false));
                float depthGap = max(SceneEyeDepth(uv) - surfaceDepth, 0.0) / max(diameterWS, 0.0001);
                float2 screenScale = float2(_ScaledScreenParams.y / _ScaledScreenParams.x, 1);
                float projection = 0.5 * abs(UNITY_MATRIX_P._m11);
                float diameterUV = diameterWS * projection / (unity_OrthoParams.w > 0.5 ? 1.0 : max(surfaceDepth, 0.01));
                float scatterDistance = depthGap / (0.35 + depthGap);
                float2 bendVS = TransformWorldToViewDir(rayWS + viewWS, false).xy;
                float2 reliefVS = TransformWorldToViewDir(normalWS - smoothWS, false).xy;
                float2 delta = (bendVS + 1.8 * reliefVS) * _Distortion * diameterUV * screenScale;
                #if UNITY_UV_STARTS_AT_TOP
                    delta.y = -delta.y;
                #endif
                float2 radius = _Blur * _Frost * scatterDistance * diameterUV * screenScale;
                float3 transmitted = FrostedBackground(uv, delta, radius, surfaceDepth);

                float3 rayOS = TransformWorldToObjectDir(rayWS);
                float axisCosine = abs(dot(rayOS, axis));
                float radialTravel = 0.5 - length(position - axis * dot(position, axis));
                float edgePath = (max(radialTravel, 0.0) * 2.0 * diameter) / max(_Thickness, 0.000001);
                float path = clamp(lerp(edgePath, rcp(max(axisCosine, 0.15)), saturate(abs(dot(geomOS, axis)) * 2.5)),
                    0.45, 3.5);
                transmitted *= pow(saturate(_Transmission.rgb), path);
                float haze = _Frost * (0.17 + 0.45 * scatterDistance);
                Light light = GetMainLight();
                float nl = dot(normalWS, light.direction);
                float shade = 0.62 + 0.38 * saturate(nl);
                transmitted = lerp(transmitted, _Scattering.rgb * shade, haze);
                float3 embedded = _WireColor.rgb * (0.60 + 0.58 * shade) + 0.033 * wire.y;
                transmitted = lerp(transmitted, embedded, wire.x * (1.0 - haze * 0.72));

                float nv = saturate(dot(smoothWS, viewWS));
                float dielectric = (_IOR - 1.0) / (_IOR + 1.0);
                float f0 = dielectric * dielectric;
                float grazing = 1.0 - nv;
                float fresnel = f0 + (1.0 - f0) * Pow4(grazing) * grazing;
                float3 reflection = GlossyEnvironmentReflection(reflect(-viewWS, normalWS), input.positionWS, _Roughness, 1.0, uv);
                float3 highlight = light.color * DirectHighlight(normalWS, viewWS, light.direction, _Roughness, f0);
                float bevelSheen = _ReliefSheen * (0.28 + 0.72 * saturate(0.5 + 0.5 * nl)) * (1.0 - 0.8 * wire.x);
                float3 relief = _Scattering.rgb * bevelSheen;
                return half4(transmitted * (1.0 - fresnel) + reflection * fresnel + highlight + relief, 1);
            }
            ENDHLSL
        }
    }
}
