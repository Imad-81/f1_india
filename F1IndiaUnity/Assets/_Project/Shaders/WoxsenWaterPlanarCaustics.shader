Shader "Woxsen/WaterPlanarCaustics"
{
    Properties
    {
        _ShallowColor("Shallow Color", Color) = (0.30, 0.59, 0.66, 1.0)
        _DeepColor("Deep Color", Color) = (0.10, 0.35, 0.43, 1.0)
        _CausticColor("Caustic Color", Color) = (0.85, 1.0, 0.96, 1.0)
        _SkyTopColor("Sky Top Fallback", Color) = (0.44, 0.63, 0.78, 1.0)
        _SkyHorizonColor("Sky Horizon Fallback", Color) = (0.87, 0.80, 0.70, 1.0)

        [Header(Ripples and Reflection)]
        _WaveSpeed("Wave Speed", Range(0.1, 3.0)) = 0.85
        _WaveScale("Wave Scale", Range(0.05, 2.0)) = 0.48
        _NormalStrength("Ripple Strength", Range(0.0, 0.4)) = 0.085
        _ReflectionDistortion("Reflection Distortion", Range(0.0, 0.12)) = 0.028
        _ReflectionStrength("Reflection Strength", Range(0.0, 1.5)) = 1.0
        _FresnelPower("Fresnel Power", Range(1.0, 8.0)) = 4.2

        [Header(Animated Voronoi Caustics)]
        _CausticScale("Caustic Scale", Range(0.05, 2.0)) = 0.42
        _CausticSpeed("Caustic Speed", Range(0.05, 2.0)) = 0.38
        _CausticPower("Caustic Sharpness", Range(1.5, 8.0)) = 4.0
        _CausticIntensity("Caustic Intensity", Range(0.0, 2.5)) = 0.95
        _CausticDepth("Caustic Parallax Depth", Range(0.0, 3.0)) = 0.95

        [Header(Specular)]
        _SunSpecPower("Sun Specular Power", Range(16.0, 512.0)) = 160.0
        _SunSpecIntensity("Sun Specular Intensity", Range(0.0, 3.0)) = 1.35
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Opaque"
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Geometry+10"
        }
        LOD 300

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            Blend One Zero
            ZWrite On
            Cull Back

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag

            #pragma multi_compile_instancing
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DistanceFog.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _ShallowColor;
                half4 _DeepColor;
                half4 _CausticColor;
                half4 _SkyTopColor;
                half4 _SkyHorizonColor;
                half  _WaveSpeed;
                half  _WaveScale;
                half  _NormalStrength;
                half  _ReflectionDistortion;
                half  _ReflectionStrength;
                half  _FresnelPower;
                half  _CausticScale;
                half  _CausticSpeed;
                half  _CausticPower;
                half  _CausticIntensity;
                half  _CausticDepth;
                half  _SunSpecPower;
                half  _SunSpecIntensity;
            CBUFFER_END

            TEXTURE2D(_WoxsenPlanarReflectionTex);
            SAMPLER(sampler_WoxsenPlanarReflectionTex);
            float _WoxsenPlanarReflectionReady;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS   : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            float2 Hash22(float2 p)
            {
                p = float2(dot(p, float2(127.1, 311.7)), dot(p, float2(269.5, 183.3)));
                return frac(sin(p) * 43758.5453123);
            }

            float VoronoiCausticLayer(float2 uv, float phase)
            {
                float2 g = floor(uv);
                float2 f = frac(uv);
                float minDist = 1.0;
                [unroll]
                for (int y = -1; y <= 1; y++)
                {
                    [unroll]
                    for (int x = -1; x <= 1; x++)
                    {
                        float2 offset = float2((float)x, (float)y);
                        float2 rnd = Hash22(g + offset);
                        float2 pt = 0.5 + 0.42 * sin(phase + 6.28318 * rnd);
                        float2 diff = offset + pt - f;
                        float d = dot(diff, diff);
                        minDist = min(minDist, d);
                    }
                }
                return sqrt(minDist);
            }

            half3 ComputeRippleNormal(float2 xz, float t)
            {
                float2 p = xz * _WaveScale;
                float dHdx = 0.0;
                float dHdz = 0.0;

                float p1 = dot(p, float2(1.0, 0.35)) + t * 1.15;
                float c1 = cos(p1) * 0.45;
                dHdx += c1 * 1.0;  dHdz += c1 * 0.35;

                float p2 = dot(p, float2(-0.55, 0.92)) - t * 0.93;
                float c2 = cos(p2) * 0.35;
                dHdx += c2 * -0.55; dHdz += c2 * 0.92;

                float p3 = dot(p, float2(0.82, -0.78)) * 1.85 + t * 1.55;
                float c3 = cos(p3) * 0.25 * 1.85;
                dHdx += c3 * 0.82; dHdz += c3 * -0.78;

                float p4 = dot(p, float2(-1.15, -0.42)) * 2.4 - t * 1.9;
                float c4 = cos(p4) * 0.16 * 2.4;
                dHdx += c4 * -1.15; dHdz += c4 * -0.42;

                return normalize(half3(-dHdx * _NormalStrength, 1.0, -dHdz * _NormalStrength));
            }

            Varyings Vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                VertexPositionInputs posInputs = GetVertexPositionInputs(input.positionOS.xyz);
                output.positionCS = posInputs.positionCS;
                output.positionWS = posInputs.positionWS;
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float3 viewDirWS = normalize(GetWorldSpaceViewDir(input.positionWS));
                float t = _Time.y * _WaveSpeed;

                half3 nRipple = ComputeRippleNormal(input.positionWS.xz, t);
                half3 N = normalize(lerp(normalize(input.normalWS), nRipple, 0.92));

                float4 shadowCoord = TransformWorldToShadowCoord(input.positionWS, false);
                Light mainLight = GetMainLight(shadowCoord);
                half shadow = mainLight.shadowAttenuation;

                // Dual-layer animated Voronoi caustics with view-refracted parallax offset
                float2 parallaxXZ = input.positionWS.xz - viewDirWS.xz * (_CausticDepth / max(viewDirWS.y, 0.25));
                float ct = _Time.y * _CausticSpeed;
                float v1 = VoronoiCausticLayer(parallaxXZ * _CausticScale + float2(ct * 0.22, -ct * 0.17), ct * 1.15);
                float v2 = VoronoiCausticLayer(parallaxXZ * (_CausticScale * 1.37) + float2(-ct * 0.19, ct * 0.25) + 3.7, ct * 1.45);
                half causticRaw = min(v1, v2);
                half caustic = pow(saturate(causticRaw * 1.12), _CausticPower) * _CausticIntensity;

                // Water body color: shallow turquoise -> deep teal modulated by viewing angle & diffuse sun
                half ndv = saturate(dot(N, viewDirWS));
                half ndl = saturate(dot(N, mainLight.direction));
                half3 waterBase = lerp(_DeepColor.rgb, _ShallowColor.rgb, saturate(0.32 + ndv * 0.55));
                half3 litBody = waterBase * (mainLight.color * lerp(0.45, 1.05, ndl * shadow) + half3(0.24, 0.30, 0.36));
                litBody += caustic * lerp(0.28, 1.0, shadow) * mainLight.color * _CausticColor.rgb;

                // Live Planar Reflection (with clean analytical sky fallback)
                half3 reflDir = reflect(-viewDirWS, N);
                half3 skyFallback = lerp(_SkyHorizonColor.rgb, _SkyTopColor.rgb, saturate(reflDir.y * 1.6));
                half3 reflCol = skyFallback;

                if (_WoxsenPlanarReflectionReady > 0.5)
                {
                    float2 screenUV = GetNormalizedScreenSpaceUV(input.positionCS);
                    float2 distUV = clamp(screenUV + N.xz * _ReflectionDistortion, 0.002, 0.998);
                    half3 planarSample = SAMPLE_TEXTURE2D(_WoxsenPlanarReflectionTex, sampler_WoxsenPlanarReflectionTex, distUV).rgb;
                    reflCol = planarSample * _ReflectionStrength;
                }

                // Schlick Fresnel blend + wave-crest Fresnel rim sheen
                half f0 = 0.04;
                half fresnel = saturate(f0 + (1.0 - f0) * pow(1.0 - ndv, _FresnelPower));
                half3 color = lerp(litBody, reflCol, saturate(0.14 + fresnel * 0.84));

                // Crisp sun specular sparkle across ripples
                half3 H = normalize(mainLight.direction + viewDirWS);
                half spec = pow(saturate(dot(N, H)), _SunSpecPower) * _SunSpecIntensity * shadow;
                color += spec * mainLight.color;

                // Subtle Fresnel sky rim shimmer at grazing angles
                color += pow(1.0 - ndv, 3.2) * 0.14 * _SkyHorizonColor.rgb;

                color = ClampExposed(GetPreExposureMultiplier() * BlendDistanceFog(color, input.positionCS));
                return half4(color, 1.0);
            }
            ENDHLSL
        }

        UsePass "Universal Render Pipeline/Lit/DepthOnly"
        UsePass "Universal Render Pipeline/Lit/DepthNormals"
    }

    FallBack "Universal Render Pipeline/Lit"
}
