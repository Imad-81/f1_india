Shader "Woxsen/FresnelLit"
{
    Properties
    {
        [MainTexture] _BaseMap("Base Map", 2D) = "white" {}
        [MainColor]   _BaseColor("Base Color", Color) = (1, 1, 1, 1)
        _Cutoff("Alpha Cutoff", Range(0.0, 1.0)) = 0.5

        [Normal] _BumpMap("Normal Map", 2D) = "bump" {}
        _BumpScale("Normal Scale", Float) = 1.0

        _MetallicGlossMap("Metallic Gloss Map", 2D) = "white" {}
        _Metallic("Metallic", Range(0.0, 1.0)) = 0.0
        _Smoothness("Smoothness", Range(0.0, 1.0)) = 0.5

        _OcclusionMap("Occlusion Map", 2D) = "white" {}
        _OcclusionStrength("Occlusion Strength", Range(0.0, 1.0)) = 1.0

        [Header(Fresnel Rim Light)]
        _FresnelColor("Fresnel Rim Color", Color) = (0.65, 0.84, 0.97, 1.0)
        _FresnelPower("Fresnel Power", Range(1.0, 8.0)) = 3.4
        _FresnelStrength("Fresnel Strength", Range(0.0, 2.0)) = 0.48

        [Header(Night Window Glow)]
        _NightGlowColor("Night Window Glow Color", Color) = (1.0, 0.88, 0.65, 1.0)
        _NightGlow("Night Window Glow", Range(0.0, 4.0)) = 0.0
        _InteriorDepth("3D Interior Depth", Range(0.0, 1.0)) = 0.65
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
                half   _Cutoff;
                half   _BumpScale;
                half   _Metallic;
                half   _Smoothness;
                half   _OcclusionStrength;
                half4  _FresnelColor;
                half   _FresnelPower;
                half   _FresnelStrength;
                half4  _NightGlowColor;
                half   _NightGlow;
                half   _InteriorDepth;
            CBUFFER_END

            // Global wetness broadcast by WoxsenAtmosphereController
            float _WoxsenWetness;

            float GlassHash21(float2 p)
            {
                p = frac(p * float2(127.1, 311.7));
                p += dot(p, p + 41.3);
                return frac(p.x * p.y);
            }

            // Single-pass analytic ray-box 3D interior parallax mapping for skyscraper & campus glass
            half3 ComputeInteriorRoom(float3 posWS, float3 normalWS, float3 viewDirWS, float nightGlow, half3 glowTint, out half roomLitMask)
            {
                float3 roomSize = float3(4.2, 3.6, 4.2);
                float3 cellId = floor(posWS / roomSize);
                float3 localPos = frac(posWS / roomSize) - 0.5;
                // Choose dominant horizontal facade axis to avoid stretching on angled walls
                bool faceX = abs(normalWS.x) >= abs(normalWS.z);
                float2 uv = faceX ? (localPos.zy + 0.5) : (localPos.xy + 0.5);
                // Invert normal-facing ray into room box
                float3 rayDir = -viewDirWS;
                float2 rd = faceX ? float2(rayDir.z, rayDir.y) : float2(rayDir.x, rayDir.y);
                float depthAxis = faceX ? rayDir.x : rayDir.z;
                float invDepth = 1.0 / max(abs(depthAxis), 0.18);

                float tBack = 0.85 * invDepth;
                float tSideX = ((rd.x >= 0.0 ? 1.0 : 0.0) - uv.x) / (rd.x + (rd.x >= 0.0 ? 1e-4 : -1e-4));
                float tSideY = ((rd.y >= 0.0 ? 1.0 : 0.0) - uv.y) / (rd.y + (rd.y >= 0.0 ? 1e-4 : -1e-4));
                float tMin = min(tBack, min(max(tSideX, 0.0), max(tSideY, 0.0)));
                float2 hitUV = saturate(uv + rd * tMin);

                float rnd = GlassHash21(cellId.xy + cellId.z * 7.13);
                float rnd2 = GlassHash21(cellId.zx * 1.7 + cellId.y * 13.7);
                float litProb = lerp(0.32, 0.58, saturate(nightGlow));
                roomLitMask = step(1.0 - litProb, rnd);

                // Mullion window frame strips
                float mullion = step(0.06, uv.x) * step(uv.x, 0.94) * step(0.10, uv.y) * step(uv.y, 0.90);
                // Ceiling recessed light bar + soft wall depth shading
                float ceilLight = step(0.86, hitUV.y) * smoothstep(0.12, 0.35, hitUV.x) * smoothstep(0.88, 0.65, hitUV.x);
                float isCeiling = step(0.92, hitUV.y);
                float isFloor = step(hitUV.y, 0.12);
                float wallShade = lerp(0.26, 0.62, hitUV.y) * lerp(0.75, 1.0, smoothstep(0.0, 0.25, abs(hitUV.x - 0.5) < 0.48 ? 0.5 : 0.1));

                half3 coolOffice = half3(0.66, 0.84, 1.0);
                half3 warmOffice = glowTint;
                half3 roomTint = lerp(warmOffice, coolOffice, step(0.68, rnd2));

                half3 litCol = roomTint * (wallShade * 0.55 + ceilLight * 1.55 + isCeiling * 0.42 + isFloor * 0.16);
                half3 darkCol = half3(0.04, 0.06, 0.09) * lerp(0.7, 1.25, hitUV.y);
                return lerp(darkCol, litCol, roomLitMask) * mullion;
            }

            TEXTURE2D(_BaseMap);            SAMPLER(sampler_BaseMap);
            TEXTURE2D(_BumpMap);            SAMPLER(sampler_BumpMap);
            TEXTURE2D(_MetallicGlossMap);   SAMPLER(sampler_MetallicGlossMap);
            TEXTURE2D(_OcclusionMap);       SAMPLER(sampler_OcclusionMap);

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

                half4 baseSample = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv);
                half3 albedo = baseSample.rgb * _BaseColor.rgb;
                half wet = saturate(_WoxsenWetness);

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

                // Subtle rain wetness darkening on upward faces & wet clearcoat gloss across buildings/car
                if (wet > 0.01)
                {
                    half upMask = saturate(input.normalWS.y * 0.5 + 0.5);
                    albedo *= lerp(1.0, 0.78, wet * upMask);
                    smoothness = lerp(smoothness, min(0.94, smoothness + 0.28), wet * 0.75);
                }

                half occlusion = 1.0;
                #if defined(_OCCLUSIONMAP)
                    half occSample = SAMPLE_TEXTURE2D(_OcclusionMap, sampler_OcclusionMap, input.uv).g;
                    occlusion = lerp(1.0, occSample, _OcclusionStrength);
                #endif

                SurfaceData surfaceData = (SurfaceData)0;
                surfaceData.albedo = albedo;
                surfaceData.metallic = metallic;
                surfaceData.specular = half3(0.0, 0.0, 0.0);
                surfaceData.smoothness = smoothness;
                surfaceData.normalTS = normalTS;
                surfaceData.occlusion = occlusion;
                surfaceData.emission = half3(0.0, 0.0, 0.0);

                // Single-pass 3D Parallax Interior Mapping for Hyderabad skyscrapers & campus glazing
                float wallMask = saturate(1.0 - abs(input.normalWS.y) * 1.4);
                bool isGlazing = (metallic > 0.35 && _Smoothness > 0.70);
                if ((_NightGlow > 0.001 || isGlazing) && _InteriorDepth > 0.01 && wallMask > 0.2)
                {
                    half3 viewDirWS = GetWorldSpaceNormalizeViewDir(input.positionWS);
                    half roomLit;
                    half3 roomCol = ComputeInteriorRoom(input.positionWS, input.normalWS, viewDirWS, _NightGlow, _NightGlowColor.rgb, roomLit);
                    // Subtle visible 3D room depth in daytime glass; rich glowing offices at Sunset/Night/Monsoon!
                    half dayDepth = isGlazing ? (0.18 * _InteriorDepth * wallMask) : 0.0;
                    surfaceData.albedo = lerp(surfaceData.albedo, surfaceData.albedo * 0.65 + roomCol * 0.45, dayDepth);
                    if (_NightGlow > 0.001)
                        surfaceData.emission = roomCol * (_NightGlow * wallMask * _InteriorDepth * 1.25);
                }
                surfaceData.alpha = 1.0;
                surfaceData.clearCoatMask = wet * 0.35;
                surfaceData.clearCoatSmoothness = 0.90;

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

                // Directional sky/sun-weighted Fresnel Rim Light
                half4 shadowMask = CalculateShadowMask(inputData);
                AmbientOcclusionFactor aoFactor = CreateAmbientOcclusionFactor(inputData, surfaceData, false);
                Light mainLight = GetMainLight(inputData, shadowMask, aoFactor, true, false);

                half ndv = saturate(dot(inputData.normalWS, inputData.viewDirectionWS));
                half skyWeight = saturate(inputData.normalWS.y * 0.5 + 0.55);
                half sunWeight = saturate(dot(inputData.normalWS, mainLight.direction) * 0.35 + 0.65);
                half rim = pow(1.0 - ndv, _FresnelPower) * _FresnelStrength * skyWeight * sunWeight;
                color.rgb += rim * _FresnelColor.rgb * lerp(0.45, 1.0, mainLight.shadowAttenuation);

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
