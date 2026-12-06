// A vampire's mirror: the pane (masked by the glass sprite's own alpha) shows only dark glass with a faint,
// slowly rising violet/red smoke and a drifting sheen. It never reflects anything (nobody in this house casts a
// reflection), and it stutters bright when lightning strikes. Unlit, premultiplied alpha, drawn just in front of
// the glass sprite by ManorAtmosphere.RegisterMirror. Driven by the _Manor* globals.
Shader "Ghastly/ManorMirror"
{
    Properties
    {
        _MainTex ("Glass sprite (alpha = pane mask)", 2D) = "white" {}
        _Opacity ("Opacity over the glass art", Range(0, 1)) = 0.88
        _Glass ("Dark glass", Color) = (0.05, 0.025, 0.07, 1)
        _SmokeA ("Smoke violet", Color) = (0.42, 0.22, 0.62, 1)
        _SmokeB ("Smoke red", Color) = (0.62, 0.12, 0.22, 1)
        _Smoke ("Smoke strength", Range(0, 2)) = 0.6
    }
    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" "CanUseSpriteAtlas" = "True" }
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
            TEXTURE2D(_ManorNoise); SAMPLER(sampler_ManorNoise);

            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                float _Opacity;
                float4 _Glass;
                float4 _SmokeA;
                float4 _SmokeB;
                float _Smoke;
            CBUFFER_END

            float _ManorTime;
            float _ManorFlash;
            float _ManorFlicker;     // 0..1 stutter while lightning is up
            float _ManorLive;        // 1 normally, lower when Calm
            float4 _ManorFlashCol;

            struct Attributes { float3 positionOS : POSITION; float4 color : COLOR; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; half4 color : COLOR; float2 uv : TEXCOORD0; float2 ws : TEXCOORD1; };

            Varyings vert(Attributes v)
            {
                Varyings o;
                float3 ws = TransformObjectToWorld(v.positionOS);
                o.positionCS = TransformWorldToHClip(ws);
                o.color = v.color;
                o.uv = v.uv;
                o.ws = ws.xy;
                return o;
            }

            float N(float2 q) { return SAMPLE_TEXTURE2D(_ManorNoise, sampler_ManorNoise, q).r; }

            half4 frag(Varyings i) : SV_Target
            {
                float mask = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv).a * i.color.a;
                float2 p = i.ws;
                float t = _ManorTime;

                // Smoke curling upward behind the glass.
                float2 q = p * float2(0.42, 0.3) + float2(sin(t * 0.11) * 0.25, -t * 0.035);
                float n1 = N(q);
                float n2 = N(q * 2.3 + float2(t * 0.021, -t * 0.05) + 0.37);
                float smoke = smoothstep(0.38, 0.9, n1 * 0.6 + n2 * 0.4);
                float3 smokeCol = lerp(_SmokeA.rgb, _SmokeB.rgb, saturate(n2 * 1.6 - 0.3));

                // A slow diagonal sheen sliding across the pane.
                float s = frac((p.x + p.y * 0.55) * 0.18 - t * 0.025);
                float sheen = pow(saturate(1.0 - abs(s - 0.5) * 7.0), 3.0) * 0.12;

                float live = _ManorLive;
                float3 col = _Glass.rgb + smokeCol * smoke * _Smoke * live + sheen * float3(0.75, 0.68, 0.9) * live;
                col += _ManorFlashCol.rgb * _ManorFlash * _ManorFlicker * 0.75;
                col *= i.color.rgb;

                float a = saturate(mask * _Opacity);
                return half4(col * a, a);
            }
            ENDHLSL
        }
    }
}
