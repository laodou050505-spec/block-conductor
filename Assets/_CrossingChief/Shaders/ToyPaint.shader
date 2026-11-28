// 《街口指挥家》搪胶玩具车漆 / 镀铬 / 橡胶 / 贴花（URP，Forward）
//  - 光照：URP 标准 PBR（UniversalFragmentPBR），吃主光阴影、环境光和反射探针，反光真实
//  - 顶点色（Blender 烘焙，线性原值）：R = 环境遮蔽（门缝、轮拱、灯座压暗并变粗糙），G = 凸起程度（> 0.72 才提亮，像干扫掉漆）
//  - 物体空间细颗粒：法线微扰 + 粗糙度起伏，车漆像喷漆 / 搪胶，不是镜面
//  - 清漆：在 PBR 之外叠一层窄高光（_ClearCoat）
//  - 贴花：_Cutoff > 0 时 alpha 裁切 + AlphaToMask（配合 MSAA 边缘柔和，不用半透明排序）
Shader "CrossingChief/ToyPaint"
{
    Properties
    {
        _BaseMap ("贴图", 2D) = "white" {}
        _BaseColor ("颜色", Color) = (1,1,1,1)
        _Metallic ("金属度", Range(0,1)) = 0
        _Smoothness ("光滑度", Range(0,1)) = 0.55
        _ClearCoat ("清漆高光", Range(0,1)) = 0.3
        _ClearCoatSmooth ("清漆光滑度", Range(0.5,1)) = 0.9
        _AOStrength ("顶点 AO 强度", Range(0,1)) = 0.38
        _EdgeLift ("凸边提亮", Range(0,1)) = 1
        _EdgeColor ("凸边颜色", Color) = (0.55,0.53,0.5,1)
        _GrainScale ("颗粒尺度（物体空间）", Float) = 900
        _GrainNormal ("颗粒凹凸", Range(0,1)) = 0.12
        _GrainRough ("颗粒粗糙度起伏", Range(0,0.3)) = 0.07
        _Cutoff ("透明裁切（0 = 不透明）", Range(0,1)) = 0
        [HDR] _EmissionColor ("自发光", Color) = (0,0,0,1)
        [Enum(UnityEngine.Rendering.CullMode)] _Cull ("剔除", Float) = 2
        [Toggle] _AlphaToMask ("AlphaToMask（贴花开）", Float) = 0
        [HideInInspector] _ZOffset ("深度偏移（贴花用负数）", Float) = 0
        _Bounce ("跟节拍压扁回弹（0 = 不动）", Range(0,1)) = 0
        _Calm ("背景层（1 = 城市：按全局 _CC_Calm 降饱和、压明暗，让车更突出）", Range(0,1)) = 0
        [IntRange] _StencilRef ("轮廓模板（车 = 1：描边只画在车的外面）", Range(0,255)) = 0
        _Pop ("前景层（1 = 车：边缘高光，从柏油上浮出来）", Range(0,1)) = 0
        [HDR] _WindowGlow ("夜里窗灯颜色（只对顶点色蓝通道 > 0 的窗玻璃生效）", Color) = (0,0,0,1)
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4 _BaseColor, _EdgeColor, _EmissionColor;
            half _Metallic, _Smoothness, _ClearCoat, _ClearCoatSmooth, _AOStrength, _EdgeLift;
            float _GrainScale;
            half _GrainNormal, _GrainRough, _Cutoff, _Cull, _AlphaToMask, _ZOffset, _Bounce, _Calm, _Pop;
            half4 _WindowGlow;
        CBUFFER_END

        // 值噪声（3D），用来做细颗粒
        float hash13(float3 p) { p = frac(p * 0.1031); p += dot(p, p.zyx + 31.32); return frac((p.x + p.y) * p.z); }

        // 全局（CityFx 设置）：x = 节拍相位（拍数，连续增长），y = 压扁幅度，z = 窗灯点亮比例（0 全灭 … 1 全亮）
        float4 _CC_Beat;
        // 全局视觉层次（CityFx / 预览设置）：x = 背景降饱和，y = 背景明暗往 z 收拢的比例，z = 收拢的目标亮度，w = 车的边缘高光强度
        float4 _CC_Calm;
        // 跟节拍压扁回弹：以物体原点（楼 / 道具的落地点）为基准，竖向压、横向鼓；每个物体按位置错开一点相位
        float3 SquashWS(float3 posOS)
        {
            float3 ws = mul(UNITY_MATRIX_M, float4(posOS, 1)).xyz;
            if (_Bounce <= 0 || _CC_Beat.y <= 0) return ws;
            float3 org = float3(UNITY_MATRIX_M[0].w, UNITY_MATRIX_M[1].w, UNITY_MATRIX_M[2].w);
            float ph = frac(_CC_Beat.x + hash13(floor(org * 300)) * 0.12);
            float k = exp(-ph * 7) * _CC_Beat.y * _Bounce;
            float3 r = ws - org;
            return org + float3(r.x * (1 + k * 0.5), r.y * (1 - k), r.z * (1 + k * 0.5));
        }
        float vnoise(float3 p)
        {
            float3 i = floor(p), f = frac(p); f = f * f * (3 - 2 * f);
            return lerp(lerp(lerp(hash13(i), hash13(i + float3(1,0,0)), f.x), lerp(hash13(i + float3(0,1,0)), hash13(i + float3(1,1,0)), f.x), f.y),
                        lerp(lerp(hash13(i + float3(0,0,1)), hash13(i + float3(1,0,1)), f.x), lerp(hash13(i + float3(0,1,1)), hash13(i + float3(1,1,1)), f.x), f.y), f.z);
        }
        ENDHLSL

        Pass
        {
            Name "ToyForward"
            Tags { "LightMode"="UniversalForward" }
            Cull [_Cull]
            Stencil { Ref [_StencilRef] Comp Always Pass Replace }
            AlphaToMask [_AlphaToMask]
            Offset [_ZOffset], [_ZOffset]
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BLENDING
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BOX_PROJECTION
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float4 color : COLOR; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings
            {
                float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float3 positionWS : TEXCOORD1; float3 normalWS : TEXCOORD2;
                half4 color : TEXCOORD3; float3 positionOS : TEXCOORD4; half4 fogVertex : TEXCOORD5;
                UNITY_VERTEX_INPUT_INSTANCE_ID UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(v); UNITY_TRANSFER_INSTANCE_ID(v, o); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float3 wsq = SquashWS(v.positionOS.xyz);
                VertexPositionInputs p = (VertexPositionInputs)0; p.positionWS = wsq; p.positionCS = TransformWorldToHClip(wsq);
                o.positionCS = p.positionCS; o.positionWS = p.positionWS; o.positionOS = v.positionOS.xyz;
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.uv = TRANSFORM_TEX(v.uv, _BaseMap);
                o.color = v.color;
                half3 vl = 0;
                #if defined(_ADDITIONAL_LIGHTS_VERTEX)
                vl = VertexLighting(p.positionWS, o.normalWS);
                #endif
                o.fogVertex = half4(ComputeFogFactor(p.positionCS.z), vl);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i); UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                half4 tex = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv) * _BaseColor;
                if (_Cutoff > 0)
                {
                    // AlphaToMask 下用锐化的 alpha，MSAA 才能给出干净的边
                    half a = (tex.a - _Cutoff) / max(fwidth(tex.a), 1e-4) + 0.5;
                    tex.a = _AlphaToMask > 0 ? saturate(a) : tex.a;
                    clip(tex.a - (_AlphaToMask > 0 ? 0.01 : _Cutoff));
                }
                // 顶点色：线性原值；没有顶点色的网格 Unity 给白色（AO = 1、凸起 = 1）→ 凸起项按 0.5 中性处理
                half ao = i.color.r;
                half convex = (i.color.r > 0.999 && i.color.g > 0.999) ? 0.5 : i.color.g;
                // 金属没有漫反射、颜色全靠反射，AO 整个乘上去会把镀铬压成灰铁：金属只保留约三分之一（缝隙里还有一点暗）
                half aoK = _AOStrength / 0.38 * (1 - 0.65 * _Metallic);
                half aoMul = lerp(1, 0.62 + 0.38 * ao, aoK);
                half3 albedo = tex.rgb * aoMul;
                half edge = saturate(convex * 1.2 - 0.86) * _EdgeLift;
                albedo = 1 - (1 - albedo) * (1 - _EdgeColor.rgb * edge);          // screen 提亮

                // 细颗粒（物体空间，车在桌上移动时颗粒跟着车走）
                // 网格内部单位不一定是米（FBX 常把 100 倍缩放放在节点上）：乘上物体自身缩放，按世界尺寸算颗粒，颗粒仍跟着车走
                float objScale = length(float3(UNITY_MATRIX_M[0].x, UNITY_MATRIX_M[1].x, UNITY_MATRIX_M[2].x));
                float3 gp = i.positionOS * objScale * _GrainScale;
                float g0 = vnoise(gp), gx = vnoise(gp + float3(0.37, 0, 0)), gy = vnoise(gp + float3(0, 0.37, 0)), gz = vnoise(gp + float3(0, 0, 0.37));
                float3 grad = float3(gx - g0, gy - g0, gz - g0);
                float3 n = normalize(i.normalWS);
                float3 gw = TransformObjectToWorldDir(grad);
                n = normalize(n - (gw - n * dot(gw, n)) * _GrainNormal * 1.5);
                half smooth = saturate(_Smoothness - (g0 - 0.5) * _GrainRough * 2 - (1 - ao) * 0.1);

                InputData d = (InputData)0;
                d.positionWS = i.positionWS;
                d.positionCS = i.positionCS;
                d.normalWS = n;
                d.viewDirectionWS = GetWorldSpaceNormalizeViewDir(i.positionWS);
                d.shadowCoord = TransformWorldToShadowCoord(i.positionWS);
                d.fogCoord = i.fogVertex.x;
                d.vertexLighting = i.fogVertex.yzw;
                d.bakedGI = SampleSH(n);
                d.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.positionCS);
                d.shadowMask = half4(1, 1, 1, 1);

                SurfaceData s = (SurfaceData)0;
                s.albedo = albedo;
                s.metallic = _Metallic;
                s.smoothness = smooth;
                s.occlusion = lerp(1, ao, 0.3 * (1 - 0.6 * _Metallic));          // 颜色里已经乘过一次 AO，这里只轻压间接光，免得凹处发脏
                s.emission = _EmissionColor.rgb;
                s.alpha = 1;
                s.specular = 0;
                s.clearCoatMask = 0;

                half4 col = UniversalFragmentPBR(d, s);
                // 清漆：一层窄的 Blinn 高光 + 弱菲涅尔环境反射
                Light ml = GetMainLight(d.shadowCoord);
                float3 h = normalize(ml.direction + d.viewDirectionWS);
                half cs = exp2(_ClearCoatSmooth * 11 + 1);
                half spec = pow(saturate(dot(n, h)), cs) * (cs + 8) / 25.1;
                half fres = pow(1 - saturate(dot(n, d.viewDirectionWS)), 5);
                half3 env = GlossyEnvironmentReflection(reflect(-d.viewDirectionWS, n), d.positionWS, 1 - _ClearCoatSmooth, lerp(1, ao, 0.5), d.normalizedScreenSpaceUV);
                col.rgb += _ClearCoat * (spec * ml.color * ml.shadowAttenuation * 0.04 + env * (0.04 + 0.96 * fres) * 0.5) * lerp(1, ao, 0.5);
                // 视觉层次：城市（背景）降饱和、明暗往中间收；车（前景）加边缘高光
                if (_Calm > 0)
                {
                    half lum = dot(col.rgb, half3(0.299, 0.587, 0.114));
                    col.rgb = lerp(col.rgb, lum.xxx, _CC_Calm.x * _Calm);
                    col.rgb = lerp(col.rgb, _CC_Calm.zzz * (0.5 + lum), _CC_Calm.y * _Calm);
                }
                if (_Pop > 0)
                {
                    half rim = pow(1 - saturate(dot(n, d.viewDirectionWS)), 3);
                    col.rgb += rim * _CC_Calm.w * _Pop * half3(1, 0.97, 0.92);
                }
                // 夜里的窗灯：顶点色蓝通道 = 这扇窗的随机数（0 = 不是窗），小于点亮比例的窗亮
                half wb = i.color.b;
                if (_WindowGlow.a > 0 && wb > 0.01 && wb < 0.999 && wb < _CC_Beat.z) col.rgb += _WindowGlow.rgb * (0.75 + 0.25 * frac(wb * 37.0));
                col.rgb = MixFog(col.rgb, d.fogCoord);
                return half4(col.rgb, tex.a);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            ZWrite On ZTest LEqual ColorMask 0 Cull [_Cull]
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            float3 _LightDirection; float3 _LightPosition;
            struct A { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };
            V vert(A v)
            {
                V o; UNITY_SETUP_INSTANCE_ID(v);
                float3 ws = SquashWS(v.positionOS.xyz);
                float3 nw = TransformObjectToWorldNormal(v.normalOS);
                #if defined(_CASTING_PUNCTUAL_LIGHT_SHADOW)
                float3 ld = normalize(_LightPosition - ws);
                #else
                float3 ld = _LightDirection;
                #endif
                o.positionCS = TransformWorldToHClip(ApplyShadowBias(ws, nw, ld));
                #if UNITY_REVERSED_Z
                o.positionCS.z = min(o.positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #else
                o.positionCS.z = max(o.positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #endif
                o.uv = TRANSFORM_TEX(v.uv, _BaseMap);
                return o;
            }
            half4 frag(V i) : SV_Target
            {
                if (_Cutoff > 0) clip(SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).a * _BaseColor.a - _Cutoff);
                return 0;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ZWrite On ColorMask R Cull [_Cull]
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            struct A { float4 positionOS : POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };
            V vert(A v) { V o; UNITY_SETUP_INSTANCE_ID(v); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o); o.positionCS = TransformWorldToHClip(SquashWS(v.positionOS.xyz)); o.uv = TRANSFORM_TEX(v.uv, _BaseMap); return o; }
            half4 frag(V i) : SV_Target
            {
                if (_Cutoff > 0) clip(SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).a * _BaseColor.a - _Cutoff);
                return 0;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode"="DepthNormals" }
            ZWrite On Cull [_Cull]
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            struct A { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 positionCS : SV_POSITION; float3 normalWS : TEXCOORD0; float2 uv : TEXCOORD1; UNITY_VERTEX_OUTPUT_STEREO };
            V vert(A v) { V o; UNITY_SETUP_INSTANCE_ID(v); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o); o.positionCS = TransformWorldToHClip(SquashWS(v.positionOS.xyz)); o.normalWS = TransformObjectToWorldNormal(v.normalOS); o.uv = TRANSFORM_TEX(v.uv, _BaseMap); return o; }
            half4 frag(V i) : SV_Target
            {
                if (_Cutoff > 0) clip(SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).a * _BaseColor.a - _Cutoff);
                return half4(NormalizeNormalPerPixel(i.normalWS), 0);
            }
            ENDHLSL
        }
    }
}
