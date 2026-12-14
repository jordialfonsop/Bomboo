// The lights-off look (LightsOut): drawn on the room scan's walls, floor, ceiling and furniture, after the
// museum's opaque pieces and before its glass. It only adds alpha, so it darkens the passthrough behind it and
// leaves virtual pieces in front of the real surfaces alone. Pools of light (boxes with a soft edge) and a dim
// glow around the Explorer's feet are left open. Its values are global, set by LightsOut every frame.
Shader "Bomboo/Room Darkness"
{
    Properties
    {
        // Pushed a little behind the scanned surface, so a virtual piece resting on it is never darkened.
        _DepthFactor ("Depth offset factor", Float) = 1
        _DepthUnits ("Depth offset units", Float) = 1
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent-100" "RenderPipeline"="UniversalPipeline" "IgnoreProjector"="True" }
        Pass
        {
            Name "RoomDarkness"
            Tags { "LightMode"="UniversalForward" }
            ZWrite Off
            ZTest LEqual
            Cull Off
            Offset [_DepthFactor], [_DepthUnits]
            Blend One OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            #define POOLS 10
            float _BombooDarkness;                  // 0 = lights on, 1 = pitch black
            float4 _BombooPoolMin[POOLS];           // xyz: a lit box's corner; w: its soft edge (m)
            float4 _BombooPoolMax[POOLS];           // xyz: the other corner; w: how lit (0–1)
            float _BombooPoolCount;
            float4 _BombooPlayer;                   // xyz: the Explorer's head; w: the glow's radius (m)

            struct Attributes { float4 positionOS : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float3 world : TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };

            Varyings vert(Attributes i)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.world = TransformObjectToWorld(i.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.world);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float lit = 0;
                [unroll] for (int k = 0; k < POOLS; k++)
                {
                    if (k < (int)_BombooPoolCount)
                    {
                        float3 out3 = max(max(_BombooPoolMin[k].xyz - i.world, i.world - _BombooPoolMax[k].xyz), 0);
                        lit = max(lit, _BombooPoolMax[k].w * (1 - smoothstep(0, _BombooPoolMin[k].w, length(out3))));
                    }
                }
                float feet = length(i.world.xz - _BombooPlayer.xz);
                lit = max(lit, 0.45 * (1 - smoothstep(_BombooPlayer.w * 0.35, _BombooPlayer.w, feet)));
                return half4(0, 0, 0, _BombooDarkness * (1 - lit));
            }
            ENDHLSL
        }
    }
}
