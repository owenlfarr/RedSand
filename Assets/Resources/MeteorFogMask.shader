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
    Fallback Off
}
