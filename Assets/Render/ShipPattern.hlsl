#ifndef SHIP_PATTERN_INCLUDED
#define SHIP_PATTERN_INCLUDED
// Local sprite coordinates naturally rotate with each gun, independently of its transform scale.
void ShipPattern_float(float3 Base, float2 UV, float4 UVRect, float4 SpriteSize,
    UnityTexture2D PatternTex, float4 PatternColor, float4 PatternTransform, float Enabled, out float3 Out)
{
    Out = Base;
    if (Enabled < 0.5) return;
    float2 local = saturate((UV - UVRect.xy) / max(UVRect.zw, float2(0.00001,0.00001)));
    float2 pixel = floor(local * max(SpriteSize.xy, 1.0)) + 0.5;
    float2 tileUV = frac((pixel + PatternTransform.xy) / (max(PatternTex.texelSize.zw, 1.0) * max(PatternTransform.z, 0.05)));
    float mask = SAMPLE_TEXTURE2D(PatternTex.tex, PatternTex.samplerstate, tileUV).r;
    float preserveOutline = smoothstep(0.015, 0.08, dot(Base, float3(0.2126,0.7152,0.0722)));
    Out = lerp(Base, saturate(PatternColor.rgb), saturate(mask * PatternTransform.w * preserveOutline));
}
void ShipPattern_half(half3 Base, half2 UV, half4 UVRect, half4 SpriteSize,
    UnityTexture2D PatternTex, half4 PatternColor, half4 PatternTransform, half Enabled, out half3 Out)
{
    float3 result;
    ShipPattern_float(Base, UV, UVRect, SpriteSize, PatternTex, PatternColor, PatternTransform, Enabled, result);
    Out = (half3)result;
}
#endif
