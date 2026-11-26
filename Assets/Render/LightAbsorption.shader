Shader "Hidden/Infinite/Light Absorption"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Name "Visibility Mask"
            Cull Off
            ZWrite Off
            ZTest Always
            Blend Zero OneMinusSrcAlpha, Zero One

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _MaskBounds;
                float4 _MaskOrigin;
                float4 _MaskCones;
                float4 _MaskShape;
                float _MaskFeather;
            CBUFFER_END

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 offset : TEXCOORD0;
            };

            Varyings Vert(uint vertex : SV_VertexID)
            {
                float2 corner = float2(vertex == 1 || vertex == 2 || vertex == 4,
                                       vertex == 2 || vertex == 4 || vertex == 5);
                float2 world = lerp(_MaskBounds.xy, _MaskBounds.zw, corner);
                Varyings output;
                output.positionCS = TransformWorldToHClip(float3(world, _MaskOrigin.z));
                output.offset = world - _MaskOrigin.xy;
                return output;
            }

            float ConeMargin(float2 offsetFromShip, float2 direction, float rangeMargin)
            {
                float along = dot(offsetFromShip, direction);
                float across = abs(dot(offsetFromShip, float2(-direction.y, direction.x)));
                return min(rangeMargin, along * _MaskShape.z - across * _MaskShape.w);
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float distanceFromShip = length(input.offset);
                float rangeMargin = _MaskShape.y - distanceFromShip;
                float cone = max(ConeMargin(input.offset, _MaskCones.xy, rangeMargin),
                                 ConeMargin(input.offset, _MaskCones.zw, rangeMargin));
                float margin = max(_MaskShape.x - distanceFromShip, cone);
                float feather = max(_MaskFeather * .5, .00001);
                half visible = smoothstep(-feather, feather, margin);
                return half4(0, 0, 0, _MaskOrigin.w * (1 - visible));
            }
            ENDHLSL
        }
    }
}
