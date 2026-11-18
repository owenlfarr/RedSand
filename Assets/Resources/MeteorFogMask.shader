Shader "Hidden/RedSand/MeteorFogMask"
{
    SubShader
    {
        Pass
        {
            ZWrite Off ZTest Always Cull Back
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"
            UNITY_DECLARE_DEPTH_TEXTURE(_CameraDepthTexture);
            float4x4 _MeteorViewProjection,_MeteorWorldToView;
            float4 _MeteorTargetSize;
            struct v2f{float4 pos:SV_POSITION;float depth:TEXCOORD0;};
            v2f vert(float4 vertex:POSITION){v2f o;float4 world=mul(unity_ObjectToWorld,vertex);o.pos=mul(_MeteorViewProjection,world);o.depth=-mul(_MeteorWorldToView,world).z;return o;}
            float4 frag(v2f i):SV_Target{
                float scene=LinearEyeDepth(SAMPLE_DEPTH_TEXTURE(_CameraDepthTexture,i.pos.xy/_MeteorTargetSize.xy));
                clip(scene-i.depth+max(.03,i.depth*.00002));return 1;
            }
            ENDCG
        }
    }
    Fallback Off
}
