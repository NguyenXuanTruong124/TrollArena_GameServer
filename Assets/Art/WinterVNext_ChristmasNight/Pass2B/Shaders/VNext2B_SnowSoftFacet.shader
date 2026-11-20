// Winter VNext Pass 2B: COPY of MountainRebuild/Shaders/MR_VertexValueLit (original untouched).
// Adds _FacetSoften: up-facing flat-shaded normals are bent toward world up, so large snow planes show less
// triangle-to-triangle lighting contrast under low moonlight; plus _Variation, a faint low-frequency world-space albedo
// variation that breaks perfectly flat facets. Steep faces (rock, cliff) keep their original facet normals.
Shader "TrollArena/VNext/SnowSoftFacet"
{
 Properties
 {
 _BaseColor("Base Color", Color) = (0.5,0.5,0.5,1)
 _ValueScale("Vertex Value Scale", Range(0,4)) = 2
 _Smoothness("Smoothness", Range(0,1)) = 0.1
 _Specular("Specular Reflectance", Range(0,0.1)) = 0.03
 _FacetSoften("Facet Soften (up-facing)", Range(0,1)) = 0.35
 _Variation("World Albedo Variation", Range(0,0.2)) = 0.05
 [HideInInspector] _BaseMap("BaseMap", 2D) = "white" {}
 [HideInInspector] _Cutoff("Cutoff", Float) = 0.5
 }
 SubShader
 {
 Tags{"RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry"}
 Pass
 {
 Name "ForwardLit"
 Tags{"LightMode"="UniversalForwardOnly"}
 Cull Back ZWrite On
 HLSLPROGRAM
 #pragma vertex Vert
 #pragma fragment Frag
 #pragma target 3.5
 #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
 #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
 #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
 #pragma multi_compile_fragment _ _SHADOWS_SOFT
 #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
 #pragma multi_compile_fog
 #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
 #define _SPECULAR_SETUP 1
 #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
 CBUFFER_START(UnityPerMaterial)
 float4 _BaseColor, _BaseMap_ST;
 float _ValueScale, _Smoothness, _Specular, _Cutoff, _FacetSoften, _Variation;
 CBUFFER_END
 struct A{float4 positionOS:POSITION;float3 normalOS:NORMAL;float4 color:COLOR;};
 struct V{float4 positionCS:SV_POSITION;float3 positionWS:TEXCOORD0;float3 normalWS:TEXCOORD1;half fog:TEXCOORD2;half value:TEXCOORD3;};
 V Vert(A a){
 V o; VertexPositionInputs p = GetVertexPositionInputs(a.positionOS.xyz);
 o.positionCS = p.positionCS; o.positionWS = p.positionWS;
 o.normalWS = TransformObjectToWorldNormal(a.normalOS);
 o.fog = ComputeFogFactor(p.positionCS.z); o.value = a.color.r * _ValueScale; return o;
 }
 half4 Frag(V i):SV_Target{
 float3 n = normalize(i.normalWS);
 float up = saturate((n.y - 0.35) / 0.65);
 n = normalize(lerp(n, float3(0, 1, 0), _FacetSoften * up * up));
 float2 q = i.positionWS.xz * 0.11; float2 fq = frac(q); float2 iq = floor(q); fq = fq * fq * (3 - 2 * fq);
 float h00 = frac(sin(dot(iq, float2(127.1, 311.7))) * 43758.5453);
 float h10 = frac(sin(dot(iq + float2(1, 0), float2(127.1, 311.7))) * 43758.5453);
 float h01 = frac(sin(dot(iq + float2(0, 1), float2(127.1, 311.7))) * 43758.5453);
 float h11 = frac(sin(dot(iq + float2(1, 1), float2(127.1, 311.7))) * 43758.5453);
 float vn = lerp(lerp(h00, h10, fq.x), lerp(h01, h11, fq.x), fq.y);
 InputData input = (InputData)0;
 input.positionWS = i.positionWS; input.normalWS = n; input.viewDirectionWS = GetWorldSpaceNormalizeViewDir(i.positionWS);
 input.shadowCoord = TransformWorldToShadowCoord(i.positionWS);
 input.bakedGI = SampleSH(n); input.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.positionCS); input.shadowMask = half4(1,1,1,1);
 SurfaceData s = (SurfaceData)0;
 s.albedo = saturate(_BaseColor.rgb * i.value * (1 + _Variation * (vn * 2 - 1))); s.metallic = 0; s.specular = _Specular.xxx;
 s.smoothness = _Smoothness; s.normalTS = half3(0,0,1); s.occlusion = 1; s.alpha = 1;
 half4 c = UniversalFragmentPBR(input, s); c.rgb = MixFog(c.rgb, i.fog); return c;
 }
 ENDHLSL
 }
 UsePass "Universal Render Pipeline/Lit/ShadowCaster"
 UsePass "Universal Render Pipeline/Lit/DepthOnly"
 UsePass "Universal Render Pipeline/Lit/DepthNormals"
 }
 Fallback "Hidden/Universal Render Pipeline/FallbackError"
}
