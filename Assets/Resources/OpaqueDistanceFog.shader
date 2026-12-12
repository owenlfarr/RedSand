Shader "Hidden/RedSand/OpaqueDistanceFog"
{
    Properties { _MainTex ("Source", 2D) = "white" {} }
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            sampler2D _MeteorTex;
            float4 _MainTex_TexelSize;
            UNITY_DECLARE_DEPTH_TEXTURE(_CameraDepthTexture);
            float4 _FogColor;
            float _FogStart;
            float _FogEnd;
            float _DustDensity;
            float _NightHaze;
            float hash(float2 p) { return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453); }
            float noise(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                f = f*f*(3-2*f);
                return lerp(lerp(hash(i), hash(i+float2(1,0)), f.x),
                            lerp(hash(i+float2(0,1)), hash(i+1), f.x), f.y);
            }
            float4 frag(v2f_img input) : SV_Target
            {
                float2 depthUV = input.uv;
                #if UNITY_UV_STARTS_AT_TOP
                if (_MainTex_TexelSize.y < 0) depthUV.y = 1 - depthUV.y;
                #endif
                float depth = SAMPLE_DEPTH_TEXTURE(_CameraDepthTexture, depthUV);
                float eyeDistance = LinearEyeDepth(depth);
                float2 rayXY = (depthUV * 2 - 1) / float2(unity_CameraProjection._m00, unity_CameraProjection._m11);
                float distanceFromCamera = eyeDistance * length(float3(rayXY, 1));
                // A hard saturation removes ALL scene contrast beyond the fog horizon.
                // Include the sky so fogged mountains cannot silhouette against it.
                float distanceThroughDust = distanceFromCamera;
                if (_DustDensity > .001)
                {
                    float3 direction = mul((float3x3)unity_CameraToWorld, normalize(float3(rayXY, -1)));
                    float3 p = _WorldSpaceCameraPos + direction * min(distanceFromCamera, 40.0);
                    float billow = noise(p.xz * .105 + float2(-_Time.y * 1.35, p.y * .26));
                    float streak = noise(float2(p.x * .045 - _Time.y * 1.9, p.z * .18 + p.y * .45));
                    distanceThroughDust *= lerp(1, .76 + .42 * billow + .20 * streak, _DustDensity);
                }
                float amount = smoothstep(_FogStart, _FogEnd, distanceThroughDust);
                float4 source = tex2D(_MainTex, input.uv);
                // This is an independently rendered color mask, not the camera's
                // depth texture. Only depthUV follows the source's flip flag.
                // Flipping the mask with depthUV mirrors it away from the meteor.
                float4 meteor = tex2D(_MeteorTex, input.uv);
                // Source color already contains antialiased silhouette coverage.
                // Applying fractional coverage again would erode the edge twice.
                float meteorVisible = step(.001,meteor.r);
                // The mask only exempts existing scene pixels from fog. Never draw
                // a second colored object over the camera image.
                float3 ray = mul((float3x3)unity_CameraToWorld, normalize(float3(rayXY, -1)));
                float horizon = saturate(1.0 - abs(ray.y) * 2.0);
                float3 air = _FogColor.rgb;
                if (_NightHaze > .5)
                {
                    float2 drift = (_WorldSpaceCameraPos.xz + ray.xz * 64) * .028;
                    float layer = noise(drift + float2(_Time.y * .035,ray.y * 2));
                    air *= .58 + .62*horizon + .20*layer;
                }
                return float4(lerp(lerp(source.rgb,air,amount),source.rgb,saturate(meteorVisible + meteor.g * (1 - meteorVisible) * (1 - .8 * _DustDensity))),source.a);
            }
            ENDCG
        }
    }
    Fallback Off
}
