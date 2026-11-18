Shader "RedSand/Burning Meteor"
{
    Properties
    {
        [HDR] _HotColor("Yellow hot core",Color)=(3.5,2.0,.15,1)
        [HDR] _WarmColor("Orange fire",Color)=(2.5,.38,.025,1)
        [HDR] _CoolColor("Red crust",Color)=(.7,.025,.005,1)
        _FlowSpeed("Fire flow speed",Range(0,3))=.35
        _Scale("Lava detail",Range(1,30))=7
    }
    CGINCLUDE
    #include "UnityCG.cginc"
    float4 _HotColor,_WarmColor,_CoolColor;
    float _FlowSpeed,_Scale;
    UNITY_DECLARE_DEPTH_TEXTURE(_CameraDepthTexture);
    struct appdata {float4 vertex:POSITION;float3 normal:NORMAL;};
    struct v2f {float4 pos:SV_POSITION;float3 local:TEXCOORD0;float3 normal:TEXCOORD1;float3 view:TEXCOORD2;float4 screen:TEXCOORD3;float depth:TEXCOORD4;};
    v2f vert(appdata v){v2f o;o.pos=UnityObjectToClipPos(v.vertex);o.local=v.vertex.xyz;o.normal=UnityObjectToWorldNormal(v.normal);o.view=WorldSpaceViewDir(v.vertex);o.screen=ComputeScreenPos(o.pos);o.depth=-UnityObjectToViewPos(v.vertex).z;return o;}
    float hash(float3 p){return frac(sin(dot(p,float3(127.1,311.7,74.7)))*43758.5453);}
    float noise(float3 p){float3 i=floor(p),f=frac(p);f=f*f*(3-2*f);return lerp(lerp(lerp(hash(i),hash(i+float3(1,0,0)),f.x),lerp(hash(i+float3(0,1,0)),hash(i+float3(1,1,0)),f.x),f.y),lerp(lerp(hash(i+float3(0,0,1)),hash(i+float3(1,0,1)),f.x),lerp(hash(i+float3(0,1,1)),hash(i+1),f.x),f.y),f.z);}
    float4 fire(v2f i){
        float t=_Time.y*_FlowSpeed;float3 p=i.local*_Scale+float3(t*.2,-t,t*.1);
        float n=noise(p)*.65+noise(p*2.1+t*.3)*.25+noise(p*4.2)*.1;
        float veins=1-smoothstep(.025,.11,abs(n-.49));
        float rim=pow(1-saturate(dot(normalize(i.normal),normalize(i.view))),3);
        float3 color=lerp(_CoolColor.rgb,_WarmColor.rgb,smoothstep(.23,.68,n));
        color=lerp(color,_HotColor.rgb,veins*.85);color+=_WarmColor.rgb*rim*.65;
        return float4(color*(.94+.06*sin(t*3)),1);
    }
    float4 restore(v2f i):SV_Target{
        float scene=LinearEyeDepth(SAMPLE_DEPTH_TEXTURE_PROJ(_CameraDepthTexture,UNITY_PROJ_COORD(i.screen)));
        // Fog is bypassed, but nearer terrain and buildings still occlude the meteor.
        clip(scene-i.depth+max(.03,i.depth*.00002));return fire(i);
    }
    float4 frag(v2f i):SV_Target{return fire(i);}
    ENDCG
    SubShader
    {
        Tags {"RenderType"="Opaque" "Queue"="Geometry"}
        Pass
        {
            Name "Fire"
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            ENDCG
        }
        Pass
        {
            Name "FogRestore"
            Tags {"LightMode"="MeteorFogRestore"}
            ZWrite Off ZTest Always
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment restore
            #pragma target 3.0
            ENDCG
        }
    }
    Fallback Off
}
