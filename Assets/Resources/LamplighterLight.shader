Shader "RedSand/Lamplighter Light"
{
    Properties { _Tint ("Tint", Color) = (1,1,1,1) }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" }
        Pass
        {
            Blend SrcAlpha One
            ZWrite Off
            Cull Off
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            struct app {float4 vertex:POSITION; float4 color:COLOR;};
            struct v2f {float4 pos:SV_POSITION; float4 color:COLOR; float distance:TEXCOORD0;};
            float _Dust;
            float4 _Tint;
            v2f vert(app v) {v2f o;o.pos=UnityObjectToClipPos(v.vertex);o.color=v.color;o.distance=-UnityObjectToViewPos(v.vertex).z;return o;}
            float4 frag(v2f i):SV_Target {float start=lerp(35,7,_Dust),end=lerp(70,33,_Dust);
                float haze=_Dust>0 ? 1-smoothstep(start,end,i.distance) : 1;
                return float4(_Tint.rgb,_Tint.a*i.color.a*haze);}
            ENDCG
        }
    }
}
