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
                float amount = smoothstep(_FogStart, _FogEnd, distanceFromCamera);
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
                return float4(lerp(lerp(source.rgb,_FogColor.rgb,amount),source.rgb,saturate(meteorVisible)),source.a);
            }
            ENDCG
        }
    }
    Fallback Off
}
