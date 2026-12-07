Shader "Custom/ButtonHalo"
{
    // Аддитивный ореол вокруг кнопки: мягкое радиальное свечение без текстуры
    // (спад считается по UV квада). Яркость задаётся альфой _Color, поэтому
    // каждому экземпляру можно выставить своё значение через MaterialPropertyBlock,
    // не создавая отдельный материал.
    //
    // Почему не пост-обработка (URP Bloom): в DefaultVolumeProfile интенсивность
    // Bloom = 0, и включать её ради кнопок — это лишний проход для всей сцены.
    // Ореол рисуется одним прозрачным квадом поверх панели кнопок.

    Properties
    {
        _Color ("Цвет ореола (rgb) и яркость (a)", Color) = (1, 1, 1, 0)
        _Falloff ("Крутизна спада", Range(0.5, 8)) = 2.5
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Transparent"
            "Queue" = "Transparent"
            "IgnoreProjector" = "True"
        }

        // Свечение добавляется к цвету кадра: rgb * альфа + уже нарисованное.
        Blend SrcAlpha One
        ZWrite Off
        ZTest LEqual
        Cull Off

        Pass
        {
            Name "ButtonHalo"
            Tags { "LightMode" = "SRPDefaultUnlit" }

            HLSLPROGRAM

            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
            half4 _Color;
            half _Falloff;
            CBUFFER_END

            // Стерео-макросы обязательны: проект рендерит в Multiview
            // (PXR_Settings: stereoRenderingModeAndroid = Multiview), и без
            // UNITY_VERTEX_INPUT_INSTANCE_ID / UNITY_VERTEX_OUTPUT_STEREO
            // объекты рисуются только в одном глазу. Разбор режимов — в
            // SBSVideo.shader (problems-backlog.md #19).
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

                // Радиальный спад: 1 в центре квада, 0 на его краю. Квад
                // шире кнопки, поэтому центр перекрыт самой кнопкой, а
                // видна только мягкая кромка — это и есть ореол.
                float2 centered = input.uv * 2.0 - 1.0;
                float radius = saturate(length(centered));
                half glow = pow(saturate(1.0 - radius), _Falloff);

                return half4(_Color.rgb, glow * _Color.a);
            }

            ENDHLSL
        }
    }
}
