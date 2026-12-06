// Draws a sprite as a near-black silhouette with a coloured rim light. The rim faces the strongest nearby
// moving-head beam and takes its colour (from ClubAtmosphere's globals), a faint wash-coloured back rim comes from
// the haze above, and the whole outline flares on the strobe, which also briefly shows the sprite in its own colours (_Reveal). _Flash (set per renderer by ClubSilhouette when the
// enemy is hit) turns the body and rim white so hit feedback still reads. Vertex alpha is respected, so
// HitFlash's invulnerability blink and fades keep working. Unlit: works under the URP 2D renderer.
Shader "Ghastly/SilhouetteSprite"
{
    Properties
    {
        _MainTex ("Sprite Texture", 2D) = "white" {}
        _BodyColor ("Body", Color) = (0.025, 0.018, 0.045, 1)
        _RimWidth ("Rim width (world units)", Float) = 0.06
        _RimBoost ("Rim strength", Float) = 1.6
        _Flash ("Hit flash", Range(0, 1)) = 0
        _Reveal ("Strobe reveals the sprite's colours", Range(0, 3)) = 1.4

        [HideInInspector] _Color ("Tint", Color) = (1,1,1,1)
        [HideInInspector] _RendererColor ("RendererColor", Color) = (1,1,1,1)
        [HideInInspector] _AlphaTex ("External Alpha", 2D) = "white" {}
        [HideInInspector] _EnableExternalAlpha ("Enable External Alpha", Float) = 0
    }

    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
        Cull Off
        ZWrite Off

        Pass
        {
            HLSLPROGRAM
            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/Core2D.hlsl"
            #include "ClubCommon.hlsl"

            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile _ SKINNED_SPRITE

            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                half4 _BodyColor;
                float _RimWidth;
                float _RimBoost;
                float _Flash;
                float _Reveal;
            CBUFFER_END

            struct Attributes
            {
                float3 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_SKINNED_VERTEX_INPUTS
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float2 ws : TEXCOORD1;
                half4 color : COLOR;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes v)
            {
                UNITY_SKINNED_VERTEX_COMPUTE(v);
                SetUpSpriteInstanceProperties();
                v.positionOS = UnityFlipSprite(v.positionOS, unity_SpriteProps.xy);
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float3 ws = TransformObjectToWorld(v.positionOS);
                o.positionCS = TransformWorldToHClip(ws);
                o.ws = ws.xy;
                o.uv = v.uv;
                o.color = v.color * _Color * unity_SpriteColor;
                return o;
            }

            float A(float2 uv) { return SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv).a; }

            half4 frag(Varyings i) : SV_Target
            {
                half4 tex = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv);
                float a = tex.a * i.color.a;
                clip(a - 0.004);

                // Which way is "toward the light" in this sprite's uv space (handles flips and scale).
                float dwx = ddx(i.ws.x), dwy = ddy(i.ws.y);
                float2 uvPerX = abs(dwx) > 1e-6 ? ddx(i.uv) / dwx : 0;
                float2 uvPerY = abs(dwy) > 1e-6 ? ddy(i.uv) / dwy : 0;

                // Light from the beams, weighted by how close/inside each cone this pixel is.
                float3 col = 0; float2 dir = 0; float wsum = 0;
                int count = (int)_ClubBeamCount;
                [loop] for (int b = 0; b < count; b++)
                {
                    float along; float2 toAxis;
                    float c = ClubCone(i.ws, b, along, toAxis);
                    float d2 = dot(toAxis, toAxis);
                    float w = _ClubBeamCol[b].a * (c * 3.0 + 1.0 / (1.0 + d2 * 0.6));
                    col += _ClubBeamCol[b].rgb * w;
                    // Inside a cone the light comes from the fixture; outside it from the cone's axis.
                    float2 toFix = _ClubBeamSeg[b].xy - i.ws;
                    dir += normalize(lerp(toAxis + float2(0, 0.001), toFix, saturate(c * 2.0))) * w;
                    wsum += w;
                }
                col = wsum > 1e-4 ? col / wsum : ClubWash(i.ws);
                float strength = saturate(wsum * 0.9);
                dir = dot(dir, dir) > 1e-6 ? normalize(dir) : float2(0, 1);

                float2 off = (uvPerX * dir.x + uvPerY * dir.y) * _RimWidth;
                float key = saturate(1.0 - (A(i.uv + off) * 0.6 + A(i.uv + off * 2.0) * 0.4));      // edge facing the beam
                float back = saturate(1.0 - A(i.uv + uvPerY * _RimWidth * 1.3));                   // haze glow from above
                float2 ox = uvPerX * _RimWidth * 0.8, oy = uvPerY * _RimWidth * 0.8;
                float all = saturate(1.0 - min(min(A(i.uv + ox), A(i.uv - ox)), min(A(i.uv + oy), A(i.uv - oy))));

                float strobe = _ClubStrobe;
                float3 rim = col * key * (0.35 + strength) * _RimBoost * _ClubLive
                           + ClubWash(i.ws) * back * 0.55
                           + _ClubStrobeCol.rgb * all * strobe * 1.1;
                // The strobe catches the enemy for a moment: its real colours show through the silhouette.
                float3 body = _BodyColor.rgb + _ClubStrobeCol.rgb * (tex.rgb * _Reveal + 0.06) * strobe;

                // Hit: the silhouette blazes white (body and full outline).
                body = lerp(body, float3(1, 1, 1), _Flash * 0.85);
                rim += float3(1, 1, 1) * all * _Flash * 2.0;

                return half4(body + rim, a);
            }
            ENDHLSL
        }
    }
}
