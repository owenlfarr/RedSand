Shader "RedSand/Horizon Searchlight"
{
 Properties { _Tint ("Dust scatter", Color) = (1,.84,.59,.05) }
 SubShader {
  Tags { "Queue"="Transparent" "RenderType"="Transparent" }
  Pass {
   Blend SrcAlpha One
   Cull Off
   ZWrite Off
   CGPROGRAM
   #pragma vertex vert
   #pragma fragment frag
   #include "UnityCG.cginc"
   struct outputData { float4 pos:SV_POSITION; float3 local:TEXCOORD0; };
   float4 _Tint;
   outputData vert(appdata_base v) {
    outputData o; o.pos=UnityObjectToClipPos(v.vertex); o.local=v.vertex.xyz; return o;
   }
   float4 frag(outputData i):SV_Target {
    float3 eye=mul(unity_WorldToObject,float4(_WorldSpaceCameraPos,1)).xyz;
    float3 ray=normalize(eye-i.local);
    float2 radial=i.local.xy * rsqrt(max(dot(i.local.xy,i.local.xy),1e-8));
    float3 wall=normalize(float3(radial,-.195));
    float softness=smoothstep(0,.52,abs(dot(ray,wall)));
    float depth=saturate(i.local.z);
    float glow=softness*(1-smoothstep(.55,1,depth))*(1-.65*depth);
    return float4(_Tint.rgb,_Tint.a*glow);
   }
   ENDCG
  }
 }
}
