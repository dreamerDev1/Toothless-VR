// Вода по туториалу PolyToots «Gerstner Water with Unity Shader Graph», переписанная кодом для URP:
// 1) смещение вершин суммой 4 волн Герстнера (острые гребни, плоские впадины);
// 2) нормали считаются аналитически из тех же волн (касательная и бинормаль);
// 3) цвет по глубине и преломление через Depth/Opaque Texture;
// 4) пена на гребнях (по сжатию волны) и у скал (по разнице глубины).
// Поддерживает VR (single pass instanced) и туман.
Shader "Dragon/GerstnerWater"
{
    Properties
    {
        [Header(Color and depth)]
        _ShallowColor ("Shallow Color", Color) = (0.12, 0.50, 0.52, 1)
        _DeepColor ("Deep Color", Color) = (0.015, 0.11, 0.19, 1)
        _Clarity ("Clarity (m)", Float) = 5
        _RefractionStrength ("Refraction Strength", Range(0, 0.1)) = 0.025

        [Header(Gerstner waves  dirX dirZ steepness wavelength)]
        _WaveA ("Wave A", Vector) = (1.0, 0.25, 0.13, 72)
        _WaveB ("Wave B", Vector) = (0.55, 0.9, 0.14, 39)
        _WaveC ("Wave C", Vector) = (-0.35, 1.0, 0.12, 22)
        _WaveD ("Wave D", Vector) = (0.9, -0.55, 0.08, 13)
        _WaveSpeed ("Wave Speed", Float) = 1
        _DisplaceFade ("Displacement Fade Distance (m)", Float) = 700
        _WaveFade ("Wave Fade (wavelengths)", Float) = 6

        [Header(Detail ripples)]
        [NoScaleOffset][Normal] _NormalMap ("Ripple Normal", 2D) = "bump" {}
        _NormalScale ("Ripple Strength", Range(0, 2)) = 0.55
        _NormalTiling ("Ripple Size (m)", Float) = 16
        _NormalSpeed ("Ripple Speed", Float) = 0.8
        _RippleDistance ("Ripple Distance (m)", Float) = 600

        [Header(Foam)]
        [NoScaleOffset] _FoamTex ("Foam Noise", 2D) = "white" {}
        _FoamTiling ("Foam Size (m)", Float) = 9
        _FoamColor ("Foam Color", Color) = (0.94, 0.97, 1, 1)
        _CrestFoam ("Crest Foam", Range(0, 4)) = 1.6
        _CrestFoamThreshold ("Crest Foam Threshold", Range(0, 1)) = 0.12
        _EdgeFoamDistance ("Edge Foam Distance (m)", Float) = 3
        _EdgeFoam ("Edge Foam", Range(0, 2)) = 1

        [Header(Lighting)]
        _Smoothness ("Smoothness", Range(0, 1)) = 0.9
        _SpecularStrength ("Sun Specular", Float) = 1.2
        _ReflectionStrength ("Sky Reflection", Range(0, 1)) = 0.85
    }

    SubShader
    {
        // Прозрачная очередь: к этому моменту URP уже скопировал непрозрачную сцену в Opaque Texture
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent-100" "RenderPipeline" = "UniversalPipeline" }

        Pass
        {
            Name "GerstnerWater"
            Tags { "LightMode" = "UniversalForward" }
            Blend Off      // преломление смешиваем сами, поэтому без альфа-смешивания
            ZWrite On
            Cull Back

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _ShallowColor;
                half4 _DeepColor;
                float _Clarity;
                float _RefractionStrength;
                float4 _WaveA, _WaveB, _WaveC, _WaveD;
                float _WaveSpeed;
                float _DisplaceFade;
                float _WaveFade;
                float _NormalScale;
                float _NormalTiling;
                float _NormalSpeed;
                float _RippleDistance;
                float _FoamTiling;
                half4 _FoamColor;
                float _CrestFoam;
                float _CrestFoamThreshold;
                float _EdgeFoamDistance;
                float _EdgeFoam;
                float _Smoothness;
                float _SpecularStrength;
                float _ReflectionStrength;
            CBUFFER_END

            TEXTURE2D(_NormalMap); SAMPLER(sampler_NormalMap);
            TEXTURE2D(_FoamTex);   SAMPLER(sampler_FoamTex);

            struct Attributes
            {
                float4 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float2 baseXZ     : TEXCOORD1;   // точка до смещения: по ней считаем волны и в пикселе
                float4 screenPos  : TEXCOORD2;
                float  fade       : TEXCOORD3;
                float  fogFactor  : TEXCOORD4;
                float4 normalJac  : TEXCOORD5;   // нормаль волн (xyz) и якобиан (w) из вершины
                UNITY_VERTEX_OUTPUT_STEREO
            };

            // Одна волна Герстнера. wave = (направление x, направление z, крутизна, длина волны).
            // Точки движутся по кругу: вперёд-назад и вверх-вниз, поэтому гребни острые, впадины плоские.
            // Вдали вершины сетки редкие. Короткая волна там «перескакивает» между вершинами,
            // и море дёргается, особенно когда сетка догоняет камеру. Поэтому каждую волну
            // гасим на расстоянии в _WaveFade её длин: короткие раньше, длинные позже.
            void Gerstner(float4 wave, float2 xz, float t, float dist, inout float3 offset, inout float3 tangent, inout float3 binormal)
            {
                float fadeEnd = wave.w * _WaveFade;
                float steep = wave.z * (1.0 - smoothstep(fadeEnd * 0.4, fadeEnd, dist));
                float k = 6.2831853 / max(wave.w, 0.01);   // волновое число
                float c = sqrt(9.8 / k);                    // скорость волны на глубокой воде
                float2 d = normalize(wave.xy);
                float f = k * (dot(d, xz) - c * t);
                float a = steep / k;                        // амплитуда
                float s, co;
                sincos(f, s, co);

                offset += float3(d.x * a * co, a * s, d.y * a * co);
                // производные смещения по x и z: из них получаем нормаль без лишних выборок
                tangent  += float3(-d.x * d.x * steep * s, d.x * steep * co, -d.x * d.y * steep * s);
                binormal += float3(-d.x * d.y * steep * s, d.y * steep * co, -d.y * d.y * steep * s);
            }

            void Waves(float2 xz, float dist, float amp, out float3 offset, out float3 normal, out float jacobian)
            {
                float t = _Time.y * _WaveSpeed;
                float3 o = 0, dT = 0, dB = 0;
                Gerstner(_WaveA, xz, t, dist, o, dT, dB);
                Gerstner(_WaveB, xz, t, dist, o, dT, dB);
                Gerstner(_WaveC, xz, t, dist, o, dT, dB);
                Gerstner(_WaveD, xz, t, dist, o, dT, dB);
                offset = o * amp;
                float3 T = float3(1, 0, 0) + dT * amp;
                float3 B = float3(0, 0, 1) + dB * amp;
                normal = normalize(cross(B, T));
                // Якобиан < 1 там, где волна сжимается на гребне: туда кладём пену
                jacobian = T.x * B.z - T.z * B.x;
            }

            Varyings vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);

                float3 wp = TransformObjectToWorld(v.positionOS.xyz);
                // Вдали сетка редкая: волны плавно гасим, чтобы не было ряби и мерцания
                float dist = distance(wp.xz, GetCameraPositionWS().xz);
                float fade = saturate(1.0 - dist / _DisplaceFade);
                float3 off, n;
                float j;
                Waves(wp.xz, dist, fade, off, n, j);
                o.baseXZ = wp.xz;
                wp += off;

                VertexPositionInputs vpi = GetVertexPositionInputs(TransformWorldToObject(wp));
                o.positionWS = wp;
                o.positionCS = vpi.positionCS;
                o.screenPos = vpi.positionNDC;
                o.fade = fade;
                o.fogFactor = ComputeFogFactor(vpi.positionCS.z);
                o.normalJac = float4(n, j);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);

                // производные считаем до ветвления: внутри него текстуры читаем через GRAD/LOD
                float2 uv = i.positionWS.xz / _NormalTiling;
                float2 uvDx = ddx(uv), uvDy = ddy(uv);
                float2 fuv = i.baseXZ / _FoamTiling;
                float2 fDx = ddx(fuv), fDy = ddy(fuv);

                // --- Даль, полностью ушедшая в туман: сразу цвет тумана, без расчётов ---
                #if defined(FOG_LINEAR) || defined(FOG_EXP) || defined(FOG_EXP2)
                [branch] if (ComputeFogIntensity(i.fogFactor) < 0.01)
                    return half4(unity_FogColor.rgb, 1);
                #endif

                // --- Нормаль: крупные волны (из вершины) + рябь только там, где её видно ---
                float3 waveN = normalize(i.normalJac.xyz);
                float jac = i.normalJac.w;
                float viewDist = distance(GetCameraPositionWS(), i.positionWS);

                half2 ripple = 0;
                [branch] if (viewDist < _RippleDistance)
                {
                    float tt = _Time.y * _NormalSpeed / _NormalTiling;
                    half3 n1 = UnpackNormalScale(SAMPLE_TEXTURE2D_GRAD(_NormalMap, sampler_NormalMap, uv + float2(tt, tt * 0.4), uvDx, uvDy), _NormalScale);
                    half3 n2 = UnpackNormalScale(SAMPLE_TEXTURE2D_GRAD(_NormalMap, sampler_NormalMap, uv * 0.43 + float2(-tt * 0.55, tt * 0.8), uvDx * 0.43, uvDy * 0.43), _NormalScale);
                    ripple = (n1.xy + n2.xy) * saturate(1.0 - viewDist / _RippleDistance);
                }
                float3 N = normalize(float3(waveN.x + ripple.x, waveN.y, waveN.z + ripple.y));
                float3 V = GetWorldSpaceNormalizeViewDir(i.positionWS);

                Light sun = GetMainLight();
                half3 ambient = SampleSH(float3(0, 1, 0));
                float NdotL = saturate(dot(N, sun.direction));

                // --- Глубина под водой: одна выборка всегда (цвет и пена у скал) ---
                float2 suv = i.screenPos.xy / i.screenPos.w;
                float surfaceDepth = i.screenPos.w;
                float rawDepth = SAMPLE_TEXTURE2D_X_LOD(_CameraDepthTexture, sampler_CameraDepthTexture, UnityStereoTransformScreenSpaceTex(suv), 0).r;
                float depth = LinearEyeDepth(rawDepth, _ZBufferParams) - surfaceDepth;

                // Преломление — только на мелководье, где под водой действительно видны камни.
                // На открытой воде под поверхностью ничего нет: копию сцены там не читаем.
                float transmit = exp(-max(depth, 0) / _Clarity);
                half3 body = lerp(_DeepColor.rgb, _ShallowColor.rgb, saturate(transmit * 1.5));
                body *= ambient + sun.color * (0.25 + 0.35 * NdotL);
                half3 col = body;
                [branch] if (transmit > 0.02)
                {
                    float2 ruv = suv + N.xz * _RefractionStrength * saturate(depth / 3.0);
                    float rRaw = SAMPLE_TEXTURE2D_X_LOD(_CameraDepthTexture, sampler_CameraDepthTexture, UnityStereoTransformScreenSpaceTex(ruv), 0).r;
                    float rDepth = LinearEyeDepth(rRaw, _ZBufferParams) - surfaceDepth;
                    if (rDepth < 0) { ruv = suv; rDepth = depth; }   // не «преломлять» то, что над водой
                    half3 sceneCol = SAMPLE_TEXTURE2D_X_LOD(_CameraOpaqueTexture, sampler_CameraOpaqueTexture, UnityStereoTransformScreenSpaceTex(ruv), 0).rgb;
                    float tr = exp(-max(rDepth, 0) / _Clarity);
                    half3 rbody = lerp(_DeepColor.rgb, _ShallowColor.rgb, saturate(tr * 1.5));
                    rbody *= ambient + sun.color * (0.25 + 0.35 * NdotL);
                    col = lerp(rbody, sceneCol * _ShallowColor.rgb * 1.6, tr * tr);
                }

                // --- Отражение неба (Френель) и блик солнца ---
                float fresnel = 0.02 + 0.98 * pow(1.0 - saturate(dot(N, V)), 5.0);
                half3 sky = GlossyEnvironmentReflection(reflect(-V, N), 1.0 - _Smoothness, 1.0);
                col = lerp(col, sky, saturate(fresnel * _ReflectionStrength));

                float3 H = normalize(sun.direction + V);
                float spec = pow(saturate(dot(N, H)), exp2(10.0 * _Smoothness + 1.0)) * _SpecularStrength;

                // --- Пена: текстуру читаем только там, где пена может быть ---
                float crest = saturate((1.0 - jac) - _CrestFoamThreshold) * _CrestFoam * i.fade;
                float edge = saturate(1.0 - depth / _EdgeFoamDistance) * _EdgeFoam;
                edge *= 0.75 + 0.25 * sin(depth * 4.0 - _Time.y * 2.0);   // набегающие полосы у камней
                float mask = saturate(crest + edge);
                float foam = 0;
                [branch] if (mask > 0.001)
                {
                    half noise = SAMPLE_TEXTURE2D_GRAD(_FoamTex, sampler_FoamTex, fuv + _Time.y * 0.015, fDx, fDy).r;
                    noise = noise * 0.65 + SAMPLE_TEXTURE2D_GRAD(_FoamTex, sampler_FoamTex, fuv * 0.37 - _Time.y * 0.01, fDx * 0.37, fDy * 0.37).r * 0.35;
                    foam = smoothstep(1.0 - mask, 1.0 - mask + 0.2, noise);
                }
                half3 foamCol = _FoamColor.rgb * (ambient + sun.color * (0.4 + 0.6 * NdotL));

                col += sun.color * spec * (1.0 - foam);
                col = lerp(col, foamCol, foam);

                col = MixFog(col, i.fogFactor);
                return half4(col, 1);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
