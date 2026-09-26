Shader "Environment/IslandTerrainBase_LocalMasked"
{
 Properties
 {
 _SnowDriftScale("Snow Broad Tint Frequency",Range(0.005,0.1))=0.025
 _SnowTemperature("Snow Warm Cool Variation",Range(0,0.1))=0.025
 _SnowGroundInfluence("Subtle Underlying Ground Influence",Range(0,0.1))=0.012
 _RockSpecular("Rock Dielectric Reflectance",Range(0.01,0.08))=0.025
 _SnowSpecular("Snow Dielectric Reflectance",Range(0.01,0.08))=0.02
 _SnowAmount("Snow Coverage",Range(0,1))=0
 _SnowColor("Snow Off White",Color)=(0.86,0.85,0.81,1)
 _SnowSlopeStart("Snow Normal Y Start",Range(0,1))=0.5
 _SnowSlopeFull("Snow Normal Y Full",Range(0,1))=0.88
 _SnowBreakup("Snow Boundary Breakup",Range(0,0.5))=0.25
 _SnowNoiseScale("Snow Patch Frequency",Range(0.01,0.5))=0.12
 _SnowColorVariation("Snow Color Variation",Range(0,0.2))=0.055
 _SnowSmoothMin("Snow Smoothness Min",Range(0,1))=0.045
 _SnowSmoothMax("Snow Smoothness Max",Range(0,1))=0.13
 _SnowNormalStrength("Snow Micro Relief (meters)",Range(0,0.03))=0.006
 _RockStrength("Rock Detail Blend",Range(0,1))=0
 _RockNormalStrength("Rock Relief (meters, shading only)",Range(0,0.3))=0.12
 _RockDetailScale("Rock Detail Frequency (per meter)",Range(0.1,3))=0.85
 _RockContrast("Rock Color Breakup",Range(0,1))=0.45
 _BaseColor("Base Rock Color",Color)=(0.32,0.37,0.42,1)
 _TopColor("Upward Facing Rock Tint",Color)=(0.45,0.49,0.52,1)
 _VariationColor("Secondary Rock Tint",Color)=(0.39,0.40,0.43,1)
 _LargeScale("Large Noise Frequency (per meter)",Range(0.005,0.3))=0.065
 _FineScale("Secondary Noise Frequency",Range(0.1,2))=0.38
 _Variation("Large Color Variation",Range(0,1))=0.32
 _FineVariation("Secondary Color Variation",Range(0,0.2))=0.035
 _SmoothMin("Minimum Smoothness",Range(0,1))=0.08
 _SmoothMax("Maximum Smoothness",Range(0,1))=0.23
 _SlopeStart("Upward Tint Start",Range(0,1))=0.35
 _SlopeEnd("Upward Tint Full",Range(0,1))=0.9
 _HeightVariation("Height Variation",Range(0,0.3))=0.035
 _HeightRange("Height Range",Float)=40
 _Faceted("Faceted Shading",Range(0,1))=1
 [Normal] _BumpMap("Optional Triplanar Normal",2D)="bump"{}
 _BumpScale("Normal Intensity",Range(0,1))=0
 _NormalScale("Normal World Frequency",Float)=0.25
 // Local mask: outside this world-space rectangle (plus falloff margin) the
 // shader is forced back to snow=0, i.e. exactly the flat "rock" output —
 // set _BaseColor/_TopColor/_VariationColor to the original neutral color and
 // _Variation/_FineVariation/_HeightVariation to 0 so that fallback is a flat
 // color match to the un-masked material, leaving distant terrain (anything
 // this material is also used on far from the masked region) unaffected.
 _MaskCenter("Mask Center (world X,Z)",Vector)=(0,0,0,0)
 _MaskHalfExtent("Mask Half Extent (world X,Z)",Vector)=(60,40,0,0)
 _MaskFalloff("Mask Falloff Distance (m)",Float)=25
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
 float4 _BaseColor,_TopColor,_VariationColor,_BaseMap_ST;
 float _LargeScale,_FineScale,_Variation,_FineVariation,_SmoothMin,_SmoothMax;
 float _SlopeStart,_SlopeEnd,_HeightVariation,_HeightRange,_Faceted,_BumpScale,_NormalScale,_Cutoff;
 float _RockStrength,_RockNormalStrength,_RockDetailScale,_RockContrast;
 float4 _SnowColor;
 float _SnowAmount,_SnowSlopeStart,_SnowSlopeFull,_SnowBreakup,_SnowNoiseScale,_SnowColorVariation,_SnowSmoothMin,_SnowSmoothMax,_SnowNormalStrength;
 float _SnowDriftScale,_SnowTemperature,_SnowGroundInfluence;
 float _RockSpecular,_SnowSpecular;
 float4 _MaskCenter,_MaskHalfExtent;
 float _MaskFalloff;
 CBUFFER_END
 float Hash(float3 p){p=frac(p*0.1031);p+=dot(p,p.yzx+33.33);return frac((p.x+p.y)*p.z);}
 float Noise(float3 p){
 float3 i=floor(p),f=frac(p);f=f*f*(3-2*f);
 return lerp(lerp(lerp(Hash(i),Hash(i+float3(1,0,0)),f.x),lerp(Hash(i+float3(0,1,0)),Hash(i+float3(1,1,0)),f.x),f.y),
 lerp(lerp(Hash(i+float3(0,0,1)),Hash(i+float3(1,0,1)),f.x),lerp(Hash(i+float3(0,1,1)),Hash(i+1),f.x),f.y),f.z);
 }
 float RockField(float3 p){
 float3 q=float3(p.x+0.31*p.z,p.y*1.7+0.13*p.x,p.z-0.23*p.x);
 float a=Noise(q);
 float b=1-abs(2*Noise(q*2.07+float3(8.1,1.3,14.7))-1);
 return a*0.65+b*0.25+Noise(q*4.13+4.8)*0.10;
 }
 // Rectangular (box) SDF in world XZ so the masked region matches the
 // village footprint's aspect ratio rather than a circle; returns <=0 inside
 // the half-extent box, growing positive with distance outside it.
 float MaskDistance(float2 posXZ){
 float2 d=abs(posXZ-_MaskCenter.xy)-_MaskHalfExtent.xy;
 return length(max(d,0.0))+min(max(d.x,d.y),0.0);
 }
 struct A{float4 positionOS:POSITION;float3 normalOS:NORMAL;float4 color:COLOR;};
 struct V{float4 positionCS:SV_POSITION;float3 positionWS:TEXCOORD0;float3 normalWS:TEXCOORD1;half fog:TEXCOORD2;half4 vcolor:TEXCOORD3;};
 V Vert(A a){V o;VertexPositionInputs p=GetVertexPositionInputs(a.positionOS.xyz);o.positionCS=p.positionCS;o.positionWS=p.positionWS;o.normalWS=TransformObjectToWorldNormal(a.normalOS);o.fog=ComputeFogFactor(p.positionCS.z);o.vcolor=a.color;return o;}
 half4 Frag(V i):SV_Target{
 float3 n=normalize(i.normalWS);
 float3 fn=normalize(cross(ddy(i.positionWS),ddx(i.positionWS)));fn*=dot(fn,n)<0?-1:1;
 n=normalize(lerp(n,fn,_Faceted));
 float3 accumulationNormal=n;
 float snowBroad=Noise(i.positionWS*_SnowNoiseScale+float3(31.3,8.7,17.2));
 float snowSecondary=Noise(i.positionWS*_SnowNoiseScale*2.13+float3(6.1,21.7,3.4));
 float snowNoise=snowBroad*.8+snowSecondary*.2;
 float slopeBase=smoothstep(_SnowSlopeStart,_SnowSlopeFull,accumulationNormal.y);
 float boundaryWeight=4*slopeBase*(1-slopeBase);
 float slopeSignal=accumulationNormal.y+(snowNoise-.5)*2*_SnowBreakup*boundaryWeight;
 float snow=smoothstep(_SnowSlopeStart,max(_SnowSlopeStart+.001,_SnowSlopeFull),slopeSignal)*_SnowAmount;
 // Explicit steep-face rejection keeps vertical geology exposed.
 snow*=smoothstep(.15,.45,accumulationNormal.y);
 // Local mask gate: everything the snow variable drives (albedo, normal
 // perturbation, specular, smoothness) collapses to the flat "rock" output
 // outside the masked village footprint, leaving unrelated terrain (e.g. the
 // approach toward other regions this same H3 mesh spans) untouched.
 float localMask=1-smoothstep(0.0,max(0.001,_MaskFalloff),MaskDistance(i.positionWS.xz));
 snow*=localMask;
 float up=smoothstep(_SlopeStart,max(_SlopeStart+0.001,_SlopeEnd),n.y);
 float large=Noise(i.positionWS*_LargeScale+float3(13.7,2.9,6.1));
 float fine=Noise(i.positionWS*_FineScale+float3(3.2,17.1,8.7));
 float3 color=lerp(_BaseColor.rgb,_TopColor.rgb,up);
 color=lerp(color,_VariationColor.rgb,large*_Variation);
 color*=1+(large-0.5)*_Variation+(fine-0.5)*_FineVariation+saturate(i.positionWS.y/max(1,_HeightRange))*_HeightVariation;

 float3 rp=i.positionWS*_RockDetailScale;
 float relief=RockField(rp);
 float3 warp=float3(Noise(i.positionWS*.028+2),Noise(i.positionWS*.028+19),Noise(i.positionWS*.028+47));
 float macro=Noise(i.positionWS*_LargeScale+warp*1.8);
 float breakup=(macro-.5)*1.1+(relief-.5)*.55;
 color*=1+breakup*_RockContrast*_RockStrength;
 // Surface-gradient bump: world-space shading only, no displacement.
 float h=relief*_RockNormalStrength*_RockStrength;
 float3 dx=ddx(i.positionWS),dy=ddy(i.positionWS);
 float3 rx=cross(dy,n),ry=cross(n,dx);
 float det=dot(dx,rx);
 float3 grad=(ddx(h)*rx+ddy(h)*ry)*sign(det)/max(abs(det),0.000001);
 float fade=1-smoothstep(50,120,distance(GetCameraPositionWS(),i.positionWS));
 n=normalize(n-grad*fade);
 if(_BumpScale>0.001){
 float3 w=pow(abs(n),4);w/=max(dot(w,1),0.001);
 float3 nx=UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap,sampler_BumpMap,i.positionWS.zy*_NormalScale),_BumpScale);
 float3 ny=UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap,sampler_BumpMap,i.positionWS.xz*_NormalScale),_BumpScale);
 float3 nz=UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap,sampler_BumpMap,i.positionWS.xy*_NormalScale),_BumpScale);
 float3 perturb=float3(0,nx.y,nx.x)*w.x+float3(ny.x,0,ny.y)*w.y+float3(nz.x,nz.y,0)*w.z;
 n=normalize(n+perturb-n*dot(n,perturb));
 }
 float snowFine=Noise(i.positionWS*1.15+float3(15.2,2.3,37.1));
 float snowHeight=snowFine*_SnowNormalStrength;
 float3 srx=cross(dy,accumulationNormal),sry=cross(accumulationNormal,dx);
 float sdet=dot(dx,srx);
 float3 snowGrad=(ddx(snowHeight)*srx+ddy(snowHeight)*sry)*sign(sdet)/max(abs(sdet),.000001);
 float3 snowNormal=normalize(accumulationNormal-snowGrad*fade);
 n=normalize(lerp(n,snowNormal,snow));
 float3 snowAlbedo=_SnowColor.rgb*(1+(snowNoise-.5)*_SnowColorVariation+(snowFine-.5)*.012);
 float drift=Noise(i.positionWS*_SnowDriftScale+float3(7.3,29.1,11.7));
 snowAlbedo*=1+(drift-.5)*_SnowColorVariation;
 snowAlbedo+=(drift-.5)*_SnowTemperature*float3(0.45,0.05,-0.65);
 snowAlbedo=lerp(snowAlbedo,color,_SnowGroundInfluence*(.35+.65*drift));
 color=lerp(color,snowAlbedo,snow);
 // Waterline blend: crisp stylized ice-rim cutoff instead of a soft/muddy gradient — a tight smoothstep band around the midpoint of the painted alpha ramp.
 float waterlineMask=smoothstep(0.495,0.505,i.vcolor.a);
 color=lerp(color,i.vcolor.rgb,waterlineMask);
 InputData input=(InputData)0;
 input.positionWS=i.positionWS;input.normalWS=n;input.viewDirectionWS=GetWorldSpaceNormalizeViewDir(i.positionWS);
 input.shadowCoord=TransformWorldToShadowCoord(i.positionWS);
 input.bakedGI=SampleSH(n);input.vertexLighting=VertexLighting(i.positionWS,n);
 input.normalizedScreenSpaceUV=GetNormalizedScreenSpaceUV(i.positionCS);input.shadowMask=half4(1,1,1,1);
 SurfaceData s=(SurfaceData)0;
 s.albedo=saturate(color);s.metallic=0;s.specular=lerp(_RockSpecular,_SnowSpecular,snow).xxx;
 s.smoothness=lerp(_SmoothMin,_SmoothMax,saturate(large*0.65+fine*0.35));s.normalTS=half3(0,0,1);s.occlusion=1;s.alpha=1;
 s.smoothness=lerp(s.smoothness,lerp(_SnowSmoothMin,_SnowSmoothMax,drift*.7+snowFine*.3),snow);
 half4 c=UniversalFragmentPBR(input,s);c.rgb=MixFog(c.rgb,i.fog);return c;
 }
 ENDHLSL
 }
 UsePass "Universal Render Pipeline/Lit/ShadowCaster"
 UsePass "Universal Render Pipeline/Lit/DepthOnly"
 }
 Fallback "Hidden/Universal Render Pipeline/FallbackError"
}
