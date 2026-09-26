Shader "Environment/IceLake"
{
Properties{
_BaseColor("Deep Ice Color",Color)=(.045,.19,.24,1)
_CloudColor("Clouded Ice Color",Color)=(.12,.32,.38,1)
_FrostColor("Shore Frost Color",Color)=(.36,.55,.58,1)
_NoiseScale("Cloud Frequency (per meter)",Float)=.065
_CloudStrength("Cloud Variation",Range(0,1))=.55
_ShoreWidth("Shore Frost Width (meters)",Float)=2.8
_DepthDistance("Interior Depth Distance (meters)",Float)=16
_SmoothMin("Smoothness Minimum",Range(0,1))=.35
_SmoothMax("Smoothness Maximum",Range(0,1))=.53
_CrackScale("Crack Cell Frequency",Float)=.085
_CrackStrength("Sparse Cracks Strength",Range(0,1))=.16
_CrackWidth("Crack Half Width (cell units)",Float)=.004
[HideInInspector]_BaseMap("BaseMap",2D)="white"{}
[HideInInspector]_Cutoff("Cutoff",Float)=.5
[HideInInspector]_Cull("Cull",Float)=2
_Shore0("Shore Point 0 (world XZ)",Vector)=(13.7,38,0,0)
_Shore1("Shore Point 1 (world XZ)",Vector)=(-1.3,42,0,0)
_Shore2("Shore Point 2 (world XZ)",Vector)=(-11.3,52,0,0)
_Shore3("Shore Point 3 (world XZ)",Vector)=(-14.3,64,0,0)
_Shore4("Shore Point 4 (world XZ)",Vector)=(-10.3,79,0,0)
_Shore5("Shore Point 5 (world XZ)",Vector)=(3.7,88,0,0)
_Shore6("Shore Point 6 (world XZ)",Vector)=(16.7,90,0,0)
_Shore7("Shore Point 7 (world XZ)",Vector)=(32.7,85,0,0)
_Shore8("Shore Point 8 (world XZ)",Vector)=(41.7,74,0,0)
_Shore9("Shore Point 9 (world XZ)",Vector)=(37.7,62,0,0)
_Shore10("Shore Point 10 (world XZ)",Vector)=(33.7,49,0,0)
_Shore11("Shore Point 11 (world XZ)",Vector)=(23.7,41,0,0)
}
SubShader{
Tags{"RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry"}
Pass{
Name "ForwardLit"
Tags{"LightMode"="UniversalForwardOnly"}
Cull Back ZWrite On
HLSLPROGRAM
#pragma target 3.5
#pragma vertex Vert
#pragma fragment Frag
#pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
#pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
#pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
#pragma multi_compile_fragment _ _SHADOWS_SOFT
#pragma multi_compile_fog
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
CBUFFER_START(UnityPerMaterial)
float4 _BaseColor,_CloudColor,_FrostColor,_BaseMap_ST;
float _NoiseScale,_CloudStrength,_ShoreWidth,_DepthDistance,_SmoothMin,_SmoothMax,_CrackScale,_CrackStrength,_CrackWidth,_Cutoff;
float4 _Shore0;
float4 _Shore1;
float4 _Shore2;
float4 _Shore3;
float4 _Shore4;
float4 _Shore5;
float4 _Shore6;
float4 _Shore7;
float4 _Shore8;
float4 _Shore9;
float4 _Shore10;
float4 _Shore11;
CBUFFER_END
float Hash(float2 p){float3 q=frac(float3(p.xyx)*.1031);q+=dot(q,q.yzx+33.33);return frac((q.x+q.y)*q.z);}
float Noise(float2 p){float2 i=floor(p),f=frac(p);f=f*f*(3-2*f);return lerp(lerp(Hash(i),Hash(i+float2(1,0)),f.x),lerp(Hash(i+float2(0,1)),Hash(i+1),f.x),f.y);}
struct A{float4 p:POSITION;float3 n:NORMAL;};
struct V{float4 p:SV_POSITION;float3 w:TEXCOORD0;float3 n:TEXCOORD1;float fog:TEXCOORD2;};
V Vert(A a){V o;VertexPositionInputs v=GetVertexPositionInputs(a.p.xyz);o.p=v.positionCS;o.w=v.positionWS;o.n=TransformObjectToWorldNormal(a.n);o.fog=ComputeFogFactor(o.p.z);return o;}
float GetCrack(float2 p, float scale, float width, float strength, float threshold, float offsetSeed) {
    float2 cp=p*scale, cell=floor(cp), f=frac(cp), id=0;
    float first=100, second=100;
    [unroll]for(int y=-1;y<=1;y++)[unroll]for(int x=-1;x<=1;x++){
        float2 g=float2(x,y), c=cell+g; float2 offset=float2(Hash(c),Hash(c+offsetSeed));
        float dd=length(g+offset-f);
        if(dd<first){second=first; first=dd; id=c;}
        else second=min(second,dd);
    }
    float edgeMetric=second-first; float aa=max(fwidth(edgeMetric),.001);
    return (1-smoothstep(width, width+aa, edgeMetric)) * step(threshold, Hash(id+17)) * strength;
}

half4 Frag(V i):SV_Target{
float2 p=i.w.xz;
float2 pts[12]={_Shore0.xy,_Shore1.xy,_Shore2.xy,_Shore3.xy,_Shore4.xy,_Shore5.xy,_Shore6.xy,_Shore7.xy,_Shore8.xy,_Shore9.xy,_Shore10.xy,_Shore11.xy};
float edge=10000;
[unroll]for(int j=0;j<12;j++){float2 a=pts[j],b=pts[(j+1)%12],d=b-a;float t=saturate(dot(p-a,d)/max(dot(d,d),.001));edge=min(edge,length(p-a-d*t));}
float cloud=Noise(p*_NoiseScale+float2(17.8,4.1))*.75+Noise(p*_NoiseScale*2.17+31)*.25;
float frost=1-smoothstep(0,max(.1,_ShoreWidth)*(0.7+cloud*.6),edge);
float deep=smoothstep(0,max(.1,_DepthDistance),edge);
float3 color=lerp(_BaseColor.rgb,_CloudColor.rgb,cloud*_CloudStrength);
color*=lerp(1.15,.85,deep);
color=lerp(color,_FrostColor.rgb,frost*.65);

float crackLarge = GetCrack(p, _CrackScale * 0.4, _CrackWidth * 1.5, _CrackStrength * 1.2, 0.4, 72.3);
float crackSmall = GetCrack(p, _CrackScale * 1.6, _CrackWidth * 0.7, _CrackStrength * 0.7, 0.6, 21.5);
float crack = max(crackLarge, crackSmall);
color=lerp(color,_CloudColor.rgb*1.4,crack);
InputData input=(InputData)0;input.positionWS=i.w;input.normalWS=normalize(i.n);
input.viewDirectionWS=GetWorldSpaceNormalizeViewDir(i.w);input.shadowCoord=TransformWorldToShadowCoord(i.w);
input.bakedGI=SampleSH(input.normalWS);input.vertexLighting=VertexLighting(i.w,input.normalWS);
input.normalizedScreenSpaceUV=GetNormalizedScreenSpaceUV(i.p);input.shadowMask=half4(1,1,1,1);
SurfaceData s=(SurfaceData)0;s.albedo=color;s.metallic=0;s.specular=half3(.04,.04,.04);
s.smoothness=lerp(_SmoothMin,_SmoothMax,1-cloud);s.smoothness=lerp(s.smoothness,.24,frost*.65);s.normalTS=half3(0,0,1);s.occlusion=1;s.alpha=1;
half4 c=UniversalFragmentPBR(input,s);c.rgb=MixFog(c.rgb,i.fog);return c;
}
ENDHLSL
}
UsePass "Universal Render Pipeline/Lit/ShadowCaster"
UsePass "Universal Render Pipeline/Lit/DepthOnly"
}
Fallback "Hidden/Universal Render Pipeline/FallbackError"
}