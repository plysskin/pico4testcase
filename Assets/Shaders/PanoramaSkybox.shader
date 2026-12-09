// Панорама-скайбокс (equirect, latitude-longitude) с исправленным швом 0°/360°.
//
// Копия встроенного Skybox/Panoramic (latlong-ветка) с одним изменением:
// u заворачивается через fmod(), и на квадранте, пересекающем шов, производная
// ddx(u) скачком равна ~1.0. Аппаратный выбор mip-уровня по такому градиенту
// уходит в самый мелкий mip, поэтому столбец пикселей на шве красится усреднённым
// цветом всей панорамы — видна вертикальная линия (на градиентах «прерывистая»).
// Здесь из градиента вычитается целая часть, и LOD считается по реальному шагу.
//
// Материал: Assets/Materials/Panorama skyBox.mat, текстуру задаёт
// tcPanoramaController в рантайме.

Shader "Custom/PanoramaSkybox"
{
    Properties
    {
        _Tint ("Tint Color", Color) = (.5, .5, .5, .5)
        [Gamma] _Exposure ("Exposure", Range(0, 8)) = 1.0
        _Rotation ("Rotation", Range(0, 360)) = 0
        [NoScaleOffset] _MainTex ("Spherical (HDR)", 2D) = "grey" {}
    }

    SubShader
    {
        Tags { "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" }
        Cull Off ZWrite Off

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            // tex2Dgrad требует производных в пиксельном шейдере.
            #pragma target 3.0

            #include "UnityCG.cginc"

            sampler2D _MainTex;
            half4 _Tint;
            half _Exposure;
            float _Rotation;

            inline float2 ToRadialCoords(float3 coords)
            {
                float3 normalizedCoords = normalize(coords);
                float latitude = acos(normalizedCoords.y);
                float longitude = atan2(normalizedCoords.z, normalizedCoords.x);
                float2 sphereCoords = float2(longitude, latitude) * float2(0.5 / UNITY_PI, 1.0 / UNITY_PI);
                return float2(0.5, 1.0) - sphereCoords;
            }

            float3 RotateAroundYInDegrees(float3 vertex, float degrees)
            {
                float alpha = degrees * UNITY_PI / 180.0;
                float sina, cosa;
                sincos(alpha, sina, cosa);
                float2x2 m = float2x2(cosa, -sina, sina, cosa);
                return float3(mul(m, vertex.xz), vertex.y).xzy;
            }

            struct appdata_t
            {
                float4 vertex : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 vertex : SV_POSITION;
                float3 texcoord : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            v2f vert(appdata_t v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float3 rotated = RotateAroundYInDegrees(v.vertex.xyz, _Rotation);
                o.vertex = UnityObjectToClipPos(rotated);
                o.texcoord = v.vertex.xyz;
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                float2 tc = ToRadialCoords(i.texcoord);
                tc.x = fmod(tc.x, 1);

                // Снимаем целочисленный скачок u на шве: |dx.x| < 0.5 остаётся
                // как есть, скачок ~1.0 превращается в реальный локальный шаг.
                float2 dx = ddx(tc);
                float2 dy = ddy(tc);
                dx.x -= round(dx.x);
                dy.x -= round(dy.x);

                half4 tex = tex2Dgrad(_MainTex, tc, dx, dy);
                // Панорама — обычный LDR PNG/JPG, RGBM-декодирование не нужно.
                half3 c = tex.rgb * _Tint.rgb * unity_ColorSpaceDouble.rgb;
                c *= _Exposure;
                return half4(c, 1);
            }
            ENDCG
        }
    }

    Fallback Off
}
