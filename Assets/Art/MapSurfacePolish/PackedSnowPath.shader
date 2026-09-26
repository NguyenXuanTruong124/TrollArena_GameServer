Shader "Environment/PackedSnowPath"
{
 Properties
 {
 _SnowDriftScale("Snow Broad Tint Frequency",Range(0.005,0.1))=0.028
 _SnowTemperature("Snow Warm Cool Variation",Range(0,0.1))=0.03
 _SnowGroundInfluence("Subtle Underlying Ground Influence",Range(0,0.15))=0.04
 _RockSpecular("Rock Dielectric Reflectance",Range(0.01,0.08))=0.025
 _SnowSpecular("Snow Dielectric Reflectance",Range(0.01,0.08))=0.018
 _SnowAmount("Snow Coverage",Range(0,1))=1
 _SnowColor("Packed Snow",Color)=(0.84,0.835,0.82,1)
 _EdgeSnowColor("Edge Snow (matches ground)",Color)=(0.9,0.895,0.875,1)
 _PackSoftness("Edge Softness",Range(0.05,0.6))=0.38
 _TrackStrength("Packed Track Marks",Range(0,0.25))=0.08
 _SnowSlopeStart("Snow Normal Y Start",Range(0,1))=0.08
 _SnowSlopeFull("Snow Normal Y Full",Range(0,1))=0.45
 _SnowBreakup("Snow Boundary Breakup",Range(0,0.5))=0.08
 _SnowNoiseScale("Snow Patch Frequency",Range(0.01,0.5))=0.16
 _SnowColorVariation("Snow Color Variation",Range(0,0.25))=0.11
 _SnowSmoothMin("Snow Smoothness Min",Range(0,1))=0.03
 _SnowSmoothMax("Snow Smoothness Max",Range(0,1))=0.09
 _SnowNormalStrength("Snow Micro Relief (meters)",Range(0,0.03))=0.01
 _RockStrength("Rock Detail Blend",Range(0,1))=0
 _RockNormalStrength("Rock Relief (meters, shading only)",Range(0,0.3))=0.12
 _RockDetailScale("Rock Detail Frequency (per meter)",Range(0.1,3))=0.85
 _RockContrast("Rock Color Breakup",Range(0,1))=0.45
 _BaseColor("Base Rock Color",Color)=(0.42,0.44,0.44,1)
 _TopColor("Upward Facing Rock Tint",Color)=(0.62,0.63,0.62,1)
 _VariationColor("Secondary Rock Tint",Color)=(0.39,0.40,0.43,1)
 _LargeScale("Large Noise Frequency (per meter)",Range(0.005,0.3))=0.09
 _FineScale("Secondary Noise Frequency",Range(0.1,2))=0.55
 _Variation("Large Color Variation",Range(0,1))=0.28
 _FineVariation("Secondary Color Variation",Range(0,0.2))=0.05
 _SmoothMin("Minimum Smoothness",Range(0,1))=0.03
 _SmoothMax("Maximum Smoothness",Range(0,1))=0.09
 _SlopeStart("Upward Tint Start",Range(0,1))=0.35
 _SlopeEnd("Upward Tint Full",Range(0,1))=0.9
 _HeightVariation("Height Variation",Range(0,0.3))=0.02
 _HeightRange("Height Range",Float)=40
 _Faceted("Faceted Shading",Range(0,1))=0.015
 [Normal] _BumpMap("Optional Triplanar Normal",2D)="bump"{}
 _BumpScale("Normal Intensity",Range(0,1))=0
 _NormalScale("Normal World Frequency",Float)=0.25
 [HideInInspector] _BaseMap("BaseMap",2D)="white"{}
 [HideInInspector] _Cutoff("Cutoff",Float)=0.5
 [HideInInspector] _Cull("Cull",Float)=2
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
 #pragma multi_compile_fog
 #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
 #define _SPECULAR_SETUP 1
 #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
 #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/SurfaceInput.hlsl"
 CBUFFER_START(UnityPerMaterial)
 float4 _BaseColor,_TopColor,_VariationColor,_BaseMap_ST,_SnowColor,_EdgeSnowColor;
 float _LargeScale,_FineScale,_Variation,_FineVariation,_SmoothMin,_SmoothMax;
 float _SlopeStart,_SlopeEnd,_HeightVariation,_HeightRange,_Faceted,_BumpScale,_NormalScale,_Cutoff;
 float _RockStrength,_RockNormalStrength,_RockDetailScale,_RockContrast;
 float _SnowAmount,_SnowSlopeStart,_SnowSlopeFull,_SnowBreakup,_SnowNoiseScale,_SnowColorVariation,_SnowSmoothMin,_SnowSmoothMax,_SnowNormalStrength;
 float _SnowDriftScale,_SnowTemperature,_SnowGroundInfluence;
 float _RockSpecular,_SnowSpecular,_PackSoftness,_TrackStrength;
 CBUFFER_END
 float Hash(float3 p){p=frac(p*0.1031);p+=dot(p,p.yzx+33.33);return frac((p.x+p.y)*p.z);}
 float Noise(float3 p){
 float3 i=floor(p),f=frac(p);f=f*f*(3-2*f);
 return lerp(lerp(lerp(Hash(i),Hash(i+float3(1,0,0)),f.x),lerp(Hash(i+float3(0,1,0)),Hash(i+float3(1,1,0)),f.x),f.y),
 lerp(lerp(Hash(i+float3(0,0,1)),Hash(i+float3(1,0,1)),f.x),lerp(Hash(i+float3(0,1,1)),Hash(i+1),f.x),f.y),f.z);
 }
 struct A{float4 positionOS:POSITION;float3 normalOS:NORMAL;float2 uv:TEXCOORD0;float4 color:COLOR;};
 struct V{float4 positionCS:SV_POSITION;float3 positionWS:TEXCOORD0;float3 normalWS:TEXCOORD1;half fog:TEXCOORD2;float2 uv:TEXCOORD3;half4 vcolor:TEXCOORD4;};
 V Vert(A a){
 V o;VertexPositionInputs p=GetVertexPositionInputs(a.positionOS.xyz);
 o.positionCS=p.positionCS;o.positionWS=p.positionWS;
 o.normalWS=TransformObjectToWorldNormal(a.normalOS);
 o.fog=ComputeFogFactor(p.positionCS.z);o.uv=a.uv;o.vcolor=a.color;return o;
 }
 half4 Frag(V i):SV_Target{
 float3 n=normalize(i.normalWS);
 float3 fn=normalize(cross(ddy(i.positionWS),ddx(i.positionWS)));fn*=dot(fn,n)<0?-1:1;
 n=normalize(lerp(n,fn,_Faceted));
 float snowBroad=Noise(i.positionWS*_SnowNoiseScale+float3(31.3,8.7,17.2));
 float snowSecondary=Noise(i.positionWS*_SnowNoiseScale*2.13+float3(6.1,21.7,3.4));
 float snowNoise=snowBroad*.8+snowSecondary*.2;
 float across=saturate(abs(i.uv.y*2-1));
 float pack=1-smoothstep(1-_PackSoftness,1,across);
 float edgeWobble=(Noise(i.positionWS*0.55+float3(4.2,9.1,1.7))-0.5)*0.18;
 pack=saturate(pack+edgeWobble*(1-pack));
 float trackL=smoothstep(0.18,0.28,i.uv.y)*smoothstep(0.40,0.30,i.uv.y);
 float trackR=smoothstep(0.60,0.70,i.uv.y)*smoothstep(0.82,0.72,i.uv.y);
 float tracks=(trackL+trackR)*_TrackStrength*pack;
 float large=Noise(i.positionWS*_LargeScale+float3(13.7,2.9,6.1));
 float fine=Noise(i.positionWS*_FineScale+float3(3.2,17.1,8.7));
 float3 packedCol=_SnowColor.rgb*(1+(snowNoise-.5)*_SnowColorVariation);
 float3 edgeCol=_EdgeSnowColor.rgb*(1+(snowNoise-.5)*(_SnowColorVariation*0.55));
 float3 snowAlbedo=lerp(edgeCol,packedCol,pack);
 snowAlbedo*=1-tracks;
 float drift=Noise(i.positionWS*_SnowDriftScale+float3(7.3,29.1,11.7));
 snowAlbedo*=1+(drift-.5)*_SnowColorVariation;
 snowAlbedo+=(drift-.5)*_SnowTemperature*float3(0.45,0.05,-0.65);
 float3 ground=_BaseColor.rgb;
 snowAlbedo=lerp(snowAlbedo,ground,_SnowGroundInfluence*(.25+.75*drift)*(1-pack*0.5));
 // Waterline blend: crisp stylized ice-rim cutoff instead of a soft/muddy gradient — a tight smoothstep band around the midpoint of the painted alpha ramp.
 float waterlineMask=smoothstep(0.495,0.505,i.vcolor.a);
 snowAlbedo=lerp(snowAlbedo,i.vcolor.rgb,waterlineMask);
 float3 dx=ddx(i.positionWS),dy=ddy(i.positionWS);
 float snowFine=Noise(i.positionWS*1.35+float3(15.2,2.3,37.1));
 float snowHeight=(snowFine*_SnowNormalStrength)+(tracks*0.004);
 float fade=1-smoothstep(50,120,distance(GetCameraPositionWS(),i.positionWS));
 float3 srx=cross(dy,n),sry=cross(n,dx);
 float sdet=dot(dx,srx);
 float3 snowGrad=(ddx(snowHeight)*srx+ddy(snowHeight)*sry)*sign(sdet)/max(abs(sdet),.000001);
 n=normalize(n-snowGrad*fade);
 InputData input=(InputData)0;
 input.positionWS=i.positionWS;input.normalWS=n;input.viewDirectionWS=GetWorldSpaceNormalizeViewDir(i.positionWS);
 input.shadowCoord=TransformWorldToShadowCoord(i.positionWS);
 input.bakedGI=SampleSH(n);input.vertexLighting=VertexLighting(i.positionWS,n);
 input.normalizedScreenSpaceUV=GetNormalizedScreenSpaceUV(i.positionCS);input.shadowMask=half4(1,1,1,1);
 SurfaceData s=(SurfaceData)0;
 s.albedo=saturate(snowAlbedo);s.metallic=0;s.specular=_SnowSpecular.xxx;
 s.smoothness=lerp(_SnowSmoothMin,_SnowSmoothMax,drift*.7+snowFine*.3);
 s.smoothness=lerp(s.smoothness,s.smoothness*0.65,tracks*4);
 s.normalTS=half3(0,0,1);s.occlusion=1;s.alpha=1;
 half4 c=UniversalFragmentPBR(input,s);c.rgb=MixFog(c.rgb,i.fog);return c;
 }
 ENDHLSL
 }
 UsePass "Universal Render Pipeline/Lit/ShadowCaster"
 UsePass "Universal Render Pipeline/Lit/DepthOnly"
 }
 Fallback "Hidden/Universal Render Pipeline/FallbackError"
}
