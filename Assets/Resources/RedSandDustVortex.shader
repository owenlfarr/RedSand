Shader "RedSand/Convective Dust Vortex"
{
    SubShader
    {
        Tags { "Queue"="Transparent-2" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Cull Front
        ZWrite Off
        ZTest Always
        Blend One OneMinusSrcAlpha

        Pass
        {
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            UNITY_DECLARE_DEPTH_TEXTURE(_CameraDepthTexture);
            float4 _VortexBase;
            float _VortexTime;
            float4 _BeamOrigin;
            float4 _BeamDirection;

            struct Fragment
            {
                float4 position : SV_POSITION;
                float3 world : TEXCOORD0;
                float4 screen : TEXCOORD1;
            };

            Fragment vert(appdata_base input)
            {
                Fragment output;
                output.position = UnityObjectToClipPos(input.vertex);
                output.world = mul(unity_ObjectToWorld, input.vertex).xyz;
                output.screen = ComputeScreenPos(output.position);
                return output;
            }

            float hash(float3 p)
            {
                p = frac(p * float3(.1031, .1030, .0973));
                p += dot(p, p.yxz + 33.33);
                return frac((p.x + p.y) * p.z);
            }

            float noise(float3 p)
            {
                float3 cell = floor(p);
                float3 f = frac(p);
                f = f * f * (3 - 2 * f);
                return lerp(
                    lerp(lerp(hash(cell), hash(cell + float3(1,0,0)), f.x),
                         lerp(hash(cell + float3(0,1,0)), hash(cell + float3(1,1,0)), f.x), f.y),
                    lerp(lerp(hash(cell + float3(0,0,1)), hash(cell + float3(1,0,1)), f.x),
                         lerp(hash(cell + float3(0,1,1)), hash(cell + float3(1,1,1)), f.x), f.y), f.z);
            }

            float4 frag(Fragment input) : SV_Target
            {
                float3 origin = _WorldSpaceCameraPos - _VortexBase.xyz;
                float3 ray = normalize(input.world - _WorldSpaceCameraPos);
                float3 inv = rcp(ray + float3(ray.x >= 0 ? .00001 : -.00001,
                    ray.y >= 0 ? .00001 : -.00001, ray.z >= 0 ? .00001 : -.00001));
                float3 a = (float3(-42, 0, -42) - origin) * inv;
                float3 b = (float3(42, 70, 42) - origin) * inv;
                float3 entry = min(a, b);
                float3 exit = max(a, b);
                float near = max(0, max(entry.x, max(entry.y, entry.z)));
                float far = min(exit.x, min(exit.y, exit.z));
                float depth = LinearEyeDepth(SAMPLE_DEPTH_TEXTURE_PROJ(_CameraDepthTexture, UNITY_PROJ_COORD(input.screen)));
                float forward = -mul((float3x3)UNITY_MATRIX_V, ray).z;
                far = min(far, depth / max(.001, forward));
                if (far <= near) return 0;

                const int Steps = 34;
                float stepSize = (far - near) / Steps;
                float jitter = hash(float3(input.position.xy, 1));
                float4 result = 0;
                for (int i = 0; i < Steps; i++)
                {
                    float3 p = origin + ray * (near + (i + jitter) * stepSize);
                    float h = saturate(p.y / 68);
                    float2 curve = float2(10 * h * h, -5 * h * h);
                    float2 radial = p.xz - curve;
                    float distanceFromCore = length(radial);
                    float radius = 4.0 + 22 * pow(h, 1.68);
                    float skirt = exp(-p.y * .43) * (1 - smoothstep(13, 33, distanceFromCore)) *
                        smoothstep(2, 9, distanceFromCore);
                    if (distanceFromCore > radius + 6 && skirt < .025) continue;

                    float angle = atan2(radial.y, radial.x);
                    float t = _VortexTime;
                    float turn = t * 1.4;
                    float2 spun = mul(float2x2(cos(turn), -sin(turn), sin(turn), cos(turn)), radial);
                    float turbulence = noise(float3(spun * .20, p.y * .16 - t * .65));
                    float fine = noise(float3(spun * .60, p.y * .42 - t * 1.05));
                    float rim = saturate((radius - distanceFromCore + (turbulence - .48) * 8) / 4);
                    float bands = .5 + .5 * sin(angle * 5 + h * 36 - t * 7 + turbulence * 4);
                    float filament = lerp(.29, 1.58, bands) * lerp(.32, 1.48, fine);
                    float ceiling = 1 - smoothstep(.76, 1, h);
                    float groundVeil = skirt * smoothstep(.36, .82, turbulence * .72 + fine * .28) * (.25 + bands);
                    float density = (rim * filament * ceiling * .32 + groundVeil * .72) *
                        smoothstep(0, 1.2, p.y);
                    if (density <= .004) continue;

                    float edgeLight = dot(radial / max(.1, distanceFromCore), float2(-.82, -.57)) * .5 + .5;
                    float3 shadow = lerp(float3(.12,.065,.057), float3(.17,.16,.175), h);
                    float3 light = lerp(float3(.88,.49,.29), float3(.59,.51,.48), h);
                    float3 color = lerp(shadow, light, .09 + edgeLight * .38 + bands * .28 + turbulence * .16);
                    if (_BeamOrigin.w > 0)
                    {
                        float3 fromLight = p + _VortexBase.xyz - _BeamOrigin.xyz;
                        float beamDepth = dot(fromLight, _BeamDirection.xyz);
                        float spread = max(.3, beamDepth * _BeamDirection.w);
                        float lit = (1 - saturate(length(fromLight - _BeamDirection.xyz * beamDepth) / spread)) *
                            saturate(1 - beamDepth / _BeamOrigin.w) * step(0, beamDepth);
                        color += float3(.55,.43,.30) * lit;
                    }
                    float alpha = 1 - exp(-density * stepSize);
                    float weight = (1 - result.a) * alpha;
                    result += float4(color * weight, weight);
                    if (result.a > .985) break;
                }
                return result;
            }
            ENDCG
        }
    }
}
