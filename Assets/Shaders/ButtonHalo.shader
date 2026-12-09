Shader "Custom/ButtonHalo"
{
    // Ореол вокруг кнопки: аддитивная полоса, повторяющая силуэт кнопки, с мягким
    // спадом наружу. Считается без текстуры — по UV квада в его локальных осях,
    // поэтому полоса садится ровно на кромку кнопки (квад пропорционален кнопке,
    // см. tcVirtualButton: _EdgeExtent = 1 / glowHaloScale).
    //
    // Почему полоса, а не радиальный градиент: радиальный заливает центр кнопки,
    // где стоит надпись выбора, — белое свечение под белым текстом убивает
    // контраст. Полоса даёт яркую кайму у кромки и оставляет центр чистым.
    //
    // Яркость задаётся альфой _Color, поэтому каждому экземпляру можно выставить
    // своё значение через MaterialPropertyBlock, не создавая отдельный материал.
    //
    // Почему не пост-обработка (URP Bloom): в DefaultVolumeProfile интенсивность
    // Bloom = 0, и включать её ради кнопок — это лишний проход для всей сцены.
    // Ореол рисуется одним прозрачным квадом поверх панели кнопок.

    Properties
    {
        _Color ("Цвет ореола (rgb) и яркость (a)", Color) = (1, 1, 1, 0)
        _EdgeExtent ("Доля квада до кромки кнопки", Range(0.1, 1)) = 0.53
        _RingWidth ("Ширина полосы", Range(0.05, 0.9)) = 0.45
        _RingFalloff ("Мягкость полосы", Range(0.5, 8)) = 2
        _RingWhite ("Осветление полосы", Range(0, 1)) = 0.5
        _Fill ("Заполнение внутри кнопки", Range(0, 1)) = 0.15
        _FillFalloff ("Спад заполнения", Range(0.5, 8)) = 2.5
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
            half _EdgeExtent;
            half _RingWidth;
            half _RingFalloff;
            half _RingWhite;
            half _Fill;
            half _FillFalloff;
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

                // Координаты квада в -1…1 и расстояние до прямоугольника кнопки:
                // отрицательное внутри кнопки, 0 на её кромке, положительное снаружи.
                float2 fromCenter = abs(input.uv * 2.0 - 1.0);
                float2 toEdge = fromCenter - _EdgeExtent;

                float outside = length(max(toEdge, 0.0));
                float inside = min(max(toEdge.x, toEdge.y), 0.0);
                float edgeDistance = outside + inside;

                // Ширина полосы ограничена расстоянием до границы квада (и до центра):
                // иначе квад обрезал бы ещё не погасшую полосу, и на фоне был бы
                // виден его прямоугольник.
                half outerLimit = max(1.0 - _EdgeExtent, 0.001);
                half innerLimit = max(_EdgeExtent, 0.001);
                half width = edgeDistance > 0.0
                    ? min(_RingWidth, outerLimit)
                    : min(_RingWidth * 0.5, innerLimit);

                // Яркая полоса, привязанная к кромке: максимум ровно на силуэте.
                half band = saturate(1.0 - abs(edgeDistance) / max(width, 0.001));
                half ring = pow(band, _RingFalloff);

                // Слабое заполнение только внутри кнопки: у кромки заметно, к центру
                // гаснет (там надпись выбора), снаружи — ноль. Раньше заполнение
                // считалось и снаружи, и весь квад светился ровным квадратом.
                half inset = saturate(-edgeDistance / max(_EdgeExtent, 0.001));
                half insideMask = saturate(1.0 - edgeDistance / 0.02);
                half fill = _Fill * pow(1.0 - inset, _FillFalloff) * insideMask;

                // Страховка: у самой границы квада свечение уходит в ноль.
                half borderFade = saturate((1.0 - max(fromCenter.x, fromCenter.y)) / 0.12);

                half alpha = saturate((ring + fill) * _Color.a * borderFade);

                // Кромка подмешивает белый: на насыщенном цвете кнопки одноимённый
                // канал уже в максимуме, и без осветления свечение читается бледным.
                half3 rgb = lerp(_Color.rgb, half3(1.0, 1.0, 1.0), ring * _RingWhite);

                return half4(rgb, alpha);
            }

            ENDHLSL
        }
    }
}
