// The Dark Manor's general-purpose effect shader: texture x vertex colour, output premultiplied, so one blend mode
// covers both additive glows (_Additive = 1: window flares, light shafts, dust motes, candle halos) and ordinary
// alpha-blended shapes (_Additive = 0: cobweb strands, bats, the lightning veil). Unlit, no lighting passes.
// ManorAtmosphere builds a few large batched meshes with it; SpriteRenderers (the bats) can use it too.
Shader "Ghastly/ManorGlow"
{
    Properties
    {
        _MainTex ("Texture", 2D) = "white" {}
        _Additive ("Additive (1) or alpha-blended (0)", Range(0, 1)) = 1
        _Gain ("Gain", Float) = 1
    }
    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Blend One OneMinusSrcAlpha
        Cull Off
        ZWrite Off
        ZTest Always

        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                float _Additive;
                float _Gain;
            CBUFFER_END

            struct Attributes { float3 positionOS : POSITION; float4 color : COLOR; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; half4 color : COLOR; float2 uv : TEXCOORD0; };

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(v.positionOS);
                o.color = v.color;
                o.uv = v.uv;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                half4 t = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv) * i.color;
                half4 o;
                o.rgb = t.rgb * t.a * _Gain;
                o.a = t.a * (1.0 - _Additive);
                return o;
            }
            ENDHLSL
        }
    }
}
