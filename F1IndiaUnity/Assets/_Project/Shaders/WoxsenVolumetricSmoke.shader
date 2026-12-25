Shader "Woxsen/VolumetricSmoke"
{
    Properties
    {
        _BaseColor   ("Lit Smoke Color", Color)    = (0.86, 0.85, 0.82, 1.0)
        _ShadowColor ("Shadow Smoke Color", Color) = (0.36, 0.42, 0.50, 1.0)
        _NoiseScale  ("Noise Scale", Range(1.0, 8.0)) = 3.2
        _Softness    ("Edge Softness", Range(0.2, 1.5)) = 0.85
        _InvFade     ("Depth Soft Fade", Range(0.1, 4.0)) = 1.2
        _Backscatter ("Sun Backscatter", Range(0.0, 2.0)) = 0.55
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Transparent"
            "RenderType" = "Transparent"
            "IgnoreProjector" = "True"
            "RenderPipeline" = "UniversalPipeline"
        }

        Pass
        {
            Name "VolumetricSmoke"
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half4 _ShadowColor;
                float _NoiseScale;
                float _Softness;
                float _InvFade;
                float _Backscatter;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                half4  color      : COLOR;
                float2 uv         : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half4  color      : COLOR;
                float2 uv         : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                float4 screenPos  : TEXCOORD2;
                float  eyeDepth   : TEXCOORD3;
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

            float Fbm2(float2 p)
            {
                return Noise2D(p) * 0.65 + Noise2D(p * 2.13 + float2(4.7, 9.1)) * 0.35;
            }

            Varyings Vert(Attributes input)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);

                VertexPositionInputs posInputs = GetVertexPositionInputs(input.positionOS.xyz);
                o.positionCS = posInputs.positionCS;
                o.positionWS = posInputs.positionWS;
                o.color = input.color;
                o.uv = input.uv;
                o.screenPos = ComputeScreenPos(posInputs.positionCS);
                o.eyeDepth = -TransformWorldToView(posInputs.positionWS).z;
                return o;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float2 p = input.uv * 2.0 - 1.0;
                float r2 = dot(p, p);
                if (r2 > 1.0) return half4(0.0, 0.0, 0.0, 0.0);
                float radial = sqrt(r2);

                // Billowing animated procedural puff noise eroding the silhouette
                float t = _Time.y * 0.45;
                float2 nUV = p * _NoiseScale + float2(t, -t * 0.65) + input.positionWS.xz * 0.08;
                float nC = Fbm2(nUV);
                float nX = Fbm2(nUV + float2(0.22, 0.0)) - nC;
                float nY = Fbm2(nUV + float2(0.0, 0.22)) - nC;

                float edge = 1.0 - radial;
                float puffMask = smoothstep(0.0, _Softness * 0.65, edge + (nC - 0.5) * 0.55);
                if (puffMask <= 0.002) return half4(0.0, 0.0, 0.0, 0.0);

                // Soft depth intersection fade so smoke never clips sharply against asphalt/car
                float2 screenUV = input.screenPos.xy / max(input.screenPos.w, 1e-4);
                float sceneRaw = SampleSceneDepth(screenUV);
                float sceneEye = LinearEyeDepth(sceneRaw, _ZBufferParams);
                float depthFade = saturate((sceneEye - input.eyeDepth) * _InvFade);

                // Synthesize 3D volumetric puff normal in view space -> world space
                float z = sqrt(saturate(1.0 - r2));
                float3 nVS = normalize(float3(p.x * 0.90 - nX * 1.4, p.y * 0.90 - nY * 1.4, z));
                float3 nWS = normalize(mul((float3x3)UNITY_MATRIX_I_V, nVS));

                Light mainLight = GetMainLight();
                float3 viewDirWS = normalize(GetCameraPositionWS() - input.positionWS);
                float ndl = dot(nWS, mainLight.direction);
                float wrap = smoothstep(-0.35, 0.85, ndl);
                float back = pow(saturate(dot(-viewDirWS, mainLight.direction)), 3.0) * _Backscatter * (1.0 - radial * 0.5);

                half3 litCol = _BaseColor.rgb * mainLight.color;
                half3 shdCol = _ShadowColor.rgb;
                half3 puffCol = lerp(shdCol, litCol, wrap) * input.color.rgb;
                puffCol += mainLight.color * (back * input.color.rgb);

                half finalAlpha = puffMask * depthFade * input.color.a;
                return half4(puffCol, finalAlpha);
            }
            ENDHLSL
        }
    }

    Fallback Off
}
