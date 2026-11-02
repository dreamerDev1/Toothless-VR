// Лёгкий стилизованный шейдер воды для URP: волны считаются в пикселе (без тяжёлой сетки),
// цвет темнеет к горизонту, по краям отражается небо, от солнца бегут блики. Туман учитывается.
Shader "Dragon/StylizedWater"
{
    Properties
    {
        _NearColor ("Near Color", Color) = (0.08, 0.36, 0.48, 1)
        _FarColor ("Far Color", Color) = (0.03, 0.17, 0.30, 1)
        _SkyColor ("Sky Reflection", Color) = (0.62, 0.74, 0.86, 1)
        _WaveScale ("Wave Scale", Float) = 0.04
        _WaveStrength ("Wave Strength", Range(0, 1)) = 0.3
        _WaveSpeed ("Wave Speed", Float) = 0.7
        _GlintSharpness ("Sun Glint Sharpness", Float) = 350
        _GlintStrength ("Sun Glint Strength", Float) = 3
        _FarDistance ("Far Distance", Float) = 450
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _NearColor;
                half4 _FarColor;
                half4 _SkyColor;
                float _WaveScale;
                float _WaveStrength;
                float _WaveSpeed;
                float _GlintSharpness;
                float _GlintStrength;
                float _FarDistance;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float fogFactor : TEXCOORD1;
            };

            Varyings vert (Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                VertexPositionInputs p = GetVertexPositionInputs(v.positionOS.xyz);
                o.positionCS = p.positionCS;
                o.positionWS = p.positionWS;
                o.fogFactor = ComputeFogFactor(p.positionCS.z);
                return o;
            }

            // Градиент одной синусоидальной волны
            float2 WaveGrad (float2 xz, float2 dir, float freq, float speed, float t)
            {
                float phase = dot(xz, dir) * freq + t * speed;
                return dir * (cos(phase) * freq);
            }

            half4 frag (Varyings i) : SV_Target
            {
                float t = _Time.y * _WaveSpeed;
                float2 xz = i.positionWS.xz * _WaveScale;

                float2 g = WaveGrad(xz, normalize(float2( 1.0,  0.3)), 1.0, 1.1, t);
                g += WaveGrad(xz, normalize(float2(-0.4,  1.0)), 1.7, 1.6, t) * 0.60;
                g += WaveGrad(xz, normalize(float2( 0.8, -0.7)), 3.1, 2.3, t) * 0.35;
                g += WaveGrad(xz, normalize(float2(-0.9, -0.2)), 6.3, 3.4, t) * 0.18;

                float3 n = normalize(float3(-g.x * _WaveStrength, 1.0, -g.y * _WaveStrength));
                float3 viewDir = normalize(GetWorldSpaceViewDir(i.positionWS));

                float dist = length(GetCameraPositionWS() - i.positionWS);
                half3 col = lerp(_NearColor.rgb, _FarColor.rgb, saturate(dist / _FarDistance));

                float fresnel = pow(1.0 - saturate(dot(n, viewDir)), 4.0);
                col = lerp(col, _SkyColor.rgb, fresnel * 0.8);

                Light sun = GetMainLight();
                float3 h = normalize(sun.direction + viewDir);
                float glint = pow(saturate(dot(n, h)), _GlintSharpness) * _GlintStrength;
                col += sun.color * glint;
                col *= 0.75 + 0.25 * saturate(dot(n, sun.direction));

                col = MixFog(col, i.fogFactor);
                return half4(col, 1.0);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
