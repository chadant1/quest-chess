// Vertex-coloured scenery with a triplanar detail texture. Built for Quest: one light, no normal maps.
Shader "QuestChess/World"
{
    Properties
    {
        [MainTexture] _Tex ("Detail texture", 2D) = "grey" {}
        [MainColor] _Tint ("Tint", Color) = (1,1,1,1)
        _Tile ("Tiles per metre", Float) = 0.3
        _Detail ("Detail strength", Range(0,1)) = 0.7
        _Mean ("Texture average brightness", Range(0.02,1)) = 0.3
        _Emit ("Emission", Float) = 0
        _Pulse ("Emission pulse", Range(0,1)) = 0
        _Sway ("Sway (metres at 10 m height)", Float) = 0
        _Caustic ("Caustics", Range(0,1)) = 0
        _Gloss ("Sparkle / gloss", Range(0,1)) = 0
        [Enum(UnityEngine.Rendering.CullMode)] _Cull ("Cull", Float) = 2
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
        TEXTURE2D(_Tex); SAMPLER(sampler_Tex);
        CBUFFER_START(UnityPerMaterial)
        float4 _Tex_ST; half4 _Tint; float _Tile; half _Detail, _Mean, _Emit, _Pulse; float _Sway; half _Caustic, _Gloss; float _Cull;
        CBUFFER_END
        float4 _QCFogLow;      // x = top height, y = 1 / depth, z = strength
        half4 _QCFogLowColor;

        float3 Swayed(float3 ws)
        {
            float h = max(0, ws.y) * 0.1;
            float t = _Time.y;
            ws.xz += _Sway * h * float2(sin(t * 0.9 + ws.x * 0.35 + ws.y * 0.25), cos(t * 0.7 + ws.z * 0.4 + ws.y * 0.2));
            return ws;
        }
        ENDHLSL

        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            Cull [_Cull]
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fog
            #pragma multi_compile_instancing

            struct Attributes { float4 pos : POSITION; float3 n : NORMAL; half4 col : COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings
            {
                float4 cs : SV_POSITION; float3 ws : TEXCOORD0; half3 n : TEXCOORD1; half3 col : TEXCOORD2; half fog : TEXCOORD3; half3 sh : TEXCOORD4;
                UNITY_VERTEX_INPUT_INSTANCE_ID UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes i)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(i); UNITY_TRANSFER_INSTANCE_ID(i, o); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.ws = Swayed(TransformObjectToWorld(i.pos.xyz));
                o.cs = TransformWorldToHClip(o.ws);
                o.n = TransformObjectToWorldNormal(i.n);
                o.col = SRGBToLinear(i.col.rgb) * _Tint.rgb;
                o.fog = ComputeFogFactor(o.cs.z);
                o.sh = SampleSH(o.n);
                return o;
            }

            half Caustics(float2 p)
            {
                float t = _Time.y * 0.6;
                float2 a = p * 1.3 + float2(sin(p.y * 1.7 + t), cos(p.x * 1.5 - t));
                float2 b = p * 1.9 - float2(cos(p.y * 1.3 - t * 1.2), sin(p.x * 1.9 + t * 0.8));
                half c = 1 - abs(sin(a.x + a.y)) * 0.5 - abs(sin(b.x - b.y)) * 0.5;
                return c * c * c * 2.6;
            }

            half4 frag(Varyings i, bool front : SV_IsFrontFace) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i); UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                half3 n = normalize(i.n) * (front ? 1 : -1);
                half3 w = abs(n); w = w * w * w; w /= (w.x + w.y + w.z);
                float3 p = i.ws * _Tile;
                half3 t = SAMPLE_TEXTURE2D(_Tex, sampler_Tex, p.zy).rgb * w.x + SAMPLE_TEXTURE2D(_Tex, sampler_Tex, p.xz).rgb * w.y + SAMPLE_TEXTURE2D(_Tex, sampler_Tex, p.xy).rgb * w.z;
                half3 albedo = i.col * lerp(1, t / _Mean, _Detail);

                Light l = GetMainLight(TransformWorldToShadowCoord(i.ws));
                half nl = saturate(dot(n, l.direction) * 0.85 + 0.15);
                half3 lit = l.color * nl * l.shadowAttenuation;
                lit += _Caustic * Caustics(i.ws.xz * 0.9 + i.ws.y * 0.4) * saturate(n.y + 0.3) * l.color * l.shadowAttenuation;
                half3 c = albedo * (lit + i.sh);
                if (_Gloss > 0)
                {
                    half3 v = normalize(GetWorldSpaceViewDir(i.ws));
                    half s = pow(saturate(dot(n, normalize(v + l.direction))), 48);
                    c += _Gloss * (s * l.color + pow(1 - saturate(dot(n, v)), 4) * 0.35 * i.sh);
                }
                c += i.col * _Emit * (1 - _Pulse * (0.5 + 0.5 * sin(_Time.y * 1.6 + i.ws.x * 0.7 + i.ws.z * 0.5)));
                c = MixFog(c, i.fog);
                half low = saturate((_QCFogLow.x - i.ws.y) * _QCFogLow.y) * _QCFogLow.z;
                return half4(lerp(c, _QCFogLowColor.rgb, low), 1);
            }
            ENDHLSL
        }
        Pass
        {
            Tags { "LightMode"="ShadowCaster" }
            ColorMask 0
            Cull [_Cull]
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            float3 _LightDirection;
            struct A { float4 pos : POSITION; float3 n : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            float4 vert(A i) : SV_POSITION
            {
                UNITY_SETUP_INSTANCE_ID(i);
                float3 ws = Swayed(TransformObjectToWorld(i.pos.xyz));
                float4 c = TransformWorldToHClip(ApplyShadowBias(ws, TransformObjectToWorldNormal(i.n), _LightDirection));
                return ApplyShadowClamping(c);
            }
            half4 frag() : SV_Target { return 0; }
            ENDHLSL
        }
    }
}
