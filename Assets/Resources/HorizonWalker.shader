Shader "RedSand/Horizon Walker"
{
    Properties {
        _LampEmission ("Lamp emission", Color) = (0,0,0,0)
        _MainTex ("Creature surface", 2D) = "white" {}
        _Visibility ("Visibility", Range(0,1)) = 1
    }
    SubShader
    {
        Tags { "Queue"="Geometry" "RenderType"="HorizonWalker" }
        Pass
        {
            Blend Off
            ZWrite On
            ZTest LEqual
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            float4 _MainTex_ST;
            float _Visibility;
            float4 _LampEmission;
            float _HazeBottom, _HazeTop;
            struct v2f { float4 pos:SV_POSITION; float3 normal:TEXCOORD0; float3 world:TEXCOORD1; float2 uv:TEXCOORD2; };
            v2f vert(appdata_base v) { v2f o;o.pos=UnityObjectToClipPos(v.vertex);o.normal=UnityObjectToWorldNormal(v.normal);o.world=mul(unity_ObjectToWorld,v.vertex).xyz;o.uv=TRANSFORM_TEX(v.texcoord,_MainTex);return o; }
            fixed4 frag(v2f i):SV_Target
            {
                float visibility=_Visibility*smoothstep(_HazeBottom,_HazeTop,i.world.y);
                clip(visibility-.005);
                float3 n=normalize(i.normal);
                float3 light=normalize(float3(-.55,.8,.35));
                // Broad, subdued sky illumination: deep shadow on the far side,
                // with enough diffuse fill to read the shape against the night.
                // No view-dependent rim or specular highlight that resembles glow.
                float diffuse=smoothstep(-.15,.85,dot(n,light));
                float detail=dot(tex2D(_MainTex,i.uv).rgb,float3(.299,.587,.114));
                float3 color=lerp(float3(.004,.004,.005),float3(.035,.034,.031),diffuse)*lerp(.6,1.0,detail);
                return float4((color + _LampEmission.rgb) * visibility, 1);
            }
            ENDCG
        }
    }
}
