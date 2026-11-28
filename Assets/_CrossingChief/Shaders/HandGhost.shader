// 玩家手的剪影 = 卡通手套（11-27 第二版：用户嫌第一版丑——三角形手掌片、半透明紫色）。
// 和游戏里贴纸同一套画法：奶白底 + 深紫墨线描边，暗面叠网点。两个材质共用这个着色器：
//   填充：Cull Back，两色卡通明暗（亮面 / 暗面 + 网点）
//   描边：Cull Front，顶点沿法线外扩 _Inflate（反面外壳法）→ 外轮廓和“手指压在手掌上”的内轮廓都有墨线
// 深度压缩：把手的深度整体压到离相机最近的 2% 范围里 —— 永远画在城市前面（MR 里虚拟的楼会盖住真实的手），
// 但手自己内部的前后关系保留（手指挡手掌、手掌挡后面的手指），所以可以开深度写入、明暗也正确。
Shader "CrossingChief/HandGhost"
{
    Properties
    {
        _Color ("颜色", Color) = (0.98, 0.95, 0.87, 1)
        _Ink ("墨线 / 网点颜色", Color) = (0.15, 0.07, 0.22, 1)
        _Inflate ("外扩（米，描边用）", Float) = 0
        _Shade ("卡通明暗（填充 = 1，描边 = 0）", Float) = 1
        [Enum(UnityEngine.Rendering.CullMode)] _Cull ("剔除", Float) = 2
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent+300" "RenderPipeline"="UniversalPipeline" "IgnoreProjector"="True" }
        Pass
        {
            Name "HandGhost"
            Tags { "LightMode"="UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite On
            ZTest LEqual
            Cull [_Cull]
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Color, _Ink;
                float _Inflate, _Shade, _Cull;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float3 normalWS : TEXCOORD0; float3 positionWS : TEXCOORD1; UNITY_VERTEX_OUTPUT_STEREO };

            Varyings vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                // 描边宽度按到相机的距离放大：看起来一样粗（_Inflate = 离眼 0.5 m 时的宽度）。11-27：电脑预览相机在 1.4 m 外，固定 2.4 mm 只剩 1–2 像素
                float3 wsBase = TransformObjectToWorld(v.positionOS.xyz);
                float k = _Inflate > 0 ? max(1.0, distance(wsBase, _WorldSpaceCameraPos) / 0.5) : 0;
                float3 nWS = normalize(TransformObjectToWorldNormal(v.normalOS) + 1e-6);
                o.positionWS = wsBase + nWS * (_Inflate * k);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                // 深度压缩到最前 2%（保持手内部的先后顺序）
                float z = o.positionCS.z / o.positionCS.w;
                #if UNITY_REVERSED_Z
                    z = 1 - (1 - z) * 0.02;
                #else
                    z = -1 + (z + 1) * 0.02;
                #endif
                o.positionCS.z = z * o.positionCS.w;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                if (_Shade < 0.5) return _Ink;
                float3 n = normalize(i.normalWS);
                float3 l = normalize(float3(0.35, 1, 0.25));                       // 光从上方偏右前（和城市主光大致一致）
                float ndl = dot(n, l);
                half4 c = _Color;
                if (ndl < 0.12)
                {
                    // 暗面：颜色压暗一点 + 屏幕空间墨色网点（越背光点越大）
                    c.rgb = lerp(c.rgb, _Ink.rgb, 0.16);
                    float2 g = i.positionCS.xy / 5.0;
                    float r = saturate((0.12 - ndl) * 1.3) * 0.42 + 0.08;
                    if (length(frac(g) - 0.5) < r) c.rgb = lerp(c.rgb, _Ink.rgb, 0.45);
                }
                else if (ndl > 0.82) c.rgb = lerp(c.rgb, 1, 0.35);                  // 一小块高光
                return c;
            }
            ENDHLSL
        }
    }
}
