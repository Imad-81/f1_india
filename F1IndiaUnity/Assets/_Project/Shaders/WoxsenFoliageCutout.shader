Shader "Woxsen/FoliageCutout"
{
    Properties
    {
        [MainTexture] _BaseMap("Base Map (RGBA Cutout)", 2D) = "white" {}
        [MainColor]   _BaseColor("Base Color Tint", Color) = (1, 1, 1, 1)
        _Cutoff("Alpha Cutoff", Range(0.05, 0.95)) = 0.42

        [Normal] _BumpMap("Normal Map", 2D) = "bump" {}
        _BumpScale("Normal Scale", Float) = 0.85

        _Metallic("Metallic", Range(0.0, 1.0)) = 0.0
        _Smoothness("Smoothness", Range(0.0, 1.0)) = 0.22

        [Header(Subsurface Scattering)]
        _SSSColor("Subsurface Color", Color) = (0.70, 0.88, 0.34, 1.0)
        _SSSDistortion("Normal Distortion", Range(0.0, 1.0)) = 0.48
        _SSSPower("Backscatter Power", Range(1.0, 8.0)) = 2.6
        _SSSScale("Backscatter Scale", Range(0.0, 3.0)) = 1.35
        _SSSWrap("Wrap Diffuse", Range(0.0, 1.0)) = 0.58
        _SSSWrapStrength("Wrap Strength", Range(0.0, 1.5)) = 0.44

        [Header(Wind Sway)]
        _WindStrength("Wind Strength", Range(0.0, 0.35)) = 0.055
        _WindSpeed("Wind Speed", Range(0.0, 4.0)) = 1.45
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "TransparentCutout"
            "Queue" = "AlphaTest"
            "RenderPipeline" = "UniversalPipeline"
        }
        LOD 300

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4  _BaseColor;
            half   _Cutoff;
            half   _BumpScale;
            half   _Metallic;
            half   _Smoothness;
            half4  _SSSColor;
            half   _SSSDistortion;
            half   _SSSPower;
            half   _SSSScale;
            half   _SSSWrap;
            half   _SSSWrapStrength;
            half   _WindStrength;
            half   _WindSpeed;
        CBUFFER_END

        TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
        TEXTURE2D(_BumpMap); SAMPLER(sampler_BumpMap);

        // Global monsoon wind & F1 aerodynamic car wake uniforms
        float4 _WoxsenWindParams; // x=gustMult (1..3.2), y=dirX, z=dirZ, w=rainDamp
        float4 _F1CarWake;        // xyz=carPosWS, w=speedMs

        float3 ApplyFoliageWind(float3 positionOS, float2 uv)
        {
            float3 posWS = TransformObjectToWorld(positionOS);
            float gustMult = max(1.0, _WoxsenWindParams.x);
            float phase = _Time.y * (_WindSpeed * lerp(1.0, 1.85, saturate((gustMult - 1.0) * 0.5))) + posWS.x * 0.31 + posWS.z * 0.27;
            float swayMask = saturate(uv.y * 0.95 + 0.12);
            float gust = sin(phase) * 0.65 + sin(phase * 2.13 + posWS.y * 0.4) * 0.35;
            float amp = _WindStrength * gustMult * swayMask;
            float2 windDir = float2(_WoxsenWindParams.y, _WoxsenWindParams.z);
            if (dot(windDir, windDir) < 0.01) windDir = float2(0.8, 0.6);

            positionOS.x += (gust * amp) + windDir.x * amp * 0.22 * (gustMult - 1.0);
            positionOS.z += (cos(phase * 0.87 + posWS.x * 0.19) * amp * 0.65) + windDir.y * amp * 0.22 * (gustMult - 1.0);

            // Aerodynamic pressure-wave wake bend when F1 car blasts past foliage!
            if (_F1CarWake.w > 8.0)
            {
                float3 toLeaf = posWS - _F1CarWake.xyz;
                float d2 = dot(toLeaf.xz, toLeaf.xz);
                if (d2 < 49.0 && abs(toLeaf.y) < 5.5)
                {
                    float dist = sqrt(max(d2, 0.001));
                    float falloff = saturate(1.0 - dist / 7.0);
                    float spdFactor = saturate(_F1CarWake.w / 35.0);
                    float2 pushXZ = (toLeaf.xz / dist) * (falloff * spdFactor * 0.55 * swayMask);
                    positionOS.x += pushXZ.x;
                    positionOS.z += pushXZ.y;
                }
            }
            return positionOS;
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            Blend One Zero
            ZWrite On
            Cull Off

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

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DistanceFog.hlsl"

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

                float3 displacedOS = ApplyFoliageWind(input.positionOS.xyz, input.uv);
                VertexPositionInputs posInputs = GetVertexPositionInputs(displacedOS);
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

            half4 Frag(Varyings input, FRONT_FACE_TYPE facing : FRONT_FACE_SEMANTIC) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                half4 baseSample = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv);
                clip(baseSample.a - _Cutoff);

                half3 albedo = baseSample.rgb * _BaseColor.rgb;
                half faceSign = IS_FRONT_VFACE(facing, 1.0, -1.0);

                half3 normalTS = half3(0.0, 0.0, 1.0);
                #if defined(_NORMALMAP)
                    half4 nrmSample = SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, input.uv);
                    normalTS = UnpackNormalScale(nrmSample, _BumpScale);
                #endif

                SurfaceData surfaceData = (SurfaceData)0;
                surfaceData.albedo = albedo;
                surfaceData.metallic = _Metallic;
                surfaceData.specular = half3(0.0, 0.0, 0.0);
                surfaceData.smoothness = _Smoothness;
                surfaceData.normalTS = normalTS;
                surfaceData.occlusion = lerp(0.72, 1.0, saturate(input.uv.y * 0.9 + 0.15));
                surfaceData.emission = half3(0.0, 0.0, 0.0);
                surfaceData.alpha = baseSample.a;

                InputData inputData = (InputData)0;
                inputData.positionWS = input.positionWS;
                inputData.positionCS = input.positionCS;
                inputData.viewDirectionWS = GetWorldSpaceNormalizeViewDir(input.positionWS);

                float3 nWS = input.normalWS * faceSign;
                #if defined(_NORMALMAP)
                    float sgn = input.tangentWS.w;
                    float3 bitangent = sgn * cross(input.normalWS.xyz, input.tangentWS.xyz);
                    half3x3 tbn = half3x3(input.tangentWS.xyz, bitangent.xyz, nWS);
                    inputData.tangentToWorld = tbn;
                    inputData.normalWS = NormalizeNormalPerPixel(TransformTangentToWorld(normalTS, tbn), true);
                #else
                    inputData.normalWS = NormalizeNormalPerPixel(nWS, false);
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
                    false, true, false, false, true, false, true);

                // Backlit leaf translucency + wrap diffuse
                half4 shadowMask = CalculateShadowMask(inputData);
                AmbientOcclusionFactor aoFactor = CreateAmbientOcclusionFactor(inputData, surfaceData, false);
                Light mainLight = GetMainLight(inputData, shadowMask, aoFactor, true, false);

                half3 sssLightDir = normalize(mainLight.direction + inputData.normalWS * _SSSDistortion);
                half back = pow(saturate(dot(inputData.viewDirectionWS, -sssLightDir)), _SSSPower) * _SSSScale;
                half ndl = dot(inputData.normalWS, mainLight.direction);
                half wrap = saturate((ndl + _SSSWrap) / (1.0 + _SSSWrap)) - saturate(ndl);
                half sssShadow = lerp(0.35, 1.0, mainLight.shadowAttenuation);

                color.rgb += (back + wrap * _SSSWrapStrength) * sssShadow * mainLight.color * _SSSColor.rgb * surfaceData.albedo;

                color.rgb = ClampExposed(inputData.preExposureMultiplier * BlendDistanceFog(color.rgb, input.positionCS));
                return half4(color.rgb, 1.0);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }

            ZWrite On
            ZTest LEqual
            ColorMask 0
            Cull Off

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex ShadowVert
            #pragma fragment ShadowFrag
            #pragma multi_compile_instancing
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            float3 _LightDirection;
            float3 _LightPosition;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float2 uv         : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv         : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings ShadowVert(Attributes input)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, o);
                float3 displacedOS = ApplyFoliageWind(input.positionOS.xyz, input.uv);
                float3 posWS = TransformObjectToWorld(displacedOS);
                float3 nrmWS = TransformObjectToWorldNormal(input.normalOS);
                #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                    float3 lightDirWS = normalize(_LightPosition - posWS);
                #else
                    float3 lightDirWS = _LightDirection;
                #endif
                float4 posCS = TransformWorldToHClip(ApplyShadowBias(posWS, nrmWS, lightDirWS));
                #if UNITY_REVERSED_Z
                    posCS.z = min(posCS.z, UNITY_NEAR_CLIP_VALUE);
                #else
                    posCS.z = max(posCS.z, UNITY_NEAR_CLIP_VALUE);
                #endif
                o.positionCS = posCS;
                o.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                return o;
            }

            half4 ShadowFrag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                half alpha = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv).a;
                clip(alpha - _Cutoff);
                return 0;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }

            ZWrite On
            ColorMask R
            Cull Off

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex DepthVert
            #pragma fragment DepthFrag
            #pragma multi_compile_instancing

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv         : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv         : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings DepthVert(Attributes input)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, o);
                float3 displacedOS = ApplyFoliageWind(input.positionOS.xyz, input.uv);
                o.positionCS = TransformObjectToHClip(displacedOS);
                o.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                return o;
            }

            half DepthFrag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                half alpha = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv).a;
                clip(alpha - _Cutoff);
                return input.positionCS.z;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }

            ZWrite On
            Cull Off

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex DepthNrmVert
            #pragma fragment DepthNrmFrag
            #pragma multi_compile_instancing

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float2 uv         : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 normalWS   : TEXCOORD0;
                float2 uv         : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings DepthNrmVert(Attributes input)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, o);
                float3 displacedOS = ApplyFoliageWind(input.positionOS.xyz, input.uv);
                o.positionCS = TransformObjectToHClip(displacedOS);
                o.normalWS = TransformObjectToWorldNormal(input.normalOS);
                o.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                return o;
            }

            half4 DepthNrmFrag(Varyings input, FRONT_FACE_TYPE facing : FRONT_FACE_SEMANTIC) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                half alpha = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv).a;
                clip(alpha - _Cutoff);
                half sign = IS_FRONT_VFACE(facing, 1.0, -1.0);
                return half4(NormalizeNormalPerPixel(input.normalWS * sign), 0.0);
            }
            ENDHLSL
        }
    }

    FallBack "Universal Render Pipeline/Lit"
}
