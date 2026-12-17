Shader "FirstNight/Waterline Shore"
{
    Properties
    {
        _Water("Water", Float) = 0
        _SandScan("Use scanned sand", Float) = 0
        _IslandLook("Island lighting", Float) = 0
        _StormCoast("Storm coast upgrade", Float) = 0
        [Enum(Off,0,On,1)] _DepthWrite("Depth write", Float) = 1
        [NoScaleOffset] _Shingle("Shingle color and relief", 2D) = "gray" {}
        [NoScaleOffset] _SkyPanorama("Overcast reflection panorama", 2D) = "gray" {}
        [NoScaleOffset] _SandColor("Scanned sand color", 2D) = "white" {}
        [NoScaleOffset] _SandSurface("Sand normal XY and roughness", 2D) = "gray" {}
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            Cull Off
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite [_DepthWrite]
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            CBUFFER_START(UnityPerMaterial)
            float _Water, _SandScan, _IslandLook, _StormCoast;
            CBUFFER_END
            TEXTURE2D(_SkyPanorama); SAMPLER(sampler_SkyPanorama);
            TEXTURE2D(_SandColor); SAMPLER(sampler_SandColor);
            TEXTURE2D(_SandSurface); SAMPLER(sampler_SandSurface);
            TEXTURE2D(_Shingle); SAMPLER(sampler_Shingle);
            float _WaterlineTime;
            struct A { float4 pos : POSITION; };
            struct V { float4 pos : SV_POSITION; float3 w : TEXCOORD0; float fog : TEXCOORD1; };
            float Edge(float x, float t) { return -1.08 + .75*sin(t*1.48+x*.071+.23*sin(x*.24+t*.29))+.18*sin(t*3.1+x*.13)+.13*sin(t*.71-x*.18)+.05*sin(x*.92-t*1.2)+_StormCoast*.48; }
            float Hash(float2 p) { return frac(sin(dot(p,float2(127.1,311.7)))*43758.5453); }
            float Noise(float2 p)
            {
                float2 f=frac(p), i=floor(p); f=f*f*(3-2*f);
                return lerp(lerp(Hash(i),Hash(i+float2(1,0)),f.x),lerp(Hash(i+float2(0,1)),Hash(i+float2(1,1)),f.x),f.y);
            }
            float Crest(float phase) { return sin(phase)+.23*cos(2*phase); }
            float Swell(float2 p,float t)
            {
                float group=.71+.29*sin(p.x*.14-p.y*.23-t*.55);
                return Crest(dot(p,float2(.31,1.46))-t*1.64)*.16*group
                    + Crest(dot(p,float2(-.77,2.65))-t*2.58)*.073
                    + sin(dot(p,float2(1.36,4.15))-t*3.55)*.024;
            }
            float Surface(float2 p,float t)
            {
                float d=Edge(p.x,t)-p.y;
                // Connect the thin onshore film to the deeper swell without a hard height step.
                float film=.007+.020*saturate(d*2.8);
                film=lerp(film,.011+.082*smoothstep(0,.57,d),_StormCoast);
                float y=lerp(p.y*.115+film,-.128,smoothstep(.16,2.5,d));
                if (_StormCoast>.5)
                {
                    float breaker = Crest(dot(p,float2(.31,1.46))-t*1.64);
                    y += pow(saturate(breaker*.5+.5),5)*.22*smoothstep(.45,2.85,d)*(1-smoothstep(3.0,7.0,d));
                }
                return y+Swell(p,t)*smoothstep(.36,4.1,d);
            }
            V Vert(A i)
            {
                V o; float3 w=TransformObjectToWorld(i.pos.xyz);
                if (_Water>.5)
                {
                    w.y=Surface(w.xz,_WaterlineTime);
                }
                o.w=w; o.pos=TransformWorldToHClip(w); o.fog=ComputeFogFactor(o.pos.z); return o;
            }
            half4 Frag(V i) : SV_Target
            {
                float2 p=i.w.xz; float t=_WaterlineTime;
                Light sun=GetMainLight(TransformWorldToShadowCoord(i.w));
                float3 v=normalize(GetCameraPositionWS()-i.w);
                float3 c; float alpha=1;
                if (_Water>.5)
                {
                    float dist=Edge(p.x,t)-p.y;
                    clip(dist);
                    float2 h=float2(.063,0); float sx=Surface(p+h,t)-Surface(p-h,t); float sz=Surface(p+h.yx,t)-Surface(p-h.yx,t);
                    float farFade=1-smoothstep(12,70,length(GetCameraPositionWS()-i.w));
                    float r1=sin(dot(p,float2(8.1,15.3))-t*5.0+cos(dot(p,float2(1.4,-3.0))-t*.42));
                    float r2=sin(dot(p,float2(-13.2,19.6))-t*6.1+sin(dot(p,float2(2.2,2.8))+t*.73));
                    float3 n=normalize(float3(-sx/.126+(r1*.038+r2*.029)*farFade,1,-sz/.126+(r1*.057+r2*.044)*farFade));
                    float fres=.026+.974*pow(1-saturate(dot(v,n)),5);
                    float3 r=reflect(-v,n);
                    float3 reflectSky=lerp(float3(.45,.40,.34),float3(.17,.31,.45),smoothstep(-.035,.54,r.y));
                    float hdot=saturate(dot(n,normalize(v+sun.direction)));
                    float gloss=(pow(hdot,84)*.34+pow(hdot,290)*1.23)*saturate(dist*4+.20);
                    float bank=smoothstep(.16,5.3,dist);
                    c=lerp(float3(.126,.190,.151),float3(.023,.112,.144),bank);
                    if (_IslandLook>.5)
                    {
                        float2 skyUV=float2(.5-atan2(r.z,r.x)*.15915494,1-acos(clamp(r.y,0,1))*.31830989);
                        reflectSky=SAMPLE_TEXTURE2D_LOD(_SkyPanorama,sampler_SkyPanorama,skyUV,3).rgb;
                        reflectSky=min(reflectSky*.64,1.35);
                        c=lerp(float3(.127,.171,.151),float3(.039,.104,.116),bank);
                        gloss*=.20;
                    }
                    c=lerp(c,reflectSky,fres*.93)+sun.color.rgb*lerp(float3(1,.77,.59),float3(.96,.97,1),_IslandLook)*gloss;
                    // Wrinkled foam fronts and holes moving with the incoming water.
                    float warp=Noise(p*float2(3.3,5.8)+float2(.04,-.37)*t);
                    float lace=Noise(p*float2(14,23)+float2(warp*2.15,-t*1.72));
                    float front=1-smoothstep(.020,.19,dist+(.5-warp)*.14);
                    float foam=front*smoothstep(.26,.74,lace*.78+warp*.22);
                    float breakPhase=dot(p,float2(.31,1.46))-t*1.64;
                    float breakBand=smoothstep(.56,.95,Crest(breakPhase)+.18*warp);
                    float breakZone=smoothstep(.42,1.7,dist)*(1-smoothstep(2.8,6.2,dist));
                    foam=max(foam,breakBand*breakZone*smoothstep(.34,.76,lace)*.82);
                    float threads=(1-smoothstep(.025,.095,abs(lace-.49)))*smoothstep(.56,.86,warp)*(1-smoothstep(.42,2.25,dist))*.39;
                    foam=max(foam,threads)*lerp(1,.65,1-farFade);
                    if (_StormCoast>.5)
                    {
                        float lip=1-smoothstep(.013,.145+warp*.095,dist);
                        float skew=Noise(float2(p.x*.84, p.y*2.5-t*.66));
                        float streak=abs(sin(dist*8.8 + skew*3.2 + warp*.43));
                        float web=(1-smoothstep(.08,.31,streak))*smoothstep(.23,.62,lace+warp*.12);
                        foam=max(foam,lip*lerp(.58,1,lace));
                        foam=max(foam,web*(1-smoothstep(.14,1.40,dist))*.72);
                        foam=max(foam,breakBand*breakZone*smoothstep(.24,.64,lace+skew*.22)*.88);
                        c=lerp(c,float3(.26,.40,.34),breakBand*breakZone*.29);
                    }
                    c=lerp(c,float3(.76,.83,.79),foam);
                    alpha=lerp(.20,1,saturate(smoothstep(.06,2.2,dist)*.96+fres*.70+foam*.85));
                    if (_StormCoast>.5) alpha=max(alpha,smoothstep(.03,.48,dist)*.52);
                }
                else
                {
                    float wet=1-smoothstep(-.7,1.50,p.y+.19*Noise(p*float2(1.4,3.1)));
                    float coarse=Noise(p*1.52), grains=Noise(p*67), speck=Noise(p*165);
                    float detailFade=1-saturate(length(GetCameraPositionWS()-i.w)*.071);
                    float ripple=sin(p.y*19+Noise(p*3.5)*4+p.x*1.14);
                    float3 dry=lerp(float3(.29,.204,.135),float3(.53,.40,.255),coarse);
                    float3 n=normalize(float3(0,1,-.115));
                    float roughness=.9;
                    if (_SandScan>.5)
                    {
                        float2 uv=p/1.87;
                        float3 photo=SAMPLE_TEXTURE2D(_SandColor,sampler_SandColor,uv).rgb;
                        float3 surface=SAMPLE_TEXTURE2D(_SandSurface,sampler_SandSurface,uv).rgb;
                        dry=lerp(dry,photo*2.75*(.82+coarse*.31),.83);
                        if (_IslandLook>.5) dry=lerp(dry*float3(.91,.98,1.06),photo,smoothstep(2.6,6,p.y)*.88);
                        float2 relief=(surface.rg*2-1)*1.65*detailFade;
                        n=normalize(n+float3(relief.x,.114*relief.y,relief.y));
                        roughness=surface.b;
                    }
                    if (_StormCoast>.5)
                    {
                        float2 stoneUV=p*.96;
                        float4 shingle=SAMPLE_TEXTURE2D(_Shingle,sampler_Shingle,stoneUV);
                        float shade=Noise(p*.54)*.36+.78;
                        dry=shingle.rgb*shade;
                        float2 grad=float2(ddx(shingle.a),ddy(shingle.a));
                        float3 tx=cross(ddy(i.w),n), ty=cross(n,ddx(i.w));
                        float determinant=dot(ddx(i.w),tx);
                        float scale=abs(determinant);
                        float3 relief=(tx*grad.x+ty*grad.y)*sign(determinant)/max(scale,.00001);
                        n=normalize(n-clamp(relief,-8,8)*.015*detailFade);
                        roughness=.62;
                    }
                    float3 soaked=dry*float3(.51,.51,.53);
                    float grainStrength=lerp(1,.26,_SandScan);
                    float3 albedo=lerp(dry,soaked,wet)*(1+((grains-.5)*.33+(speck-.5)*.24+ripple*.035)*detailFade*grainStrength);
                    float lambert=saturate(dot(n,sun.direction));
                    float spec=pow(saturate(dot(n,normalize(v+sun.direction))),lerp(64,24,roughness))*wet*.26*sun.shadowAttenuation;
                    c=albedo*(float3(.42,.47,.54)+sun.color.rgb*lambert*sun.shadowAttenuation*.82)+sun.color.rgb*spec;
                    #if defined(_ADDITIONAL_LIGHTS)
                    uint count=GetAdditionalLightsCount();
                    for (uint j=0;j<count;j++) { Light l=GetAdditionalLight(j,i.w,half4(1,1,1,1)); c+=albedo*l.color*saturate(dot(n,l.direction))*l.distanceAttenuation*l.shadowAttenuation; }
                    #endif
                    if (_StormCoast>.5)
                    {
                        float now=Edge(p.x,t), recent=Edge(p.x,t-.30), old=Edge(p.x,t-.60);
                        float retreat=smoothstep(.02,.54,max(recent,old)-now);
                        float lace=Noise(p*float2(14,29));
                        float film=(1-smoothstep(.009,.080,abs(p.y-recent+(lace-.5)*.069)))*.65;
                        film=max(film,(1-smoothstep(.009,.059,abs(p.y-old+(lace-.5)*.091)))*.42);
                        c=lerp(c,float3(.49,.56,.54),film*retreat*smoothstep(now-.03,now+.06,p.y)*smoothstep(.24,.71,lace));
                    }
                }
                return half4(MixFog(c,i.fog),alpha);
            }
            ENDHLSL
        }
    }
}
