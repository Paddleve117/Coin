#ifndef COIN_DRAG_CUE_COMMON_INCLUDED
#define COIN_DRAG_CUE_COMMON_INCLUDED

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

float CueAaMask(float sdf, float extraSmooth)
{
    float aa = max(fwidth(sdf) * 1.15, 1e-4) + extraSmooth;
    return 1.0 - smoothstep(-aa, aa, sdf);
}

float CueGlowFalloff(float sdf, float glowWidth)
{
    float t = saturate(1.0 - max(sdf, 0.0) / max(glowWidth, 1e-4));
    return t * t * (3.0 - 2.0 * t);
}

float CuePeriodicDashSdf(float u, float v, float halfWidth, float dashLen, float gapLen, float chevronSkew)
{
    float period = max(dashLen + gapLen, 1e-4);
    float halfSpan = max(0.0, 0.5 * dashLen - halfWidth);

    // Offset u by abs(v) * chevronSkew to give dashes a subtle forward directional chevron slant.
    float skewedU = u - abs(v) * chevronSkew;
    float shifted = skewedU - 0.5 * dashLen;
    float nearest = shifted - period * round(shifted / period);

    float du = max(abs(nearest) - halfSpan, 0.0);
    float dv = abs(v);
    return length(float2(du, dv)) - halfWidth;
}

float CueIsoscelesTriangleSdf(float2 p, float2 q)
{
    p.x = abs(p.x);
    float2 a = p - q * clamp(dot(p, q) / dot(q, q), 0.0, 1.0);
    float2 b = p - q * float2(clamp(p.x / q.x, 0.0, 1.0), 1.0);
    float k = sign(q.y);
    float d = min(dot(a, a), dot(b, b));
    float s = max(k * (p.x * q.y - p.y * q.x), k * (p.y - q.y));
    return sqrt(d) * sign(s);
}

#endif
