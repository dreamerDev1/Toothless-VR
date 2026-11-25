// #NVJOB Dynamic Sky v2.5.1 (MIT) — https://nvjob.github.io/unity/nvjob-dynamic-sky-lite
// Переписан под URP и VR: оригинал был surface-шейдером для Built-in и в URP рисовался розовым.

Shader "#NVJOB/Dynamic Sky" {

Properties {
[HideInInspector][NoScaleOffset]_Texture1("Texture 1", 2D) = "white" {}
[HideInInspector]_TextureUv1("Texture 1 Tiling", Float) = 1
[HideInInspector]_IntensityT1("Intensity", float) = 1.5
[HideInInspector]_VectorX1("Motion Vector X", float) = 0.9
[HideInInspector]_VectorY1("Motion Vector Y", float) = 1.0
[HideInInspector][NoScaleOffset]_Texture2("Texture 2", 2D) = "gray" {}
[HideInInspector]_TextureUv2("Texture 2 Tiling", Float) = 1
[HideInInspector]_IntensityT2("Intensity", float) = 1.5
[HideInInspector]_VectorX2("Motion Vector X", float) = 1.3
[HideInInspector]_VectorY2("Motion Vector Y", float) = 1.2
[HideInInspector][NoScaleOffset]_Texture3("Texture 3", 2D) = "gray" {}
[HideInInspector]_TextureUv3("Texture 3 Tiling", Float) = 1
[HideInInspector]_IntensityT3("Intensity", float) = -0.5
[HideInInspector]_VectorX3("Motion Vector X", float) = -1
[HideInInspector]_VectorY3("Motion Vector Y", float) = -1
[HideInInspector][HDR]_Color("Color", Color) = (1,1,1,1)
[HideInInspector]_IntensityInput("Intensity Input", float) = 1.6
[HideInInspector]_Fluffiness("Fluffiness", float) = 0.75
[HideInInspector]_IntensityOutput("Intensity Output", float) = 1
[HideInInspector][HDR]_Level1Color("Top Horizon Color", Color) = (0.65,0.86,0.63,1)
[HideInInspector]_Level1("Top Horizon Level", Float) = 10
[HideInInspector][HDR]_Level0Color("Bottom Horizon Color", Color) = (0.37,0.78,0.92,1)
[HideInInspector]_Level0("Bottom Horizon Level", Float) = 0
[HideInInspector]_HorizonFade("Horizon Fade", Vector) = (0.03, 0.2, 0, 0)
}

SubShader {
Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry+501" "RenderType" = "Transparent" "IgnoreProjector" = "True" }

Pass {
Name "Sky"
Tags { "LightMode" = "UniversalForward" }
Blend SrcAlpha OneMinusSrcAlpha
ZWrite Off
Cull Back

HLSLPROGRAM
#pragma vertex vert
#pragma fragment frag
#pragma multi_compile_instancing
#pragma shader_feature_local DSKY_CLOUD_1 DSKY_CLOUD_2 DSKY_HORIZON

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
#include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"

TEXTURE2D(_Texture1); SAMPLER(sampler_Texture1);
TEXTURE2D(_Texture2); SAMPLER(sampler_Texture2);
TEXTURE2D(_Texture3); SAMPLER(sampler_Texture3);

CBUFFER_START(UnityPerMaterial)
float _TextureUv1, _IntensityT1, _VectorX1, _VectorY1;
float _TextureUv2, _IntensityT2, _VectorX2, _VectorY2;
float _TextureUv3, _IntensityT3, _VectorX3, _VectorY3;
float4 _Color;
float _IntensityInput, _Fluffiness, _IntensityOutput;
float4 _Level1Color, _Level0Color;
float _Level1, _Level0;
float4 _HorizonFade;
CBUFFER_END

// Сдвиг облаков, его каждый кадр задаёт скрипт DynamicSky
float _SkyShaderUvX, _SkyShaderUvZ;

struct Attributes {
    float4 positionOS : POSITION;
    float2 uv : TEXCOORD0;
    UNITY_VERTEX_INPUT_INSTANCE_ID
};

struct Varyings {
    float4 positionCS : SV_POSITION;
    float2 uv : TEXCOORD0;
    float3 positionWS : TEXCOORD1;
    UNITY_VERTEX_OUTPUT_STEREO
};

Varyings vert(Attributes v) {
    Varyings o;
    UNITY_SETUP_INSTANCE_ID(v);
    UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
    o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
    o.positionCS = TransformWorldToHClip(o.positionWS);
    o.uv = v.uv - 1.0;
    return o;
}

float2 Move(float2 uv, float x, float y) {
    return uv + float2(_SkyShaderUvX * x, _SkyShaderUvZ * y);
}

half4 frag(Varyings i) : SV_Target {
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);

#if defined(DSKY_HORIZON)
    // Снизу непрозрачный цвет (как туман), к верхнему уровню — прозрачный
    float t = saturate((i.positionWS.y - _Level0) / max(_Level1 - _Level0, 0.001));
    return lerp(_Level0Color, _Level1Color, t);
#else
    // Пакет настроен под гамма-пространство, а проект в линейном: считаем как в оригинале
    float2 uv1 = Move(i.uv, _VectorX1, _VectorY1) * _TextureUv1;
    float2 uv2 = Move(i.uv, _VectorX2, _VectorY2) * _TextureUv2;
    float2 uv3 = Move(i.uv, _VectorX3, _VectorY3) * _TextureUv3;
    float3 t1 = LinearToSRGB(SAMPLE_TEXTURE2D(_Texture1, sampler_Texture1, uv1).rgb);
    float3 t2 = LinearToSRGB(SAMPLE_TEXTURE2D(_Texture2, sampler_Texture2, uv2).rgb);
    float3 t3 = LinearToSRGB(SAMPLE_TEXTURE2D(_Texture3, sampler_Texture3, uv3).rgb);
    float3 tint = LinearToSRGB(_Color.rgb);

    float4 tex = float4(tint, _Color.a);
  #if defined(DSKY_CLOUD_1)
    tex *= float4(t1, 1) * _IntensityT1 * t2.r * _IntensityT2 * t3.r * _IntensityT3;
  #else
    tex *= t1.r * _IntensityT1 * t2.g * _IntensityT2 * t3.b * _IntensityT3;
  #endif
    tex *= _IntensityInput;
    float4 color = normalize((tex - 0.5) * _Fluffiness + 0.5) * _IntensityOutput;

    // Облака тают к горизонту (по углу взгляда) и светлеют со стороны солнца
    float3 view = normalize(i.positionWS - _WorldSpaceCameraPos);
    float fade = saturate((view.y - _HorizonFade.x) / max(_HorizonFade.y - _HorizonFade.x, 0.001));
    float sun = pow(saturate(dot(view, _MainLightPosition.xyz)), 6);
    float light = lerp(0.85, 1.2, sun);

    if (tex.a >= 0)
        return half4(SRGBToLinear(saturate(color.rgb * light)), saturate(tex.a) * fade);

    // Отрицательная прозрачность в оригинале «осветляла» небо до белых облаков.
    // В URP и VR так смешивать нельзя, поэтому рисуем облака обычной прозрачностью
    float density = saturate(-tex.a * (0.4 - dot(color.rgb, 1.0 / 3.0)) / 0.6);
    return half4(SRGBToLinear(saturate(tint * _IntensityOutput * light)), density * fade);
#endif
}
ENDHLSL
}
}

FallBack Off
CustomEditor "NVDSkyMaterials"
}
