Shader "TrollArena/SkyFinal/AdditiveVertexGlow"
{
    Properties
    {
        _Tint ("Tint", Color) = (1,1,1,1)
        _Intensity ("Intensity", Range(0, 3)) = 1
        _ShimmerStrength ("Shimmer Strength", Range(0, 0.5)) = 0.1
        _ShimmerSpeed ("Shimmer Speed", Range(0, 3)) = 0.4
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "Queue" = "Transparent+100"
            "RenderPipeline" = "UniversalPipeline"
        }

        Pass
        {
            Name "SkyGlow"
            Blend SrcAlpha One
            ZWrite Off
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float4 color : COLOR;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float4 color : COLOR;
                float3 positionWS : TEXCOORD0;
            };

            CBUFFER_START(UnityPerMaterial)
                float4 _Tint;
                float _Intensity;
                float _ShimmerStrength;
                float _ShimmerSpeed;
            CBUFFER_END

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.color = input.color;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float phase = (input.positionWS.x + input.positionWS.z) * 0.021;
                float shimmer = 1.0 + sin(phase + _Time.y * _ShimmerSpeed) * _ShimmerStrength;
                half3 rgb = input.color.rgb * _Tint.rgb * (_Intensity * shimmer);
                return half4(rgb, input.color.a * _Tint.a);
            }
            ENDHLSL
        }
    }
}
