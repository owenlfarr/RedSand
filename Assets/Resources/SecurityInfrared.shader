Shader "Hidden/RedSand/SecurityInfrared" {
Properties { _MainTex ("Station frame", 2D) = "black" {} }
SubShader { Cull Off ZWrite Off ZTest Always
Pass {
CGPROGRAM
#pragma vertex vert_img
#pragma fragment frag
#include "UnityCG.cginc"
sampler2D _MainTex;


fixed4 frag(v2f_img i) : SV_Target {
    float y = dot(tex2D(_MainTex,i.uv).rgb,float3(.299,.587,.114));
    float gain = pow(saturate(y), .62);
    float grain = frac(sin(dot(floor(i.uv * _ScreenParams.xy),float2(12.9898,78.233)) + floor(_Time.y*19))*43758.5453);
    float vignette = saturate(1.12-dot(i.uv-.5,i.uv-.5)*1.55);
    return fixed4((gain * float3(.58,.91,.71) + grain*.012) * vignette,1);
}
ENDCG
} } }
