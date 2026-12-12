Shader "Hidden/RedSand/MeteorFogMask"
{
    Properties { _MeteorVisibility("Meteor visibility marker",Float)=0 }
    SubShader
    {
        Tags {"RenderType"="Opaque"}
        Pass
        {
            ZWrite On ZTest LEqual Cull Back
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"
            float _MeteorVisibility;
            struct v2f{float4 pos:SV_POSITION;};
            v2f vert(float4 vertex:POSITION){v2f o;o.pos=UnityObjectToClipPos(vertex);return o;}
            float4 frag(v2f i):SV_Target{
                return saturate(_MeteorVisibility);
            }
            ENDCG
        }
    }
    SubShader
    {
        Tags { "RenderType"="HorizonWalker" }
        Pass
        {
            ZWrite On ZTest LEqual
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            struct v2f { float4 pos:SV_POSITION; float3 world:TEXCOORD0; };
            v2f vert(appdata_base v) {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.world = mul(unity_ObjectToWorld, v.vertex).xyz;
                return o;
            }
            float4 frag(v2f i):SV_Target {
                float3 ray = i.world - _WorldSpaceCameraPos;
                float distanceToSurface = max(length(ray), 1);
                float elevation = saturate(ray.y / distanceToSurface);
                // Low sightlines traverse more of the dense surface layer.
                float density = lerp(.0018, .00027, smoothstep(0, .52, elevation));
                return float4(0, exp(-distanceToSurface * density), 0, 1);
            }
            ENDCG
        }
    }
    Fallback Off
}
