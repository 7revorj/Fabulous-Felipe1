// One layer of The Basement's haze: scrolling noise fog, tinted by the blue/teal wash and lit by the moving-head
// beams (which become visible volumetric cones where they pass through it). Unlit, premultiplied alpha, so a single
// quad both veils what is behind it and adds light. Optional per-layer extras: fixture glows, floor pools and
// glossy glints, a laser fan and mirror-ball sparkles. ClubAtmosphere makes one material per layer.
Shader "Ghastly/ClubFog"
{
    Properties
    {
        _NoiseTex ("Noise", 2D) = "gray" {}
        _Alpha ("Max opacity", Range(0, 1)) = 0.6
        _Band ("Band (yMin, yMax, softBottom, softTop)", Vector) = (-6, 6, 1, 1)
        _Low ("Thicker toward the bottom of the band", Range(0, 1)) = 0
        _Scale ("Noise scale (xy) / drift (zw)", Vector) = (0.06, 0.1, 0.25, 0.03)
        _Parallax ("Parallax (0 = world-locked, 1 = screen-locked)", Range(0, 1)) = 0
        _Wisp ("Wisp contrast (lo, hi)", Vector) = (0.2, 0.85, 0, 0)
        _Gains ("Beam, glow, pool+glint, sparkle", Vector) = (1, 0, 0, 0)
        _Laser ("Laser gain", Float) = 0
        _Clear ("Player clearing (x, y, radius, strength)", Vector) = (0, 0, 0, 0)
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
            #include "ClubCommon.hlsl"

            TEXTURE2D(_NoiseTex); SAMPLER(sampler_NoiseTex);

            CBUFFER_START(UnityPerMaterial)
                float _Alpha;
                float4 _Band;
                float _Low;
                float4 _Scale;
                float _Parallax;
                float4 _Wisp;
                float4 _Gains;
                float _Laser;
                float4 _Clear;
            CBUFFER_END

            // Laser fan, written by ClubAtmosphere.
            float4 _ClubLaser;      // origin xy, centre angle (radians, 0 = straight down), spread between lines
            float4 _ClubLaserCol;   // rgb, a = on (0..1)
            float4 _ClubDark;       // x..y = world heights over which the haze darkens toward the ceiling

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
                float2 cam = _WorldSpaceCameraPos.xy * _Parallax;
                float2 q = (p - cam) * _Scale.xy;
                float2 drift = _Scale.zw * _ClubTime;
                float a = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, q + drift).r;
                float b = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, q * 2.3 - drift * 1.7 + 0.37).r;
                return a * 0.65 + b * 0.35;
            }

            float Sparkles(float2 p)
            {
                // Mirror-ball dots: a sparse grid of points slowly rotating past (drifting sideways).
                float2 g = p * 1.7 + float2(_ClubTime * 0.42, sin(_ClubTime * 0.13) * 0.6);
                float2 cell = floor(g);
                float h = ClubHash(cell);
                float2 jitter = float2(ClubHash(cell + 7.1), ClubHash(cell + 3.3)) - 0.5;
                float d = length(frac(g) - 0.5 - jitter * 0.6);
                float tw = 0.5 + 0.5 * sin(_ClubTime * 4.0 + h * 60.0);
                return step(h, 0.2) * smoothstep(0.07, 0.0, d) * tw;
            }

            float3 LaserFan(float2 p)
            {
                if (_ClubLaserCol.a <= 0.001) return 0;
                float2 d = p - _ClubLaser.xy;
                if (d.y > 0) return 0;
                float r = length(d);
                float ang = atan2(d.x, -d.y);
                const float N = 9;
                float rel = (ang - _ClubLaser.z) / _ClubLaser.w + (N - 1) * 0.5;
                float i = clamp(round(rel), 0, N - 1);
                float perp = abs(rel - i) * _ClubLaser.w * r;
                float ln = exp(-perp * perp / 0.0007) + 0.3 * exp(-perp * perp / 0.012);
                return _ClubLaserCol.rgb * ln * saturate(1.0 - r / 13.0) * _ClubLaserCol.a;
            }

            float4 frag(Varyings i) : SV_Target
            {
                float2 p = i.ws;

                // Density: a vertical band (optionally thicker toward its floor) broken into drifting wisps.
                float band = smoothstep(_Band.x, _Band.x + _Band.z, p.y) * (1.0 - smoothstep(_Band.y - _Band.w, _Band.y, p.y));
                band *= lerp(1.0, saturate((_Band.y - p.y) / max(_Band.y - _Band.x, 0.01)) * 1.4, _Low);
                float n = Noise(p);
                float wisp = smoothstep(_Wisp.x, _Wisp.y, n);
                float density = band * wisp;

                // Keep Felipe readable: thin the haze in an ellipse around him.
                if (_Clear.z > 0)
                {
                    float2 dc = (p - _Clear.xy) / float2(_Clear.z, _Clear.z * 1.4);
                    density *= lerp(1.0, smoothstep(0.55, 1.0, length(dc)), _Clear.w);
                }

                // Beam light scattered by the fog, and the beams' own colour bleeding into it.
                float3 beam = 0, glow = 0, pool = 0;
                int count = (int)_ClubBeamCount;
                [loop] for (int b = 0; b < count; b++)
                {
                    float along; float2 toAxis;
                    float c = ClubCone(p, b, along, toAxis);
                    float4 col = _ClubBeamCol[b];
                    beam += col.rgb * col.a * c * (1.0 - 0.55 * along);

                    float2 f = p - _ClubBeamSeg[b].xy;
                    float ff = dot(f, f);
                    glow += col.rgb * col.a * (exp(-ff / 0.012) * 2.0 + exp(-ff / 0.35) * 0.35);

                    // Floor pool (a flattened ellipse) and the glossy floor's streaky reflection below it.
                    float2 h = p - _ClubBeamSeg[b].zw;
                    float e = (h.x * h.x) / 1.1 + (h.y * h.y) / 0.13;
                    float streak = exp(-h.x * h.x / 0.05) * saturate(1.0 + h.y / 1.9) * step(h.y, 0.0);
                    float ripple = 0.55 + 0.45 * sin(p.y * 31.0 + _ClubTime * 1.7 + n * 6.0);
                    pool += col.rgb * col.a * (exp(-e * 1.6) * 0.9 + streak * ripple * 0.45);
                }

                float3 wash = ClubWash(p);
                // Fog is self-coloured by the wash and warmed by nearby beams. The strobe never lights it: the
                // flash is for the subjects only (ClubFlash / SilhouetteSprite).
                // The haze falls off into the dark toward the ceiling, so the lit air reads against black.
                float ceiling = 1.0 - 0.7 * smoothstep(_ClubDark.x, _ClubDark.y, p.y);
                float3 fogCol = wash * 0.36 * ceiling + beam * 0.4;
                float a = saturate(density * _Alpha);

                float3 light = 0;
                light += beam * (0.1 + 1.25 * n * n) * _Gains.x * (0.35 + band);   // the cones, textured by the fog
                light += glow * _Gains.y;
                light += pool * _Gains.z;
                light += Sparkles(p) * lerp(_ClubWashA.rgb, _ClubWashB.rgb, ClubHash(floor(p * 1.7))) * _Gains.w * _ClubLive;
                light += LaserFan(p) * _Laser * (0.4 + 0.6 * n);

                return float4(fogCol * a + light, a);
            }
            ENDHLSL
        }
    }
}
