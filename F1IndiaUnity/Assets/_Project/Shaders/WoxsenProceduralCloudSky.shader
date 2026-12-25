Shader "Woxsen/ProceduralCloudSky"
{
    Properties
    {
        _SkyZenithColor  ("Sky Zenith Color", Color)  = (0.435, 0.627, 0.780, 1)
        _SkyHorizonColor ("Sky Horizon Color", Color) = (0.875, 0.796, 0.702, 1)
        _GroundColor     ("Ground Color", Color)      = (0.620, 0.482, 0.337, 1)
        _SunColor        ("Sun Color", Color)         = (1.000, 0.941, 0.839, 1)
        _CloudColor      ("Cloud Lit Color", Color)   = (0.980, 0.965, 0.935, 1)
        _CloudShadowColor("Cloud Shadow Color", Color)= (0.580, 0.660, 0.750, 1)
        _SunSize         ("Sun Disc Size", Range(0.005, 0.12)) = 0.028
        _SunHalo         ("Sun Halo Intensity", Range(0.0, 2.0)) = 0.42
        _CloudCoverage   ("Cloud Coverage", Range(0.0, 1.0)) = 0.48
        _CloudSpeed      ("Cloud Speed", Range(0.0, 0.1)) = 0.012
        _CloudScale      ("Cloud Scale", Range(0.3, 4.0)) = 1.35
        _NightFactor     ("Night Factor", Range(0.0, 1.0)) = 0.0
        _Exposure        ("Exposure", Range(0.2, 3.0)) = 1.10
        _StormFactor     ("Monsoon Storm Factor", Range(0.0, 1.0)) = 0.0
        _LightningFlash  ("Lightning Flash", Range(0.0, 1.0)) = 0.0
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Background"
            "RenderType" = "Background"
            "PreviewType" = "Skybox"
            "RenderPipeline" = "UniversalPipeline"
        }
        Cull Off
        ZWrite Off

        Pass
        {
            Name "ProceduralCloudSky"

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _SkyZenithColor;
                half4 _SkyHorizonColor;
                half4 _GroundColor;
                half4 _SunColor;
                half4 _CloudColor;
                half4 _CloudShadowColor;
                float _SunSize;
                float _SunHalo;
                float _CloudCoverage;
                float _CloudSpeed;
                float _CloudScale;
                float _NightFactor;
                float _Exposure;
                float _StormFactor;
                float _LightningFlash;
            CBUFFER_END

            // Global cloud shadow offset synced by WoxsenAtmosphereController
            float4 _WoxsenCloudOffset;

            struct Attributes
            {
                float4 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 dirWS      : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            float Hash21(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            float ValueNoise(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                float2 u = f * f * (3.0 - 2.0 * f);
                float a = Hash21(i);
                float b = Hash21(i + float2(1.0, 0.0));
                float c = Hash21(i + float2(0.0, 1.0));
                float d = Hash21(i + float2(1.0, 1.0));
                return lerp(lerp(a, b, u.x), lerp(c, d, u.x), u.y);
            }

            float Fbm(float2 p)
            {
                float sum = 0.0;
                float amp = 0.5;
                float2x2 rot = float2x2(0.80, -0.60, 0.60, 0.80);
                for (int i = 0; i < 4; i++)
                {
                    sum += amp * ValueNoise(p);
                    p = mul(rot, p) * 2.04 + float2(1.7, 9.2);
                    amp *= 0.5;
                }
                return sum;
            }

            Varyings Vert(Attributes input)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                o.dirWS = input.positionOS.xyz;
                return o;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float3 dir = normalize(input.dirWS);
                float3 sunDir = normalize(_MainLightPosition.xyz);

                // Sky Rayleigh vertical gradient + clean horizon glow (vibrant azure from low driving angles!)
                float h = saturate(dir.y);
                float gradT = pow(h, 0.32);
                half3 skyCol = lerp(_SkyHorizonColor.rgb, _SkyZenithColor.rgb, gradT);

                // Ground bounce below horizon
                if (dir.y < 0.0)
                {
                    float gT = saturate(-dir.y * 4.5);
                    skyCol = lerp(_SkyHorizonColor.rgb, _GroundColor.rgb * lerp(1.0, 0.16, _NightFactor), gT);
                }

                // Sun disc & Mie forward halo
                float sunDot = dot(dir, sunDir);
                float sunDisc = smoothstep(cos(_SunSize * 1.18), cos(_SunSize * 0.72), sunDot);
                float sunHalo = pow(saturate(sunDot), 10.0) * _SunHalo + pow(saturate(sunDot), 64.0) * _SunHalo * 1.8;
                float skyMask = smoothstep(-0.04, 0.04, dir.y);
                float sunVis = lerp(1.0, 0.25, _NightFactor);

                // Tight warm horizon belt facing the sun (stronger at golden hour, never muddies daytime blue)
                float horizonBelt = pow(1.0 - h, 7.0) * pow(saturate(sunDot * 0.5 + 0.5), 3.0);
                skyCol += _SunColor.rgb * horizonBelt * 0.22 * (1.0 - _NightFactor * 0.85);
                skyCol += _SunColor.rgb * (sunHalo * 0.55 + sunDisc * 3.8) * skyMask * sunVis;

                // Twinkling procedural starfield for Night preset
                if (_NightFactor > 0.01 && dir.y > 0.02)
                {
                    float2 starUV = dir.xz / (dir.y + 0.35) * 115.0;
                    float2 cell = floor(starUV);
                    float2 gv = frac(starUV) - 0.5;
                    float rnd = Hash21(cell);
                    if (rnd > 0.968)
                    {
                        float d = length(gv);
                        float twinkle = 0.65 + 0.35 * sin(_Time.y * (1.8 + rnd * 5.0) + rnd * 62.8);
                        float star = smoothstep(0.16, 0.0, d) * twinkle;
                        float starMask = smoothstep(0.05, 0.35, dir.y) * _NightFactor;
                        skyCol += half3(0.92, 0.95, 1.0) * (star * starMask * 2.2);
                    }
                }

                // Curved-dome sculpted cumulus + wispy high cirrus clouds (contrast-expanded Fbm!)
                if (dir.y > 0.005 && _CloudCoverage > 0.01)
                {
                    float2 drift = float2(_Time.y * _CloudSpeed, _Time.y * _CloudSpeed * 0.52) + _WoxsenCloudOffset.xy * 0.002;
                    float2 cloudUV = dir.xz / max(dir.y + 0.22, 0.10) * _CloudScale + drift;

                    float base = Fbm(cloudUV);
                    float detail = Fbm(cloudUV * 2.35 - drift * 1.6);
                    float raw = saturate((base * 0.72 + detail * 0.28 - 0.30) / 0.36);

                    float thresh = lerp(0.76, 0.24, saturate(_CloudCoverage + _StormFactor * 0.36));
                    float cloudAlpha = smoothstep(thresh, thresh + lerp(0.22, 0.16, _StormFactor), raw);

                    // High wispy cirrus layer
                    float cirrusN = Fbm(cloudUV * float2(1.2, 2.9) * 0.7 + drift * 0.4);
                    float cirrusRaw = saturate((cirrusN - 0.38) / 0.30);
                    float cirrusAlpha = smoothstep(0.45, 0.85, cirrusRaw) * 0.28 * _CloudCoverage;
                    float combinedAlpha = saturate(cloudAlpha + cirrusAlpha * (1.0 - cloudAlpha * 0.6));

                    // Rich 3D directional cloud lighting (sunlit white/gold tops, cool blue-slate undersides)
                    float2 sunOff = normalize(sunDir.xz + float2(1e-4, 1e-4)) * 0.18;
                    float baseSun = Fbm(cloudUV + sunOff);
                    float detailSun = Fbm((cloudUV + sunOff) * 2.35 - drift * 1.6);
                    float rawTowardSun = saturate((baseSun * 0.72 + detailSun * 0.28 - 0.30) / 0.36);
                    float lightSample = saturate(0.48 + (raw - rawTowardSun) * 2.4 + h * 0.15);
                    float forwardGlow = pow(saturate(sunDot), 6.0) * (1.0 - cloudAlpha * 0.45) * 0.65;

                    half3 cloudCol = lerp(_CloudShadowColor.rgb, _CloudColor.rgb, lightSample);
                    // Brooding monsoon thunderheads + distant sheet-lightning glow
                    half3 stormCol = lerp(half3(0.08, 0.11, 0.16), half3(0.24, 0.29, 0.37), lightSample);
                    cloudCol = lerp(cloudCol, stormCol, _StormFactor);
                    cloudCol += half3(0.76, 0.86, 1.0) * (_LightningFlash * (0.45 + 0.85 * lightSample) * cloudAlpha);
                    cloudCol += _SunColor.rgb * (forwardGlow * sunVis * (1.0 - _StormFactor * 0.8));

                    // Keep towering clouds visible right above the hills & Hyderabad skyline
                    float horizonFade = smoothstep(0.015, 0.14, dir.y);
                    skyCol = lerp(skyCol, cloudCol, combinedAlpha * horizonFade * lerp(0.96, 0.52, _NightFactor));
                }

                return half4(skyCol * _Exposure, 1.0);
            }
            ENDHLSL
        }
    }

    Fallback Off
}
