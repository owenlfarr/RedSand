Shader "RedSand/Lamplighter hide"
{
    Properties
    {
        _MainTex ("Hide", 2D) = "white" {}
        [Normal] _BumpMap ("Skin relief", 2D) = "bump" {}
        _Color ("Tint", Color) = (1,1,1,1)
        _Glossiness ("Smoothness", Range(0,1)) = .34
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows addshadow
        #pragma target 3.0
        #include "UnityStandardUtils.cginc"
        sampler2D _MainTex, _BumpMap;
        fixed4 _Color;
        half _Glossiness;
        struct Input { float2 uv_MainTex; float3 worldNormal; INTERNAL_DATA };
        void surf(Input i, inout SurfaceOutputStandard o)
        {
            fixed3 skin = tex2D(_MainTex,i.uv_MainTex).rgb;
            o.Albedo = skin * _Color.rgb;
            o.Normal = UnpackScaleNormal(tex2D(_BumpMap,i.uv_MainTex),.86);
            o.Smoothness = _Glossiness;
            // Use the same rust-colored directional fill as Red Sand's horizon walker.
            half sky = smoothstep(-.15,.85,dot(normalize(WorldNormalVector(i,o.Normal)),normalize(float3(-.55,.8,.35))));
            o.Emission = lerp(float3(.003,.0015,.001),float3(.027,.012,.007),sky) * (.7+.3*saturate(skin.r*5));
        }
        ENDCG
    }
    FallBack "Standard"
}
