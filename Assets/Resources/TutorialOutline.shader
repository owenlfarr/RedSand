Shader "RedSand/TutorialOutline"
{
    Properties { _Color("Outline",Color)=(1,.1,.035,1) }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" }
        Pass
        {
            Cull Front
            ZWrite Off
            ZTest LEqual
            Blend SrcAlpha OneMinusSrcAlpha
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            float4 _Color;
            struct appdata { float4 vertex:POSITION; float3 normal:NORMAL; };
            float4 vert(appdata v):SV_POSITION
            {
                float4 clip=UnityObjectToClipPos(v.vertex);
                float3 normal=mul((float3x3)UNITY_MATRIX_V,UnityObjectToWorldNormal(v.normal));
                float2 direction=normal.xy/max(length(normal.xy),.001);
                clip.xy+=direction*5.0/_ScreenParams.xy*clip.w;
                return clip;
            }
            fixed4 frag():SV_Target { return _Color; }
            ENDCG
        }
    }
}
