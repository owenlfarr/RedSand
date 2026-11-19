Shader "RedSand/Meteor Particles"
{
    Properties { _Fire ("Flame", Float) = 0 }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Blend SrcAlpha OneMinusSrcAlpha
        Cull Off ZWrite Off ZTest LEqual
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            struct appdata { float4 vertex : POSITION; fixed4 color : COLOR; float2 uv : TEXCOORD0; };
            struct v2f { float4 vertex : SV_POSITION; float4 color : COLOR; float2 uv : TEXCOORD0; };
            float _Fire;
            v2f vert(appdata v) { v2f o; o.vertex = UnityObjectToClipPos(v.vertex); o.color = v.color; o.uv = v.uv; return o; }
            float4 frag(v2f i) : SV_Target
            {
                float2 p = i.uv * 2 - 1;
                float billow = sin(p.x * 11 + sin(p.y * 9)) * sin(p.y * 13 - p.x * 5);
                float radius = length(p) + billow * .065;
                float alpha = (1 - smoothstep(.25, 1, radius));
                alpha *= lerp(.65 + billow * .2, 1, _Fire);
                float heat = lerp(1, 1.4 - saturate(radius), _Fire);
                // Draw after opaque distance fog, like the meteor's glow; solid
                // geometry still occludes the particles through the normal depth test.
                return float4(i.color.rgb * heat, i.color.a * alpha);
            }
            ENDCG
        }
    }
}
