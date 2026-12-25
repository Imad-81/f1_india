Shader "Woxsen/RoadPBR"
{
    Properties
    {
        [MainTexture] _BaseMap("Base Map", 2D) = "white" {}
        [MainColor]   _BaseColor("Base Color", Color) = (1, 1, 1, 1)

        [Normal] _BumpMap("Normal Map", 2D) = "bump" {}
        _BumpScale("Normal Scale", Float) = 0.9

        _MetallicGlossMap("Metallic Gloss Map", 2D) = "white" {}
        _Metallic("Metallic", Range(0.0, 1.0)) = 0.0
        _Smoothness("Smoothness", Range(0.0, 1.0)) = 0.25

        _OcclusionMap("Occlusion Map", 2D) = "white" {}
        _OcclusionStrength("Occlusion Strength", Range(0.0, 1.0)) = 0.88

        [Header(Road Wear and Wetness)]
        _WheelTrackGloss("Wheel Track Gloss", Range(0.0, 1.0)) = 0.42
        _PuddleScale("Puddle World Scale", Float) = 0.045
        _WetDarken("Wet Albedo Darken", Range(0.2, 1.0)) = 0.62
        _WetReflectionBoost("Wet Reflection Boost", Range(0.0, 2.5)) = 1.45
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Opaque"
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Geometry"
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
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BLENDING
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BOX_PROJECTION
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_ATLAS
            #pragma multi_compile_fragment _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fog

            #pragma shader_feature_local _NORMALMAP
            #pragma shader_feature_local _METALLICSPECGLOSSMAP
            #pragma shader_feature_local _OCCLUSIONMAP

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DistanceFog.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4  _BaseColor;
                half   _BumpScale;
                half   _Metallic;
                half   _Smoothness;
                half   _OcclusionStrength;
                half   _WheelTrackGloss;
                float  _PuddleScale;
                half   _WetDarken;
                half   _WetReflectionBoost;
            CBUFFER_END

            // Global weather state broadcast by WoxsenAtmosphereController
            float _WoxsenWetness;
            float _WoxsenRainIntensity;

            TEXTURE2D(_BaseMap);            SAMPLER(sampler_BaseMap);
            TEXTURE2D(_BumpMap);            SAMPLER(sampler_BumpMap);
            TEXTURE2D(_MetallicGlossMap);   SAMPLER(sampler_MetallicGlossMap);
            TEXTURE2D(_OcclusionMap);       SAMPLER(sampler_OcclusionMap);

            float RoadHash21(float2 p)
            {
                p = frac(p * float2(127.1, 311.7));
                p += dot(p, p + 34.12);
                return frac(p.x * p.y);
            }

            float RoadValueNoise(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                float2 u = f * f * (3.0 - 2.0 * f);
                float a = RoadHash21(i);
                float b = RoadHash21(i + float2(1.0, 0.0));
                float c = RoadHash21(i + float2(0.0, 1.0));
                float d = RoadHash21(i + float2(1.0, 1.0));
                return lerp(lerp(a, b, u.x), lerp(c, d, u.x), u.y);
            }

            float2 ComputeRainRipples(float2 worldXZ, float t)
            {
                float2 grid = worldXZ * 0.68;
                float2 cell = floor(grid);
                float2 gv = frac(grid) - 0.5;
                float rnd = RoadHash21(cell);
                float phase = frac(t * (0.85 + rnd * 0.55) + rnd * 6.283);
                float2 center = (float2(RoadHash21(cell + 3.1), RoadHash21(cell + 7.7)) - 0.5) * 0.45;
                float2 dVec = gv - center;
                float dist = length(dVec);
                float ring = sin((dist - phase * 0.42) * 34.0) * exp(-abs(dist - phase * 0.42) * 18.0) * (1.0 - phase);
                float mask = smoothstep(0.45, 0.12, dist);
                return (dVec / max(dist, 0.02)) * (ring * mask * 0.22);
            }

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float4 tangentOS  : TANGENT;
                float2 uv         : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS  : SV_POSITION;
                float2 uv          : TEXCOORD0;
                float3 positionWS  : TEXCOORD1;
                float3 normalWS    : TEXCOORD2;
                half4  tangentWS   : TEXCOORD3;
                half3  vertexSH    : TEXCOORD4;
                float4 shadowCoord : TEXCOORD5;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                VertexPositionInputs posInputs = GetVertexPositionInputs(input.positionOS.xyz);
                VertexNormalInputs nrmInputs = GetVertexNormalInputs(input.normalOS, input.tangentOS);

                output.positionCS = posInputs.positionCS;
                output.positionWS = posInputs.positionWS;
                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                output.normalWS = nrmInputs.normalWS;

                real sign = input.tangentOS.w * GetOddNegativeScale();
                output.tangentWS = half4(nrmInputs.tangentWS.xyz, sign);

                half3 viewDirWS = GetWorldSpaceNormalizeViewDir(posInputs.positionWS);
                output.vertexSH = SampleProbeSHVertex(posInputs.positionWS, nrmInputs.normalWS, viewDirWS);

                #if defined(REQUIRES_VERTEX_SHADOW_COORD_INTERPOLATOR)
                    output.shadowCoord = GetShadowCoord(posInputs, false);
                #endif

                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float2 wXZ = input.positionWS.xz;
                half4 baseSample = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv);
                half3 albedo = baseSample.rgb * _BaseColor.rgb;

                // Subtle world-space macro bitumen variation so long avenues never tile visibly
                float macro = RoadValueNoise(wXZ * 0.032) * 0.65 + RoadValueNoise(wXZ * 0.14) * 0.35;
                albedo *= lerp(0.88, 1.12, macro);

                half3 normalTS = half3(0.0, 0.0, 1.0);
                #if defined(_NORMALMAP)
                    half4 nrmSample = SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, input.uv);
                    normalTS = UnpackNormalScale(nrmSample, _BumpScale);
                #endif

                half metallic = _Metallic;
                half smoothness = _Smoothness;
                #if defined(_METALLICSPECGLOSSMAP)
                    half4 mg = SAMPLE_TEXTURE2D(_MetallicGlossMap, sampler_MetallicGlossMap, input.uv);
                    metallic = mg.r;
                    smoothness = mg.a * _Smoothness;
                #endif

                half occlusion = 1.0;
                #if defined(_OCCLUSIONMAP)
                    half occSample = SAMPLE_TEXTURE2D(_OcclusionMap, sampler_OcclusionMap, input.uv).g;
                    occlusion = lerp(1.0, occSample, _OcclusionStrength);
                #endif

                // Subtle worn dual-wheel-rut polish vs matte road shoulders
                float rutX = pow(abs(sin(wXZ.y * 0.55)), 2.0);
                float rutZ = pow(abs(sin(wXZ.x * 0.55)), 2.0);
                float rutMask = saturate(max(rutX, rutZ) * 0.65);
                smoothness = lerp(max(smoothness, 0.14), max(smoothness, _WheelTrackGloss), rutMask * 0.55);

                // Wetness & dynamic puddles (GTA 6 damp/post-rain asphalt!)
                float wet = saturate(_WoxsenWetness);
                float puddleMask = 0.0;
                if (wet > 0.01)
                {
                    float pNoise = RoadValueNoise(wXZ * _PuddleScale) * 0.68 + RoadValueNoise(wXZ * (_PuddleScale * 2.7)) * 0.32;
                    puddleMask = smoothstep(0.56 - wet * 0.30, 0.78 - wet * 0.22, pNoise) * wet;

                    // Darken soaked bitumen & push puddle surfaces to mirror smoothness
                    albedo *= lerp(1.0, _WetDarken, saturate(wet * 0.85 + puddleMask * 0.35));
                    smoothness = lerp(smoothness, 0.76, wet * 0.82);
                    smoothness = lerp(smoothness, 0.96, puddleMask);

                    // Flatten aggregate bump inside standing puddles; inject animated raindrop ripples!
                    normalTS.xy *= lerp(1.0, 0.12, puddleMask);
                    if (_WoxsenRainIntensity > 0.05)
                    {
                        float2 ripple = ComputeRainRipples(wXZ, _Time.y);
                        normalTS.xy += ripple * (_WoxsenRainIntensity * (0.28 + 0.72 * puddleMask));
                    }
                    normalTS = normalize(normalTS);
                }

                SurfaceData surfaceData = (SurfaceData)0;
                surfaceData.albedo = albedo;
                surfaceData.metallic = metallic;
                surfaceData.specular = half3(0.0, 0.0, 0.0);
                surfaceData.smoothness = smoothness;
                surfaceData.normalTS = normalTS;
                surfaceData.occlusion = occlusion;
                surfaceData.emission = half3(0.0, 0.0, 0.0);
                surfaceData.alpha = 1.0;
                surfaceData.clearCoatMask = puddleMask * 0.85;
                surfaceData.clearCoatSmoothness = 0.96;

                InputData inputData = (InputData)0;
                inputData.positionWS = input.positionWS;
                inputData.positionCS = input.positionCS;
                inputData.viewDirectionWS = GetWorldSpaceNormalizeViewDir(input.positionWS);
                #if defined(_NORMALMAP)
                    float sgn = input.tangentWS.w;
                    float3 bitangent = sgn * cross(input.normalWS.xyz, input.tangentWS.xyz);
                    half3x3 tbn = half3x3(input.tangentWS.xyz, bitangent.xyz, input.normalWS.xyz);
                    inputData.tangentToWorld = tbn;
                    inputData.normalWS = NormalizeNormalPerPixel(TransformTangentToWorld(normalTS, tbn), true);
                #else
                    inputData.normalWS = NormalizeNormalPerPixel(input.normalWS, false);
                #endif
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);

                #if defined(REQUIRES_VERTEX_SHADOW_COORD_INTERPOLATOR)
                    inputData.shadowCoord = input.shadowCoord;
                #else
                    inputData.shadowCoord = TransformWorldToShadowCoord(inputData.positionWS, false);
                #endif

                GIParams giParams = (GIParams)0;
                giParams.vertexSH = input.vertexSH;
                giParams.positionWS = inputData.positionWS;
                giParams.normalWS = inputData.normalWS;
                giParams.viewDirWS = inputData.viewDirectionWS;
                giParams.positionSS = input.positionCS.xy;
                giParams.isSurfaceTypeTransparent = false;
                InitializeBakedGI(giParams, inputData.bakedGI, inputData.shadowMask);

                inputData.preExposureMultiplier = GetPreExposureMultiplier();

                half4 color = UniversalFragmentPBR(
                    inputData, surfaceData,
                    false, true, false, true, true, false, true);

                // Mirror-wet PBR environment probe + sky cubemap reflection across wet asphalt & puddles
                if (wet > 0.02)
                {
                    float ndv = saturate(dot(inputData.normalWS, inputData.viewDirectionWS));
                    float fresnel = lerp(0.08, 1.0, pow(1.0 - ndv, 3.2));
                    half3 reflDir = reflect(-inputData.viewDirectionWS, inputData.normalWS);
                    half percRough = lerp(0.32, 0.03, saturate(puddleMask * 1.15));
                    half3 envRefl = GlossyEnvironmentReflection(reflDir, inputData.positionWS, percRough, 1.0, inputData.normalizedScreenSpaceUV, true);
                    float reflMask = saturate((wet * 0.38 + puddleMask * 0.78) * fresnel * _WetReflectionBoost);
                    color.rgb += envRefl * reflMask * 0.75;
                }

                color.rgb = ClampExposed(inputData.preExposureMultiplier * BlendDistanceFog(color.rgb, input.positionCS));
                return half4(color.rgb, 1.0);
            }
            ENDHLSL
        }

        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
        UsePass "Universal Render Pipeline/Lit/DepthNormals"
    }

    FallBack "Universal Render Pipeline/Lit"
}
