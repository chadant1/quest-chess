// Flowing lava: dark crust drifting over a glowing core.
Shader "QuestChess/Lava"
{
    Properties
    {
        [HDR] _Hot ("Hot", Color) = (1.6,0.55,0.08,1)
        _Warm ("Warm", Color) = (0.85,0.10,0.01,1)
        _Crust ("Crust", Color) = (0.05,0.012,0.01,1)
        _Scale ("Scale", Float) = 0.22
        _Speed ("Speed", Float) = 0.12
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
            half4 _Hot, _Warm, _Crust; float _Scale, _Speed;
            CBUFFER_END
            struct A { float4 pos : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 cs : SV_POSITION; float3 ws : TEXCOORD0; half fog : TEXCOORD1; UNITY_VERTEX_OUTPUT_STEREO };
            V vert(A i)
            {
                V o = (V)0;
                UNITY_SETUP_INSTANCE_ID(i); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.ws = TransformObjectToWorld(i.pos.xyz);
                o.cs = TransformWorldToHClip(o.ws);
                o.fog = ComputeFogFactor(o.cs.z);
                return o;
            }
            float hash(float2 p) { p = frac(p * float2(123.34, 456.21)); p += dot(p, p + 45.32); return frac(p.x * p.y); }
            float noise(float2 p)
            {
                float2 i = floor(p), f = frac(p); f = f * f * (3 - 2 * f);
                return lerp(lerp(hash(i), hash(i + float2(1,0)), f.x), lerp(hash(i + float2(0,1)), hash(i + 1), f.x), f.y);
            }
            half4 frag(V i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float t = _Time.y * _Speed;
                float2 p = float2(i.ws.x, i.ws.z + i.ws.y * 1.2) * _Scale;
                float2 q = p + 0.8 * float2(noise(p * 1.4 + t), noise(p * 1.4 - t + 7.3));
                float n = noise(q * 1.6 + float2(0, t)) * 0.65 + noise(q * 4.3 - t) * 0.35;
                float crack = 1 - abs(n * 2 - 1);
                half3 c = lerp(_Crust.rgb, _Warm.rgb, smoothstep(0.45, 0.8, crack));
                c = lerp(c, _Hot.rgb, smoothstep(0.76, 0.98, crack));
                return half4(MixFog(c, i.fog), 1);
            }
            ENDHLSL
        }
    }
}
