Shader "Woxsen/TerrainDetail"
{
    Properties
    {
        [MainTexture] _BaseMap("Ground Detail Albedo", 2D) = "white" {}
        [MainColor]   _BaseColor("Base Color Tint", Color) = (1, 1, 1, 1)

        [Normal] _BumpMap("Ground Detail Normal", 2D) = "bump" {}
        _BumpScale("Normal Scale", Float) = 0.65

        _MetallicGlossMap("Metallic Gloss Map", 2D) = "white" {}
        _Metallic("Metallic", Range(0.0, 1.0)) = 0.0
        _Smoothness("Smoothness", Range(0.0, 1.0)) = 0.18

        _DetailScale("World Detail Tiling", Range(0.01, 0.5)) = 0.085
        _MacroBreakup("Macro Breakup Strength", Range(0.0, 0.35)) = 0.12

        [Header(Deccan Rock Strata)]
        _RockColor("Granite Rock Color", Color) = (0.490, 0.475, 0.443, 1.0)
        _RockStrataScale("Strata Frequency", Range(0.1, 3.0)) = 0.85

        [Header(Fresnel Rim)]
        _FresnelColor("Fresnel Sheen Color", Color) = (1.0, 0.90, 0.70, 1.0)
        _FresnelPower("Fresnel Power", Range(1.0, 8.0)) = 4.2
        _FresnelStrength("Fresnel Strength", Range(0.0, 1.0)) = 0.12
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
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #pragma multi_compile_fog

            #pragma shader_feature_local _NORMALMAP
            #pragma shader_feature_local _SPECGLOSSMAP

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DistanceFog.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4  _BaseColor;
                half   _BumpScale;
                half   _Metallic;
                half   _Smoothness;
                float  _DetailScale;
                half   _MacroBreakup;
                half4  _RockColor;
                float  _RockStrataScale;
                half4  _FresnelColor;
                half   _FresnelPower;
                half   _FresnelStrength;
            CBUFFER_END

            TEXTURE2D(_BaseMap);          SAMPLER(sampler_BaseMap);
            TEXTURE2D(_BumpMap);          SAMPLER(sampler_BumpMap);
            TEXTURE2D(_MetallicGlossMap); SAMPLER(sampler_MetallicGlossMap);

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float4 tangentOS  : TANGENT;
                float4 color      : COLOR;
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
                half4  color       : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            float Hash21(float2 p)
            {
                p = frac(p * float2(127.1, 311.7));
                p += dot(p, p + 34.5);
                return frac(p.x * p.y);
            }

            float Noise2D(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                float2 u = f * f * (3.0 - 2.0 * f);
                return lerp(
                    lerp(Hash21(i), Hash21(i + float2(1.0, 0.0)), u.x),
                    lerp(Hash21(i + float2(0.0, 1.0)), Hash21(i + float2(1.0, 1.0)), u.x),
                    u.y);
            }

            Varyings Vert(Attributes input)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);

                VertexPositionInputs posInputs = GetVertexPositionInputs(input.positionOS.xyz);
                VertexNormalInputs nrmInputs = GetVertexNormalInputs(input.normalOS, input.tangentOS);

                o.positionCS = posInputs.positionCS;
                o.positionWS = posInputs.positionWS;
                o.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                o.normalWS = nrmInputs.normalWS;
                real sign = input.tangentOS.w * GetOddNegativeScale();
                o.tangentWS = half4(nrmInputs.tangentWS.xyz, sign);
                o.color = input.color;

                half3 viewDirWS = GetWorldSpaceNormalizeViewDir(posInputs.positionWS);
                o.vertexSH = SampleProbeSHVertex(posInputs.positionWS, nrmInputs.normalWS, viewDirWS);

                #if defined(REQUIRES_VERTEX_SHADOW_COORD_INTERPOLATOR)
                    o.shadowCoord = GetShadowCoord(posInputs, false);
                #endif

                return o;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float3 posWS = input.positionWS;
                float3 geomN = normalize(input.normalWS);
                float distCam = length(GetCameraPositionWS() - posWS);

                // World-space micro detail UV + dual-scale macro breakup
                float2 detailUV = posWS.xz * _DetailScale;
                float macro1 = Noise2D(posWS.xz * 0.018);
                float macro2 = Noise2D(posWS.xz * 0.065 + float2(11.3, 4.7));
                float macro = (macro1 * 0.65 + macro2 * 0.35) * 2.0 - 1.0;

                float distFade = saturate(1.0 - (distCam - 180.0) / 420.0);
                half3 detailSample = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, detailUV).rgb;
                half3 detailMod = lerp(half3(1.0, 1.0, 1.0), detailSample * 1.12, 0.45 * distFade + 0.18);

                half3 baseAlbedo = input.color.rgb * _BaseColor.rgb * detailMod;
                baseAlbedo *= (1.0 + macro * _MacroBreakup);

                // Triplanar Deccan granite rock strata on steep mountain slopes
                float slopeMask = smoothstep(0.92, 0.78, geomN.y);
                float heightMask = smoothstep(8.0, 26.0, posWS.y);
                float rockMask = slopeMask * heightMask;

                half smoothness = saturate(_Smoothness + macro * 0.05);
                if (rockMask > 0.005)
                {
                    float strataNoise = Noise2D(posWS.xz * 0.032 + float2(3.1, 7.9));
                    float band = sin(posWS.y * _RockStrataScale + strataNoise * 3.2) * 0.5 + 0.5;
                    half3 rockCol = _RockColor.rgb * lerp(0.76, 1.18, band) * lerp(0.90, 1.10, strataNoise);
                    // Side triplanar projection grain for cliffs
                    float2 triUV = (abs(geomN.x) > abs(geomN.z)) ? posWS.zy * _DetailScale * 0.65 : posWS.xy * _DetailScale * 0.65;
                    half3 rockGrain = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, triUV).rgb;
                    rockCol *= lerp(0.88, 1.15, rockGrain.g);
                    baseAlbedo = lerp(baseAlbedo, rockCol, rockMask * 0.88);
                    smoothness = lerp(smoothness, 0.24, rockMask);
                }

                half3 normalTS = half3(0.0, 0.0, 1.0);
                #if defined(_NORMALMAP)
                    half4 nrmSample = SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, detailUV);
                    normalTS = UnpackNormalScale(nrmSample, _BumpScale * (0.45 + 0.55 * distFade));
                #endif

                #if defined(_SPECGLOSSMAP)
                    half mgSmooth = SAMPLE_TEXTURE2D(_MetallicGlossMap, sampler_MetallicGlossMap, detailUV).a;
                    smoothness = lerp(smoothness, mgSmooth * _Smoothness, 0.35 * distFade);
                #endif

                SurfaceData surfaceData = (SurfaceData)0;
                surfaceData.albedo = baseAlbedo;
                surfaceData.metallic = _Metallic;
                surfaceData.specular = half3(0.0, 0.0, 0.0);
                surfaceData.smoothness = smoothness;
                surfaceData.normalTS = normalTS;
                surfaceData.occlusion = lerp(0.88, 1.0, saturate(macro1 * 0.8 + 0.2));
                surfaceData.emission = half3(0.0, 0.0, 0.0);
                surfaceData.alpha = 1.0;

                InputData inputData = (InputData)0;
                inputData.positionWS = posWS;
                inputData.positionCS = input.positionCS;
                inputData.viewDirectionWS = GetWorldSpaceNormalizeViewDir(posWS);
                #if defined(_NORMALMAP)
                    float sgn = input.tangentWS.w;
                    float3 bitangent = sgn * cross(geomN, input.tangentWS.xyz);
                    half3x3 tbn = half3x3(input.tangentWS.xyz, bitangent.xyz, geomN);
                    inputData.tangentToWorld = tbn;
                    inputData.normalWS = NormalizeNormalPerPixel(TransformTangentToWorld(normalTS, tbn), true);
                #else
                    inputData.normalWS = NormalizeNormalPerPixel(geomN, false);
                #endif
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);

                #if defined(REQUIRES_VERTEX_SHADOW_COORD_INTERPOLATOR)
                    inputData.shadowCoord = input.shadowCoord;
                #else
                    inputData.shadowCoord = TransformWorldToShadowCoord(posWS, false);
                #endif

                GIParams giParams = (GIParams)0;
                giParams.vertexSH = input.vertexSH;
                giParams.positionWS = posWS;
                giParams.normalWS = inputData.normalWS;
                giParams.viewDirWS = inputData.viewDirectionWS;
                giParams.positionSS = input.positionCS.xy;
                giParams.isSurfaceTypeTransparent = false;
                InitializeBakedGI(giParams, inputData.bakedGI, inputData.shadowMask);

                inputData.preExposureMultiplier = GetPreExposureMultiplier();

                half4 color = UniversalFragmentPBR(
                    inputData, surfaceData,
                    false, true, false, false, true, false, true);

                // Subtle sunlit Fresnel rim sheen on grass & rocky slopes
                half ndv = saturate(dot(inputData.normalWS, inputData.viewDirectionWS));
                half rim = pow(1.0 - ndv, _FresnelPower) * _FresnelStrength * saturate(geomN.y);
                color.rgb += rim * _FresnelColor.rgb;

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
