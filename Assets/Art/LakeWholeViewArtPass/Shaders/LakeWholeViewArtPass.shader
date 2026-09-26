Shader "Environment/LakeWholeViewArtPass"
{
    Properties
    {
        _DeepColor("Deep Teal", Color)=(0.004,0.045,0.070,1)
        _ClearColor("Clear Teal", Color)=(0.008,0.180,0.220,1)
        _ShallowColor("Clouded Teal", Color)=(0.100,0.380,0.405,1)
        _FrostColor("Frost", Color)=(0.400,0.610,0.630,1)
        _SmoothFrost("Frost Smoothness", Range(0,1))=0.28
        _SmoothClear("Clear Smoothness", Range(0,1))=0.58
        _ReflectionStrength("Environment Reflection", Range(0,0.35))=0.10
        _CrackStrength("Crack Strength", Range(0,1))=0.72
        _NormalStrength("Micro Normal", Range(0,0.25))=0.075
        _NormalSpeed("Micro Normal Speed", Range(0,0.08))=0.018
        _ArtMask("Lake Art Mask", 2D)="black"{}
        [HideInInspector]_BaseMap("BaseMap",2D)="white"{}
        [HideInInspector]_Cutoff("Cutoff",Float)=0.5
        [HideInInspector]_Cull("Cull",Float)=2
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForwardOnly" }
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

            TEXTURE2D(_ArtMask);
            SAMPLER(sampler_ArtMask);

            CBUFFER_START(UnityPerMaterial)
            float4 _DeepColor, _ClearColor, _ShallowColor, _FrostColor, _BaseMap_ST;
            float _SmoothFrost, _SmoothClear, _ReflectionStrength, _CrackStrength;
            float _NormalStrength, _NormalSpeed, _Cutoff;
            CBUFFER_END

            float Hash(float2 p)
            {
                float3 q=frac(float3(p.xyx)*.1031);
                q+=dot(q,q.yzx+33.33);
                return frac((q.x+q.y)*q.z);
            }

            float Noise(float2 p)
            {
                float2 i=floor(p), f=frac(p);
                f=f*f*(3.0-2.0*f);
                return lerp(lerp(Hash(i),Hash(i+float2(1,0)),f.x),
                            lerp(Hash(i+float2(0,1)),Hash(i+1),f.x),f.y);
            }

            float SegmentDistance(float2 p,float2 a,float2 b)
            {
                float2 d=b-a;
                float t=saturate(dot(p-a,d)/max(dot(d,d),.0001));
                return length(p-(a+d*t));
            }

            float ShoreDistance(float2 p)
            {
                float d=999.0;
                d=min(d,SegmentDistance(p,float2(13.7,38.0),float2(-1.3,42.0)));
                d=min(d,SegmentDistance(p,float2(-1.3,42.0),float2(-11.3,52.0)));
                d=min(d,SegmentDistance(p,float2(-11.3,52.0),float2(-14.3,64.0)));
                d=min(d,SegmentDistance(p,float2(-14.3,64.0),float2(-10.3,79.0)));
                d=min(d,SegmentDistance(p,float2(-10.3,79.0),float2(3.7,88.0)));
                d=min(d,SegmentDistance(p,float2(3.7,88.0),float2(16.7,90.0)));
                d=min(d,SegmentDistance(p,float2(16.7,90.0),float2(32.7,85.0)));
                d=min(d,SegmentDistance(p,float2(32.7,85.0),float2(41.7,74.0)));
                d=min(d,SegmentDistance(p,float2(41.7,74.0),float2(37.7,62.0)));
                d=min(d,SegmentDistance(p,float2(37.7,62.0),float2(33.7,49.0)));
                d=min(d,SegmentDistance(p,float2(33.7,49.0),float2(23.7,41.0)));
                d=min(d,SegmentDistance(p,float2(23.7,41.0),float2(13.7,38.0)));
                return d;
            }

            float Stroke(float2 p,float2 a,float2 b,float width,float seed)
            {
                float2 d=b-a;
                float t=saturate(dot(p-a,d)/max(dot(d,d),.0001));
                float dist=length(p-(a+d*t));
                float taper=smoothstep(0,.14,t)*smoothstep(0,.18,1-t);
                float broken=lerp(.35,1.0,smoothstep(.30,.66,Noise(p*.21+seed)));
                float w=max(width*taper,.002);
                return (1-smoothstep(w,w+max(fwidth(dist),.012),dist))*taper*broken;
            }

            struct Attributes { float4 positionOS:POSITION; float3 normalOS:NORMAL; };
            struct Varyings { float4 positionCS:SV_POSITION; float3 positionWS:TEXCOORD0; float3 normalWS:TEXCOORD1; float fog:TEXCOORD2; };

            Varyings Vert(Attributes a)
            {
                Varyings o;
                VertexPositionInputs v=GetVertexPositionInputs(a.positionOS.xyz);
                o.positionCS=v.positionCS;
                o.positionWS=v.positionWS;
                o.normalWS=TransformObjectToWorldNormal(a.normalOS);
                o.fog=ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 Frag(Varyings i):SV_Target
            {
                float2 p=i.positionWS.xz;
                float shoreDistance=ShoreDistance(p);
                float2 maskUV=(p-float2(-14.3,38.0))/float2(56.0,52.0);
                float4 artMask=SAMPLE_TEXTURE2D(_ArtMask,sampler_ArtMask,maskUV);
                float iceEdgeWarp=(Noise(p*.085+float2(19.3,47.1))-.5)*.30;
                float thinIce=smoothstep(.18,.72,saturate(artMask.r+iceEdgeWarp));
                // Break the otherwise continuous south-shore mask at the village
                // approach.  Seen edge-on, that straight mask band read as a bright
                // triangular sheet rather than thin ice.
                float southEntry=step(p.y,48.0)*(1.0-smoothstep(2.4,6.2,abs(p.x-6.1)));
                thinIce*=1.0-southEntry*.96;
                float waterMask=1.0-thinIce;
                float contactHalo=saturate(artMask.g*artMask.g)*waterMask;
                float contactUndercut=saturate(artMask.b)*waterMask;

                // Two broad, warped fields create a few calm depth zones rather than sprayed spots.
                float2 warp=float2(Noise(p*.018+8.7),Noise(p*.017+31.4))-.5;
                float2 wp=p+warp*5.5;
                float broadA=Noise(wp*.025+float2(4.1,17.7));
                float broadB=Noise(float2(wp.x*.018+wp.y*.007,wp.y*.021-wp.x*.005)+23.6);
                float broad=saturate(broadA*.62+broadB*.38);

                float interior=smoothstep(3.0,18.0,shoreDistance);
                float deep=saturate(interior*.64+(broad-.5)*.88);
                float3 color=lerp(_ClearColor.rgb,_DeepColor.rgb,deep);

                float stratum=smoothstep(.30,.42,broad)*(1.0-smoothstep(.54,.66,broad));
                color=lerp(color,_ShallowColor.rgb,stratum*.34);
                color*=lerp(.74,1.12,smoothstep(.24,.68,broad));

                // Large clouded-ice shelves; masks stay soft and leave substantial quiet water.
                float cloudField=broad*.72+Noise(wp*.041+float2(37.1,6.8))*.28;
                float cloud=smoothstep(.48,.69,cloudField)*(1.0-interior*.36);
                cloud+=smoothstep(.60,.78,cloudField)*interior*.34;
                float quietBreak=1.0-smoothstep(.62,.82,Noise(wp*.030+float2(71.3,12.4)));
                cloud*=lerp(.52,1.0,quietBreak);
                color=lerp(color,_ShallowColor.rgb,saturate(cloud)*.67);

                // Authored mask: thin ice follows the real shoreline and selected crack beds.
                // G/B were projected from the actual Meshy silhouettes, so contact never becomes a generic circle.
                float shoreBreak=smoothstep(.28,.67,Noise(p*.067+float2(15.2,42.8)));
                float thinFrost=thinIce*lerp(.20,.72,shoreBreak)*(1.0-smoothstep(.48,.90,broadB));
                color=lerp(color,_ShallowColor.rgb,thinIce*.38);
                color=lerp(color,_FrostColor.rgb,thinFrost*.28);
                color=lerp(color,_DeepColor.rgb,contactUndercut*.56);
                color=lerp(color,_ShallowColor.rgb,contactHalo*.18*(1.0-contactUndercut));

                // Four sparse crack families, each built from short changing-direction strokes.
                float main=0, branch=0;
                // Keep the south entry calm.  The old family here projected as a long
                // white needle from the player camera and made a shader stroke read as
                // broken shoreline geometry.

                main=max(main,Stroke(p,float2(31.8,50.5),float2(27.6,54.2),.100,18.2));
                main=max(main,Stroke(p,float2(27.6,54.2),float2(29.3,58.5),.078,21.6));
                main=max(main,Stroke(p,float2(29.3,58.5),float2(26.2,62.2),.052,24.4));
                branch=max(branch,Stroke(p,float2(28.2,55.6),float2(23.8,57.0),.032,27.9));

                main=max(main,Stroke(p,float2(28.8,69.8),float2(25.2,73.3),.090,30.1));
                main=max(main,Stroke(p,float2(25.2,73.3),float2(27.4,77.2),.068,33.8));
                main=max(main,Stroke(p,float2(27.4,77.2),float2(24.6,80.8),.046,36.5));
                branch=max(branch,Stroke(p,float2(25.8,74.5),float2(21.9,75.7),.028,39.3));

                main=max(main,Stroke(p,float2(-3.7,70.2),float2(.4,73.5),.080,42.4));
                main=max(main,Stroke(p,float2(.4,73.5),float2(-1.0,77.4),.058,45.7));
                branch=max(branch,Stroke(p,float2(-.1,74.4),float2(3.3,76.2),.027,48.8));

                float crack=saturate(main+branch*.72)*_CrackStrength*smoothstep(.18,.62,thinIce);
                float crackHalo=saturate(main*.30+branch*.14)*_CrackStrength*smoothstep(.10,.50,thinIce);
                color=lerp(color,_FrostColor.rgb,crackHalo*.18);
                color=lerp(color,_DeepColor.rgb,crack*.72);

                // Only the normal changes slowly; color fields and cracks remain fixed in world space.
                float time=_Time.y*_NormalSpeed;
                float a=dot(p,float2(.235,.108))+time;
                float b=dot(p,float2(-.132,.192))-time*.73;
                float3 micro=normalize(float3(-(cos(a)*.68-cos(b)*.42)*_NormalStrength,1.0,-(cos(a)*.37+cos(b)*.61)*_NormalStrength));
                float3 normalWS=normalize(lerp(normalize(i.normalWS),micro,.72*waterMask));
                float smoothness=lerp(_SmoothFrost,_SmoothClear,waterMask);
                smoothness=lerp(smoothness,_SmoothFrost,crackHalo*.32);

                InputData input=(InputData)0;
                input.positionWS=i.positionWS;
                input.normalWS=normalWS;
                input.viewDirectionWS=GetWorldSpaceNormalizeViewDir(i.positionWS);
                input.shadowCoord=TransformWorldToShadowCoord(i.positionWS);
                input.bakedGI=SampleSH(normalWS);
                input.vertexLighting=VertexLighting(i.positionWS,normalWS);
                input.normalizedScreenSpaceUV=GetNormalizedScreenSpaceUV(i.positionCS);
                input.shadowMask=half4(1,1,1,1);

                SurfaceData surface=(SurfaceData)0;
                surface.albedo=color;
                surface.metallic=0;
                surface.specular=half3(.032,.040,.043);
                surface.smoothness=smoothness;
                surface.normalTS=half3(0,0,1);
                surface.occlusion=1;
                surface.alpha=1;

                half4 lit=UniversalFragmentPBR(input,surface);
                float fresnel=pow(1.0-saturate(dot(normalWS,input.viewDirectionWS)),4.0);
                half3 environment=GlossyEnvironmentReflection(reflect(-input.viewDirectionWS,normalWS),1.0-smoothness,1.0);
                // Retain the authored teal zoning under the bright snow lighting.
                lit.rgb=lerp(lit.rgb,color,.34);
                environment*=half3(.72,.93,1.0);
                float reflectionWeight=_ReflectionStrength*(.42+.58*fresnel)*lerp(.28,1.0,waterMask);
                lit.rgb=lerp(lit.rgb,environment,reflectionWeight);
                lit.rgb=MixFog(lit.rgb,i.fog);
                return lit;
            }
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
    }
    Fallback "Hidden/Universal Render Pipeline/FallbackError"
}
