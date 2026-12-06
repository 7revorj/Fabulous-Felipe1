// The Dark Manor's low ground mist: a band of slow, creeping noise wisps lying on the floor, only inside the
// level builder's mist zones, warmed by nearby candle pools and lifted by lightning. Unlit, premultiplied alpha.
// ManorAtmosphere draws it on a couple of camera-following quads: one behind every character, and a very thin
// foreground lick along the bottom edge that always clears around the player.
Shader "Ghastly/ManorMist"
{
    Properties
    {
        _NoiseTex ("Noise", 2D) = "gray" {}
        _Color ("Colour", Color) = (0.42, 0.2, 0.36, 1)
        _Alpha ("Max opacity", Range(0, 1)) = 0.35
        _Band ("Band (yMin, yMax, softBottom, softTop)", Vector) = (-6, 1.6, 0.6, 1.6)
        _Scale ("Noise scale (xy) / drift (zw)", Vector) = (0.09, 0.22, 0.05, 0.004)
        _Wisp ("Wisp contrast (lo, hi)", Vector) = (0.3, 0.85, 0, 0)
        _Clear ("Player clearing (x, y, radius, strength)", Vector) = (0, 0, 0, 0)
        _ZoneCount ("Zone count", Float) = 0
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

            TEXTURE2D(_NoiseTex); SAMPLER(sampler_NoiseTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _Color;
                float _Alpha;
                float4 _Band;
                float4 _Scale;
                float4 _Wisp;
                float4 _Clear;
                float _ZoneCount;
            CBUFFER_END

            float4 _Zones[8];               // per material: x from, x to, edge softness

            // Globals written by ManorAtmosphere every frame.
            float _ManorTime;
            float _ManorFlash;              // lightning level, 0..1 (already scaled by the settings and Calm)
            float4 _ManorFlashCol;
            float4 _ManorCandleCol;
            float4 _ManorPools[8];          // candle pools: x, y, radius, intensity
            float _ManorPoolCount;

            struct Attributes { float3 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 ws : TEXCOORD0; };

            Varyings vert(Attributes v)
            {
                Varyings o;
                float3 ws = TransformObjectToWorld(v.positionOS);
                o.positionCS = TransformWorldToHClip(ws);
                o.ws = ws.xy;
                return o;
            }

            float Noise(float2 p)
            {
                float2 q = p * _Scale.xy;
                float2 drift = _Scale.zw * _ManorTime;
                float a = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, q + drift).r;
                float b = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, q * float2(2.1, 1.7) - drift * 1.9 + 0.41).r;
                return a * 0.6 + b * 0.4;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float2 p = i.ws;
                float n = Noise(p);
                float density = smoothstep(_Wisp.x, _Wisp.y, n);

                float band = smoothstep(_Band.x, _Band.x + max(_Band.z, 1e-3), p.y)
                           * (1.0 - smoothstep(_Band.y - max(_Band.w, 1e-3), _Band.y, p.y));
                density *= band;

                float zone = 0;
                [loop] for (int z = 0; z < (int)_ZoneCount; z++)
                {
                    float4 zz = _Zones[z];
                    float s = max(zz.z, 1e-3);
                    zone = max(zone, smoothstep(zz.x - s, zz.x + s, p.x) * (1.0 - smoothstep(zz.y - s, zz.y + s, p.x)));
                }
                density *= zone;

                if (_Clear.z > 0)
                {
                    float2 dc = (p - _Clear.xy) / float2(_Clear.z, _Clear.z * 1.5);
                    density *= lerp(1.0, smoothstep(0.45, 1.0, length(dc)), _Clear.w);
                }

                float3 col = _Color.rgb;
                float warm = 0;
                [loop] for (int k = 0; k < (int)_ManorPoolCount; k++)
                {
                    float4 pl = _ManorPools[k];
                    float d = length((p - pl.xy) / float2(pl.z, pl.z * 0.6));
                    warm += saturate(1.0 - d) * pl.w;
                }
                col += _ManorCandleCol.rgb * saturate(warm) * 0.35;
                col += _ManorFlashCol.rgb * _ManorFlash * 0.4;

                float a = saturate(density * _Alpha);
                return half4(col * a, a);
            }
            ENDHLSL
        }
    }
}
