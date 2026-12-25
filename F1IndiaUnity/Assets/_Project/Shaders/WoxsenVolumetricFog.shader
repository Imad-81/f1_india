Shader "Woxsen/VolumetricFog"
{
    Properties
    {
        _FogAmbientColor ("Ambient Fog Color", Color) = (0.545, 0.659, 0.769, 1)
        _FogScatterColor ("Sun Scatter Color", Color) = (1.0, 0.878, 0.659, 1)
        _FogDensity ("Base Fog Density", Range(0.0, 0.02)) = 0.0014
        _HeightFalloff ("Height Falloff", Range(0.005, 0.2)) = 0.036
        _BaseHeight ("Base Height (m)", Float) = -6.0
        _MaxDistance ("Volumetric Raymarch Distance", Range(60.0, 600.0)) = 400.0
        _FarHazeDensity ("Far Mountain Haze Density", Range(0.0, 0.003)) = 0.00052
        _MaxFogOpacity ("Max Fog Opacity", Range(0.1, 0.95)) = 0.62
        _Anisotropy ("Mie Anisotropy (g)", Range(0.0, 0.92)) = 0.72
        _ScatterIntensity ("Sun Shaft Intensity", Range(0.0, 5.0)) = 0.58
        _AmbientIntensity ("Ambient Mist Intensity", Range(0.0, 2.5)) = 0.62
        _NoiseScale ("Noise World Scale", Range(0.002, 0.08)) = 0.014
        _NoiseStrength ("Noise Contrast", Range(0.0, 1.0)) = 0.50
        _StepCount ("Raymarch Steps", Range(8.0, 24.0)) = 16.0
        _SkyScatterScale ("Horizon Sky Shaft Scale", Range(0.0, 1.0)) = 0.24
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Opaque"
            "RenderPipeline" = "UniversalPipeline"
        }

        Pass
        {
            Name "WoxsenVolumetricFog"
            ZWrite Off
            Cull Off
            ZTest Always

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag

            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _FogAmbientColor;
                half4 _FogScatterColor;
                float _FogDensity;
                float _HeightFalloff;
                float _BaseHeight;
                float _MaxDistance;
                float _FarHazeDensity;
                float _MaxFogOpacity;
                float _Anisotropy;
                float _ScatterIntensity;
                float _AmbientIntensity;
                float _NoiseScale;
                float _NoiseStrength;
                float _StepCount;
                float _SkyScatterScale;
            CBUFFER_END

            // Global cloud shadow offset synced by WoxsenAtmosphereController
            float4 _WoxsenCloudOffset;

            // Interleaved Gradient Noise (Jimenez) for banding-free raymarch jitter
            float InterleavedGradientNoise(float2 pixelPos)
            {
                return frac(52.9829189 * frac(dot(pixelPos, float2(0.06711056, 0.00583715))));
            }

            // Henyey-Greenstein Mie phase function
            float HenyeyGreenstein(float cosTheta, float g)
            {
                float g2 = g * g;
                float denom = max(1.0 + g2 - 2.0 * g * cosTheta, 0.001);
                return (1.0 - g2) / (4.0 * PI * denom * sqrt(denom));
            }

            // Lightweight drifting 3D-trig wisp noise (no texture taps inside raymarch loop)
            float FogWispNoise(float3 posWS)
            {
                float t = _Time.y * 0.25;
                float3 p = posWS * _NoiseScale;
                float w1 = sin(p.x * 1.15 + t) * cos(p.z * 0.95 - t * 0.7) * sin(p.y * 1.6 + 0.5);
                float w2 = sin(p.x * 2.1 - p.z * 1.7 + t * 0.45) * cos(p.y * 2.4 + p.x * 0.8);
                return saturate(0.5 + 0.30 * w1 + 0.20 * w2);
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float2 uv = input.texcoord;
                half4 sceneCol = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv);
                float rawDepth = SampleSceneDepth(uv);

                #if UNITY_REVERSED_Z
                    bool isSky = rawDepth <= 1e-5;
                #else
                    bool isSky = rawDepth >= 1.0 - 1e-5;
                #endif

                float3 camPos = GetCameraPositionWS();
                float3 rayPt = ComputeWorldSpacePosition(uv, 0.5, UNITY_MATRIX_I_VP);
                float3 rayDir = normalize(rayPt - camPos);

                float sceneDist = _MaxDistance;
                float3 worldPos = camPos + rayDir * _MaxDistance;
                if (!isSky)
                {
                    worldPos = ComputeWorldSpacePosition(uv, rawDepth, UNITY_MATRIX_I_VP);
                    sceneDist = length(worldPos - camPos);
                }

                Light mainLight = GetMainLight();
                float3 sunDir = normalize(mainLight.direction);
                float cosTheta = dot(rayDir, sunDir);
                float phase = min(HenyeyGreenstein(cosTheta, _Anisotropy) * (4.0 * PI), 3.2);

                int steps = clamp((int)_StepCount, 8, 24);
                float marchDist = min(sceneDist, _MaxDistance);
                float stepLen = marchDist / (float)steps;
                float jitter = InterleavedGradientNoise(input.positionCS.xy);

                float transmittance = 1.0;
                float3 accumLight = 0.0;

                [loop]
                for (int i = 0; i < 24; i++)
                {
                    if (i >= steps) break;

                    float dist = ((float)i + jitter) * stepLen;
                    float3 samplePos = camPos + rayDir * dist;

                    float heightFactor = exp(-max(0.0, samplePos.y - _BaseHeight) * _HeightFalloff);
                    float wisp = lerp(1.0, FogWispNoise(samplePos) * 1.35 + 0.35, _NoiseStrength);
                    float density = _FogDensity * heightFactor * wisp;

                    // Sample 3D cascade shadowmap directly (true bypasses screen-space shadow branch)
                    float4 shadowCoord = TransformWorldToShadowCoord(samplePos, true);
                    half shadowAtten = SampleMainLightRealtimeShadow(shadowCoord, true);
                    // Gentle drifting overhead-cloud modulation across sunlit volumetric beams
                    float cWave = 0.82 + 0.18 * sin((samplePos.x + _WoxsenCloudOffset.x) * 0.014) * cos((samplePos.z + _WoxsenCloudOffset.y) * 0.014);
                    shadowAtten *= cWave;

                    float3 ambientTerm = _FogAmbientColor.rgb * (_AmbientIntensity * lerp(0.28, 1.0, shadowAtten));
                    float3 scatterTerm = _FogScatterColor.rgb * mainLight.color * (phase * _ScatterIntensity * shadowAtten);
                    float3 inScatter = ambientTerm + scatterTerm;

                    float stepTrans = exp(-density * stepLen);
                    accumLight += transmittance * inScatter * (1.0 - stepTrans);
                    transmittance *= stepTrans;
                }

                if (!isSky && sceneDist > _MaxDistance)
                {
                    float farDist = sceneDist - _MaxDistance;
                    float farHeight = exp(-max(0.0, worldPos.y - _BaseHeight) * (_HeightFalloff * 0.55));
                    float farOpticalDepth = farDist * _FarHazeDensity * lerp(0.35, 1.0, farHeight);
                    float farTrans = exp(-farOpticalDepth);

                    float3 farColor = _FogAmbientColor.rgb * _AmbientIntensity
                                    + _FogScatterColor.rgb * mainLight.color * (min(phase, 2.2) * _ScatterIntensity * 0.38);

                    accumLight += transmittance * farColor * (1.0 - farTrans);
                    transmittance *= farTrans;
                }
                else if (isSky)
                {
                    float horizonMask = _SkyScatterScale * pow(saturate(1.0 - max(rayDir.y, 0.0) * 4.0), 2.2);
                    accumLight *= horizonMask;
                    transmittance = lerp(1.0, transmittance, horizonMask);
                }

                float minTrans = 1.0 - _MaxFogOpacity;
                if (transmittance < minTrans)
                {
                    float maxScatterScale = (1.0 - minTrans) / max(1.0 - transmittance, 1e-4);
                    accumLight *= maxScatterScale;
                    transmittance = minTrans;
                }

                return half4(sceneCol.rgb * transmittance + accumLight, sceneCol.a);
            }
            ENDHLSL
        }
    }

    Fallback Off
}
