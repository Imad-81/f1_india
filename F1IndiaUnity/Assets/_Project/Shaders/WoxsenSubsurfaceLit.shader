Shader "Woxsen/SubsurfaceLit"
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

        [Header(Subsurface Scattering)]
        _SSSColor("Subsurface Color", Color) = (0.66, 0.84, 0.34, 1.0)
        _SSSDistortion("Normal Distortion", Range(0.0, 1.0)) = 0.45
        _SSSPower("Backscatter Power", Range(1.0, 8.0)) = 2.8
        _SSSScale("Backscatter Scale", Range(0.0, 3.0)) = 1.45
        _SSSWrap("Wrap Diffuse", Range(0.0, 1.0)) = 0.55
        _SSSWrapStrength("Wrap Strength", Range(0.0, 1.5)) = 0.42

        [Header(Fresnel Rim Light)]
        _FresnelColor("Fresnel Rim Color", Color) = (1.0, 0.90, 0.70, 1.0)
        _FresnelPower("Fresnel Power", Range(1.0, 8.0)) = 3.8
        _FresnelStrength("Fresnel Strength", Range(0.0, 1.5)) = 0.28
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
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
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
                half4  _SSSColor;
                half   _SSSDistortion;
                half   _SSSPower;
                half   _SSSScale;
                half   _SSSWrap;
                half   _SSSWrapStrength;
                half4  _FresnelColor;
                half   _FresnelPower;
                half   _FresnelStrength;
            CBUFFER_END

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
                float4 positionCS : SV_POSITION;
                float2 uv         : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                float3 normalWS   : TEXCOORD2;
                half4  tangentWS  : TEXCOORD3;
                half3  vertexSH   : TEXCOORD4;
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

                SurfaceData surfaceData = (SurfaceData)0;
                surfaceData.albedo = albedo;
                surfaceData.metallic = metallic;
                surfaceData.specular = half3(0.0, 0.0, 0.0);
                surfaceData.smoothness = smoothness;
                surfaceData.normalTS = normalTS;
                surfaceData.occlusion = occlusion;
                surfaceData.emission = half3(0.0, 0.0, 0.0);
                surfaceData.alpha = 1.0;
                surfaceData.clearCoatMask = 0.0;
                surfaceData.clearCoatSmoothness = 0.0;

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

                // Full URP 17 PBR lighting (4-cascade soft shadows + SSAO + roughness + AO + SH ambient)
                half4 color = UniversalFragmentPBR(
                    inputData, surfaceData,
                    false, true, false, false, true, false, true);

                // Barré-Brisebois Subsurface Scattering (backlit translucency + soft wrap diffuse)
                half4 shadowMask = CalculateShadowMask(inputData);
                AmbientOcclusionFactor aoFactor = CreateAmbientOcclusionFactor(inputData, surfaceData, false);
                Light mainLight = GetMainLight(inputData, shadowMask, aoFactor, true, false);

                half3 sssLightDir = normalize(mainLight.direction + inputData.normalWS * _SSSDistortion);
                half back = pow(saturate(dot(inputData.viewDirectionWS, -sssLightDir)), _SSSPower) * _SSSScale;

                half ndl = dot(inputData.normalWS, mainLight.direction);
                half wrap = saturate((ndl + _SSSWrap) / (1.0 + _SSSWrap)) - saturate(ndl);

                half thickness = lerp(1.0, surfaceData.occlusion, 0.55);
                half sssShadow = lerp(0.32, 1.0, mainLight.shadowAttenuation);

                color.rgb += (back + wrap * _SSSWrapStrength) * thickness * sssShadow * mainLight.color * _SSSColor.rgb * surfaceData.albedo;

                // Subtle sunlit Fresnel rim sheen on leaf & grass silhouettes
                half ndvRim = saturate(dot(inputData.normalWS, inputData.viewDirectionWS));
                half rim = pow(1.0 - ndvRim, _FresnelPower) * _FresnelStrength * saturate(inputData.normalWS.y * 0.45 + 0.55);
                color.rgb += rim * _FresnelColor.rgb * lerp(0.35, 1.0, mainLight.shadowAttenuation);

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
