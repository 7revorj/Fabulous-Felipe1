// The strobe, caught on one sprite: drawn by ClubStrobeSubject as an additive copy of a sprite, one sorting step
// above it. It lights the sprite the way a light would, by its own colours (_Body), plus an optional flat lift
// (_Lift) and white outline (_Rim), all scaled by the current pulse (_ClubStrobe, from ClubAtmosphere). The Basement
// uses the same gentle settings for people and props (ClubAtmosphere sets them); the floor sprite (which also carries the
// back wall) is only lit above _MinY, so the floor itself never flashes, and nothing flashes the whole screen.
// Vertex alpha is respected, so blinks and fades carry through.
Shader "Ghastly/ClubFlash"
{
    Properties
    {
        _MainTex ("Sprite Texture", 2D) = "white" {}
        _Body ("Light by the sprite's colours", Range(0, 3)) = 0.8
        _Lift ("Flat body light", Range(0, 1)) = 0
        _Rim ("Outline light", Range(0, 2)) = 0
        _MinY ("No light below world y", Float) = -100000
        _RimWidth ("Outline width (world units)", Float) = 0.05

        [HideInInspector] _Color ("Tint", Color) = (1,1,1,1)
        [HideInInspector] _RendererColor ("RendererColor", Color) = (1,1,1,1)
        [HideInInspector] _AlphaTex ("External Alpha", 2D) = "white" {}
        [HideInInspector] _EnableExternalAlpha ("Enable External Alpha", Float) = 0
    }

    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Blend One One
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
                float _Body;
                float _Lift;
                float _Rim;
                float _MinY;
                float _RimWidth;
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
                float a = tex.a * i.color.a * saturate((i.ws.y - _MinY) * 8.0);

                // The outline: any neighbour (one outline-width away, in world units) that's empty.
                float dwx = ddx(i.ws.x), dwy = ddy(i.ws.y);
                float2 uvPerX = abs(dwx) > 1e-6 ? ddx(i.uv) / dwx : 0;
                float2 uvPerY = abs(dwy) > 1e-6 ? ddy(i.uv) / dwy : 0;
                float2 ox = uvPerX * _RimWidth, oy = uvPerY * _RimWidth;
                float edge = saturate(1.0 - min(min(A(i.uv + ox), A(i.uv - ox)), min(A(i.uv + oy), A(i.uv - oy))));

                float3 light = tex.rgb * _Body + _Lift + _Rim * edge;
                return half4(_ClubStrobeCol.rgb * light * (_ClubStrobe * a), 0);
            }
            ENDHLSL
        }
    }
}
