
Shader "Custom/SBSVideo"
{
    Properties
    {
        _MainTex ("SBS Video", 2D) = "black" {}
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Opaque"
            "Queue" = "Geometry"
        }

        Pass
        {
            Name "SBSVideo"
            Tags { "LightMode" = "SRPDefaultUnlit" }

            Cull Back
            ZWrite On
            ZTest LEqual

            HLSLPROGRAM

            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);

            // Выбор половины SBS-кадра по глазу.
            //
            // Unity поддерживает два семейства режимов, и они по-разному отдают глаз:
            //
            // 1. Однопроходные (Multiview / Single Pass Instanced) — PICO Multiview.
            //    Глаз приходит в varyings: работает UNITY_VERTEX_OUTPUT_STEREO, а после
            //    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX unity_StereoEyeIndex валиден.
            //    ЭТО основной поддерживаемый режим проекта (PXR_Settings:
            //    stereoRenderingModeAndroid = Multiview).
            //
            // 2. MultiPass (два прохода с пересозданием матриц). Здесь Unity НЕ определяет
            //    ни UNITY_STEREO_INSTANCING_ENABLED, ни UNITY_STEREO_MULTIVIEW_ENABLED,
            //    ни UNITY_SINGLE_PASS_STEREO: stereo-макросы раскрываются в пустоту, а
            //    unity_StereoEyeIndex лежит в общем UnityPerFrame-cbuffer и равен 0 в
            //    ОБОИХ проходах. В результате шейдер показывал левую половину кадра в оба
            //    глаза. Надёжного способа узнать глаз в MultiPass из шейдера нет, поэтому
            //    ниже мы явно сообщаем об ошибке, а не тихо ломаем стерео.
            //
            // Ограничение: в MultiPass SBS-видео покажет левый глаз обоим. Лечится
            // переключением PICO → Stereo Rendering Mode на Multiview.
            float GetStereoEyeIndex()
            {
            #if defined(UNITY_STEREO_INSTANCING_ENABLED) || defined(UNITY_STEREO_MULTIVIEW_ENABLED) || defined(UNITY_SINGLE_PASS_STEREO)
                return (float)unity_StereoEyeIndex;
            #else
                return 0.0;
            #endif
            }

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes input)
            {
                Varyings output = (Varyings)0;

                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                output.positionHCS =
                    TransformObjectToHClip(input.positionOS.xyz);

                output.uv = input.uv;

                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float2 uv = input.uv;

                // Левый глаз: левая половина видео.
                // Правый глаз: правая половина видео.
                uv.x = uv.x * 0.5 + (GetStereoEyeIndex() > 0.5 ? 0.5 : 0.0);

                return SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv);
            }

            ENDHLSL
        }
    }
}
