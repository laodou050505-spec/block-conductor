// 涂鸦贴纸 / 喷漆字（界面用）：不受光（界面要清楚），透明混合。
// _Reveal 0→1：像被一罐喷漆喷出来——按噪声从左往右显现，显现的边缘先是稀疏的喷点再连成片；_Alpha 整体淡出。
// _Spray：喷漆颗粒感（边缘毛糙）。_Tint：整体染色（比如按钮按下变暗）。
Shader "CrossingChief/Sticker"
{
    Properties
    {
        _BaseMap ("贴图", 2D) = "white" {}
        _Tint ("染色", Color) = (1,1,1,1)
        _Fill ("只染白色填充（描边不变；计分数字上色用）", Color) = (1,1,1,1)
        _Reveal ("喷出来的进度", Range(0,1)) = 1
        _RevealDir ("显现方向（xy）", Vector) = (1,0.25,0,0)
        _Alpha ("透明度", Range(0,1)) = 1
        _Glow ("自发光（夜里也清楚）", Range(0,2)) = 1
        [Enum(UnityEngine.Rendering.CullMode)] _Cull ("剔除", Float) = 0
        [Toggle] _ZTestAlways ("永远在最前（提示字）", Float) = 0
        [Enum(UnityEngine.Rendering.CompareFunction)] _ZTest ("深度测试（弹出字用 Always：不被楼 / 车挡住）", Float) = 4
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            // 颜色正常混合；透明度只增不减（叠在不透明纸上的影子不能把纸“变透明” —— 头显透视按这个通道混进真实画面）
            Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
            ZWrite Off Cull [_Cull] ZTest [_ZTest]
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST; half4 _Tint, _Fill; float4 _RevealDir; half _Reveal, _Alpha, _Glow, _Cull, _ZTestAlways;
            CBUFFER_END
            struct A { float4 positionOS : POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };
            float hash12(float2 p) { float3 p3 = frac(float3(p.xyx) * 0.1031); p3 += dot(p3, p3.yzx + 33.33); return frac((p3.x + p3.y) * p3.z); }
            float vnoise(float2 p) { float2 i = floor(p), f = frac(p); f = f * f * (3 - 2 * f);
                return lerp(lerp(hash12(i), hash12(i + float2(1, 0)), f.x), lerp(hash12(i + float2(0, 1)), hash12(i + float2(1, 1)), f.x), f.y); }
            V vert(A v) { V o; UNITY_SETUP_INSTANCE_ID(v); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o); o.positionCS = TransformObjectToHClip(v.positionOS.xyz); o.uv = TRANSFORM_TEX(v.uv, _BaseMap); return o; }
            half4 frag(V i) : SV_Target
            {
                half4 c = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv) * _Tint;
                // 越接近白（三个通道里最小的那个越大）越按 _Fill 上色；深紫描边、网点几乎不受影响
                half wfill = min(c.r, min(c.g, c.b)); wfill *= wfill;
                c.rgb = lerp(c.rgb, c.rgb * _Fill.rgb, wfill);
                // 喷出来：沿方向的进度 + 大块噪声（一团一团喷） + 细颗粒（喷点）
                float2 dir = normalize(_RevealDir.xy);
                float along = dot(i.uv - 0.5, dir) / (abs(dir.x) + abs(dir.y)) + 0.5;
                float n = vnoise(i.uv * 6) * 0.35 + vnoise(i.uv * 40) * 0.12;
                float edge = _Reveal * 1.5 - 0.25;                     // 0 → 全没有，1 → 全有
                float k = smoothstep(edge, edge - 0.08, along + n - 0.25);
                float speck = step(hash12(floor(i.uv * 220)), saturate((edge + 0.12 - (along + n - 0.25)) * 3)) * step(along + n - 0.25, edge + 0.12);
                c.a *= saturate(max(k, speck * 0.85)) * _Alpha;
                c.rgb *= _Glow;
                clip(c.a - 0.003);
                return c;
            }
            ENDHLSL
        }
    }
}
