// Струи ветра: мягкая светлая полоса, аддитивная, без текстуры (форма считается из UV),
// поддерживает VR Single Pass Instanced. Используется частицами WindStreaks (Stretched Billboard).
Shader "Dragon/WindStreak"
{
    Properties
    {
        _Intensity ("Intensity", Range(0, 2)) = 0.6
        _Softness ("Softness", Range(0.5, 4)) = 1.6
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent+10" "RenderPipeline"="UniversalPipeline" "IgnoreProjector"="True" }
        Pass
        {
            Name "WindStreak"
            Blend One One
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half _Intensity;
                half _Softness;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.color = v.color;
                o.uv = v.uv;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                // мягкий эллипс: ярко в центре, гаснет к краям в обе стороны
                float2 d = (i.uv - 0.5) * 2.0;
                half m = saturate(1.0 - dot(d, d));
                m = pow(m, _Softness);
                half a = i.color.a * m * _Intensity;
                return half4(i.color.rgb * a, 0);
            }
            ENDHLSL
        }
    }
}
