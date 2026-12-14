// The "you can grab this" glow: a shell slightly outside the object, bright at its silhouette and faint across its
// face, added over it. GrabHint pulses _Alpha. In Resources so it ships without a material asset.
Shader "Bomboo/Grab Glow"
{
    Properties
    {
        _Colour ("Colour", Color) = (1, 0.8, 0.35, 1)
        _Alpha ("Alpha", Range(0, 1)) = 0.6
        _Grow ("Grow (m)", Float) = 0.004
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent+10" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Name "GrabGlow"
            Tags { "LightMode" = "UniversalForward" }
            Blend One One
            ZWrite Off
            ZTest LEqual
            Cull Back
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
            half4 _Colour;
            half _Alpha;
            float _Grow;
            CBUFFER_END
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float3 normalWS : TEXCOORD0; float3 viewWS : TEXCOORD1; UNITY_VERTEX_OUTPUT_STEREO };
            Varyings vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float3 n = TransformObjectToWorldNormal(v.normalOS);
                float3 p = TransformObjectToWorld(v.positionOS.xyz) + n * _Grow;
                o.positionCS = TransformWorldToHClip(p);
                o.normalWS = n;
                o.viewWS = GetWorldSpaceViewDir(p);
                return o;
            }
            half4 frag(Varyings i) : SV_Target
            {
                half rim = 1 - saturate(abs(dot(normalize(i.normalWS), normalize(i.viewWS))));
                half k = (0.18 + rim * rim * 1.4) * _Alpha;
                return half4(_Colour.rgb * k, 0);
            }
            ENDHLSL
        }
    }
}
