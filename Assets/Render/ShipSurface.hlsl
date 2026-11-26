#ifndef SHIP_SURFACE_INCLUDED
#define SHIP_SURFACE_INCLUDED

// Input is the existing recolored RGB. Alpha and all sprite geometry remain in the graph.
// A future pattern stage can feed this function's Base input.
void ShipSurface_float(float3 Base, float2 UV, float Time, float Mode, float4 EffectColor,
    float Intensity, float Speed, float PixelScale, float4 UVRect, UnityTexture2D EffectMask, float YOffset,
    out float3 Out)
{
    Out = Base;
    if (Mode < 0.5 || Intensity <= 0.0) return;
    float2 localUV = saturate((UV - UVRect.xy) / max(UVRect.zw, float2(0.00001, 0.00001)));
    float2 p = (floor(localUV * PixelScale) + 0.5) / PixelScale;
    float mask = SAMPLE_TEXTURE2D(EffectMask.tex, EffectMask.samplerstate, p).r;
    // Shift the effect only; keep the coverage mask and sprite silhouette in place.
    p.y += YOffset;
    float luminance = dot(Base, float3(0.2126, 0.7152, 0.0722));
    // Protect near-black outlines while allowing effects on the darker body panels.
    float coverage = mask * smoothstep(0.015, 0.12, luminance) * saturate(Intensity);
    float3 tint = saturate(EffectColor.rgb);
    float time = Time * max(0.0, Speed);
    if (Mode < 1.5) // Metallic: narrow, stepped reflection bands and a darker body response.
    {
        float sweep = frac(p.x * 1.4 + p.y * 0.6 - time * 0.12);
        float reflection = step(0.55, sweep) * 0.48 + step(0.80, sweep) * 0.52;
        float glint = step(0.93, sweep) * 0.22;
        float3 reflected = lerp(float3(0.9, 0.95, 1.0), tint, 0.5);
        Out = saturate(Base * (1.0 - coverage * 0.28) + (reflected * reflection + glint) * coverage);
    }
    else if (Mode < 2.5) // Satin: broad curved lobe with a small woven modulation.
    {
        float broad = saturate(1.0 - abs(p.x - 0.5 + sin(time * 0.45 + p.y * 2.0) * 0.12) * 1.9);
        broad *= broad;
        float weave = 0.9 + 0.1 * fmod(floor(p.x * 32.0) + floor(p.y * 32.0), 2.0);
        float3 softLight = Base * 0.45 + tint * 0.55 + float3(0.16, 0.16, 0.16);
        Out = saturate(Base * lerp(1.0, weave, coverage) + softLight * broad * coverage * 0.65);
    }
    else if (Mode < 3.5) // Pearlescent: quantized iridescent tint crossing the surface.
    {
        float phase = 0.5 + 0.5 * sin((p.x + p.y * 0.65) * 9.0 + time);
        float shade = floor(phase * 3.999) / 3.0;
        float3 pearl = lerp(tint, tint.brg, shade * 0.85);
        Out = saturate(lerp(Base, pearl, coverage * (0.14 + shade * 0.32))
            + pearl * coverage * 0.18 + shade * coverage * 0.12);
    }
    else if (Mode < 4.5) // Holographic: traveling light waves at fixed sprite-pixel positions.
    {
        float wave = frac(p.y * 6.0 + p.x * 0.35 - time * 0.5);
        float light = smoothstep(0.42, 0.66, wave) * (1.0 - smoothstep(0.91, 1.0, wave));
        float scan = 0.6 + 0.4 * step(0.5, frac(p.y * 32.0));
        float3 waveColor = lerp(tint, float3(1.0, 1.0, 1.0), 0.12);
        Out = saturate(Base * (1.0 - coverage * 0.04) + waveColor * light * scan * coverage * 1.15);
    }
    else if (Mode < 5.5) // Emissive: localized luminous seams, independent of post-processing.
    {
        float vertical = step(0.76, frac(p.x * 9.0)) * step(0.4, frac(p.y * 7.0));
        float horizontal = step(0.80, frac(p.y * 8.0)) * 0.65;
        float sourceMask = smoothstep(0.04, 0.28, luminance);
        float glow = saturate(vertical + horizontal) * sourceMask;
        float3 glowColor = lerp(tint, float3(1.0, 1.0, 1.0), 0.18);
        Out = saturate(Base + glowColor * glow * coverage * (1.3 + 0.12 * sin(time * 1.5)));
    }
    else // Carbon: small twill cells, no extra samples, preserves all recolored channels.
    {
        float2 cell = floor(p * PixelScale);
        float twill = fmod(floor(cell.x / 2.0) + floor(cell.y / 2.0), 2.0);
        float fiber = fmod(cell.x + cell.y, 2.0);
        float shade = 0.8 + twill * 0.15 + fiber * 0.05;
        Out = saturate(Base * lerp(1.0, shade, coverage)
            + lerp(Base, tint, 0.15) * twill * coverage * 0.16);
    }
}

void ShipSurface_half(half3 Base, half2 UV, half Time, half Mode, half4 EffectColor,
    half Intensity, half Speed, half PixelScale, half4 UVRect, UnityTexture2D EffectMask, half YOffset,
    out half3 Out)
{
    float3 result;
    ShipSurface_float(Base, UV, Time, Mode, EffectColor, Intensity, Speed, PixelScale, UVRect, EffectMask, YOffset, result);
    Out = (half3)result;
}
#endif
