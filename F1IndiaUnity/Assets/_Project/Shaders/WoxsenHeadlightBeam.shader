Shader "Woxsen/HeadlightBeam"
{
    Properties
    {
        _BeamColor ("Beam Color", Color) = (1.0, 0.96, 0.88, 1.0)
        _Intensity ("Beam Intensity", Range(0.0, 3.0)) = 0.52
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
            Name "HeadlightBeam"
            Blend One One
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _BeamColor;
                half  _Intensity;
            CBUFFER_END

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
                float3 positionWS : TEXCOORD0;
                float3 normalWS   : TEXCOORD1;
                float2 uv         : TEXCOORD2;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes input)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                VertexPositionInputs posInputs = GetVertexPositionInputs(input.positionOS.xyz);
                o.positionCS = posInputs.positionCS;
                o.positionWS = posInputs.positionWS;
                o.normalWS = TransformObjectToWorldNormal(input.normalOS);
                o.uv = input.uv;
                return o;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float3 viewDir = normalize(GetCameraPositionWS() - input.positionWS);
                float3 nWS = normalize(input.normalWS);

                // Soft edge fade + smooth longitudinal decay from lamp lens out to beam tip
                float edgeFade = pow(abs(dot(nWS, viewDir)), 1.8);
                float lenFade = pow(saturate(1.0 - input.uv.y), 2.2) * smoothstep(0.0, 0.12, input.uv.y);
                half alpha = edgeFade * lenFade * _Intensity;
                return half4(_BeamColor.rgb * alpha, alpha);
            }
            ENDHLSL
        }
    }

    Fallback Off
}
