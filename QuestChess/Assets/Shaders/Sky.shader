// One skybox for every world: gradient, sun, drifting clouds, stars or an underwater surface.
Shader "QuestChess/Sky"
{
    Properties
    {
        _Top ("Top", Color) = (0.05,0.18,0.5,1)
        _Mid ("Horizon", Color) = (0.6,0.78,0.95,1)
        _Low ("Below horizon", Color) = (0.7,0.8,0.9,1)
        _Curve ("Gradient power", Float) = 0.6
        [HDR] _SunColor ("Sun colour", Color) = (1,0.9,0.7,1)
        _SunDir ("Sun direction", Vector) = (0.3,0.5,0.6,0)
        _SunSize ("Sun size", Range(0,0.1)) = 0.02
        _SunGlow ("Sun glow", Range(0,1)) = 0.4
        _Clouds ("Clouds", Range(0,1)) = 0
        _CloudColor ("Cloud colour", Color) = (1,1,1,1)
        _Stars ("Stars", Range(0,1)) = 0
        _Surface ("Underwater surface", Range(0,1)) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" }
        Cull Off ZWrite Off
        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
            half4 _Top, _Mid, _Low, _SunColor, _CloudColor; float4 _SunDir; float _Curve; half _SunSize, _SunGlow, _Clouds, _Stars, _Surface;
            CBUFFER_END
            struct A { float4 pos : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 cs : SV_POSITION; float3 d : TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };
            V vert(A i)
            {
                V o = (V)0;
                UNITY_SETUP_INSTANCE_ID(i); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.cs = TransformObjectToHClip(i.pos.xyz);
                o.d = i.pos.xyz;
                return o;
            }
            float hash(float2 p) { p = frac(p * float2(123.34, 456.21)); p += dot(p, p + 45.32); return frac(p.x * p.y); }
            float hash3(float3 p) { p = frac(p * 0.3183099 + 0.1); p *= 17; return frac(p.x * p.y * p.z * (p.x + p.y + p.z)); }
            float noise(float2 p)
            {
                float2 i = floor(p), f = frac(p); f = f * f * (3 - 2 * f);
                return lerp(lerp(hash(i), hash(i + float2(1,0)), f.x), lerp(hash(i + float2(0,1)), hash(i + 1), f.x), f.y);
            }
            half4 frag(V i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float3 d = normalize(i.d);
                half3 c = d.y > 0 ? lerp(_Mid.rgb, _Top.rgb, pow(saturate(d.y), _Curve)) : lerp(_Mid.rgb, _Low.rgb, saturate(-d.y * 6));
                if (_Stars > 0)
                {
                    float3 g = d * 90; float3 cell = floor(g); float h = hash3(cell);
                    float s = saturate(1 - length(frac(g) - 0.5) * 2.6);
                    c += _Stars * step(0.982, h) * s * s * (0.6 + 1.6 * frac(h * 913.7)) * lerp(half3(1,0.8,0.65), half3(0.7,0.85,1), frac(h * 377));
                    float band = saturate(1 - abs(dot(d, normalize(float3(0.4,0.6,-0.5)))) * 3);
                    c += _Stars * band * band * noise(d.xy * 6 + d.z * 5) * half3(0.10,0.06,0.16);
                }
                float sd = saturate(dot(d, normalize(_SunDir.xyz)));
                c += _SunColor.rgb * (smoothstep(1 - _SunSize * 0.02, 1 - _SunSize * 0.012, sd) * step(0.0001, _SunSize) + _SunGlow * (pow(sd, 6) * 0.25 + pow(sd, 60) * 0.5));
                if (_Clouds > 0 && d.y > 0.01)
                {
                    float2 p = d.xz / (d.y + 0.18) * 1.6 + _Time.y * 0.008;
                    float n = noise(p) * 0.5 + noise(p * 2.1 + 4) * 0.28 + noise(p * 4.7 - 2) * 0.15 + noise(p * 9.1) * 0.07;
                    c = lerp(c, _CloudColor.rgb + _SunColor.rgb * pow(sd, 4) * 0.3, smoothstep(0.62 - _Clouds * 0.35, 0.85 - _Clouds * 0.2, n) * smoothstep(0.01, 0.2, d.y));
                }
                if (_Surface > 0 && d.y > 0.05)
                {
                    float2 p = d.xz / d.y * 2.2; float t = _Time.y * 0.35;
                    float r = noise(p + t) + noise(p * 2.3 - t * 1.4) * 0.6;
                    c += _Surface * _SunColor.rgb * pow(1 - abs(r - 0.8), 6) * smoothstep(0.05, 0.8, d.y) * 0.6;
                }
                return half4(c, 1);
            }
            ENDHLSL
        }
    }
}
