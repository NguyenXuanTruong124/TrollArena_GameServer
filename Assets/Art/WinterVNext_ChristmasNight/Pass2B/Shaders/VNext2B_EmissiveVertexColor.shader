// Winter VNext Pass 2B: emissive decorative bulbs / string lights. Unlit, vertex colour * _Intensity (HDR, feeds the
// existing Bloom), fog-aware. Bulbs do NOT illuminate geometry (no Light component); this keeps the light count flat.
Shader "TrollArena/VNext/EmissiveVertexColor"
{
 Properties { _Intensity("Intensity", Range(0,16)) = 3 }
 SubShader
 {
  Tags{"RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry"}
  Pass
  {
   Name "Unlit" Tags{"LightMode"="UniversalForwardOnly"}
   Cull Back ZWrite On
   HLSLPROGRAM
   #pragma vertex Vert
   #pragma fragment Frag
   #pragma multi_compile_fog
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
   CBUFFER_START(UnityPerMaterial) float _Intensity; CBUFFER_END
   struct A{float4 positionOS:POSITION;float4 color:COLOR;};
   struct V{float4 positionCS:SV_POSITION;half4 color:COLOR;half fog:TEXCOORD0;};
   V Vert(A a){ V o; o.positionCS = TransformObjectToHClip(a.positionOS.xyz); o.color = a.color; o.fog = ComputeFogFactor(o.positionCS.z); return o; }
   half4 Frag(V i):SV_Target{ half3 c = i.color.rgb * _Intensity; c = MixFog(c, i.fog); return half4(c, 1); }
   ENDHLSL
  }
  Pass
  {
   Name "DepthOnly" Tags{"LightMode"="DepthOnly"}
   ZWrite On ColorMask R
   HLSLPROGRAM
   #pragma vertex Vert
   #pragma fragment Frag
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
   CBUFFER_START(UnityPerMaterial) float _Intensity; CBUFFER_END
   float4 Vert(float4 p:POSITION):SV_POSITION{ return TransformObjectToHClip(p.xyz); }
   half Frag():SV_Target{ return 0; }
   ENDHLSL
  }
 }
}
