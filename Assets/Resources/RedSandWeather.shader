Shader "RedSand/Weather Particles"
{
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            float _ParticleMode;
            struct Vertex { float4 vertex : POSITION; float4 color : COLOR; float2 uv : TEXCOORD0; };
            struct Fragment { float4 position : SV_POSITION; fixed4 color : COLOR; float2 uv : TEXCOORD0; };
            Fragment vert(Vertex input)
            {
                Fragment output;
                output.position = UnityObjectToClipPos(input.vertex);
                output.color = input.color;
                output.uv = input.uv;
                return output;
            }
            fixed4 frag(Fragment input) : SV_Target
            {
                float2 centered = input.uv * 2 - 1;
                if (_ParticleMode > 1.5)
                    input.color.a *= exp(-3.0 * centered.x * centered.x);
                else if (_ParticleMode > .5)
                {
                    float trail = saturate(1 - centered.y * centered.y);
                    float taper = .22 + .78 * trail;
                    float drift = .19 * sin(input.uv.y * 7.1 + _Time.y);
                    float w = (centered.x - drift) / taper;
                    float striation = .65 + .35 * sin(19.0 * w + 4.0 * input.uv.y);
                    input.color.a *= exp(-5.2 * w * w) * trail * trail * striation;
                }
                else input.color.a *= saturate((1 - dot(centered, centered)) * 2.5);
                return input.color;
            }
            ENDCG
        }
    }
}
