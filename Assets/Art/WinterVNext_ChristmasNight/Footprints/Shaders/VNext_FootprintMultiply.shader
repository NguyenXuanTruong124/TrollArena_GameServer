// Winter VNext footprints: procedural reindeer hoof print, multiply blend (darkens the snow under any lighting),
// fades to "no effect" with fog. One material, one draw call for all prints (vertex colour alpha = fade).
Shader "TrollArena/VNext/FootprintMultiply"
{
    Properties
    {
        _Tint ("Print Tint (multiply)", Color) = (0.60, 0.66, 0.78, 1)
        _Strength ("Strength", Range(0, 1)) = 0.85
        _Rim ("Rim Brighten", Range(0, 1)) = 0.12
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent-20" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Pass
        {
            Name "Footprint"
            Tags { "LightMode" = "UniversalForward" }
            Blend DstColor Zero
            ZWrite Off
            Cull Off
            Offset -1, -1

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Tint;
                half _Strength;
                half _Rim;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; half4 color : COLOR; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; half4 color : COLOR; half fog : TEXCOORD1; };

            Varyings vert (Attributes i)
            {
                Varyings o;
                VertexPositionInputs p = GetVertexPositionInputs(i.positionOS.xyz);
                o.positionCS = p.positionCS;
                o.uv = i.uv;
                o.color = i.color;
                o.fog = ComputeFogFactor(p.positionCS.z);
                return o;
            }

            half Lobe (float2 uv, float2 c, float2 r, out half rim)
            {
                float d = length((uv - c) / r);
                rim = smoothstep(0.80, 0.95, d) * (1 - smoothstep(0.95, 1.15, d));
                return 1 - smoothstep(0.72, 1.0, d);
            }

            half4 frag (Varyings i) : SV_Target
            {
                half r1, r2;
                // two hoof lobes, slightly tapered toward the toe (uv.y = 1)
                float2 uv = i.uv;
                float taper = lerp(1.0, 0.82, saturate(uv.y));
                half m1 = Lobe(uv, float2(0.29, 0.47), float2(0.18 * taper, 0.40), r1);
                half m2 = Lobe(uv, float2(0.71, 0.47), float2(0.18 * taper, 0.40), r2);
                half m = max(m1, m2);
                half rim = max(r1, r2) * (1 - m);
                half a = saturate(i.color.a * _Strength);
                half3 c = lerp(half3(1, 1, 1), _Tint.rgb, m * a);
                c += rim * _Rim * a;                    // compressed-snow lip
                c = MixFogColor(c, half3(1, 1, 1), i.fog); // multiply by white = no effect in fog
                return half4(c, 1);
            }
            ENDHLSL
        }
    }
}
