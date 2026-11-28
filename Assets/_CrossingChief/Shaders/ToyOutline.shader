// 车的描边（外扩背面 + 模板：只留外轮廓）：网格沿“焊接后的平滑法线”在屏幕空间往外撑 _Width 像素，只画背面 → 一圈粗细均匀的轮廓线。
// 平滑法线由导入脚本烘进描边网格的 normals（原网格硬边处法线是分开的，直接外扩会裂开）。
// 颜色 / 宽度：材质参数；全局 _CC_Outline.a > 0 时用全局值覆盖（rgb 颜色、a 像素宽），方便统一调。
Shader "CrossingChief/ToyOutline"
{
    Properties
    {
        _Color ("描边颜色", Color) = (1,0.98,0.94,1)
        _Push ("往后推（米，世界尺寸）：车身内部缝隙里的背面被车身挡住，只留外轮廓", Range(0,0.01)) = 0
        _Width ("宽度（像素，1080p 基准）", Range(0,8)) = 3.5
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry+10" }
        Pass
        {
            Name "Outline"
            Cull Front ZWrite On ZTest LEqual
            // 只画在车身像素以外：车身（ToyPaint，_StencilRef = 1）已经在模板里标了 1，这里遇到 1 就不画 → 车里面不会有白线
            Stencil { Ref 1 Comp NotEqual }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial) half4 _Color; float _Width, _Push; CBUFFER_END
            float4 _CC_Outline;
            struct A { float4 positionOS : POSITION; float3 normalOS : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 positionCS : SV_POSITION; half fog : TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };
            V vert(A v)
            {
                V o; UNITY_SETUP_INSTANCE_ID(v); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float3 ws = TransformObjectToWorld(v.positionOS.xyz);
                ws += normalize(ws - GetCameraPositionWS()) * _Push;
                float4 cs = TransformWorldToHClip(ws);
                float3 nW = TransformObjectToWorldNormal(v.normalOS);
                float2 nC = mul((float3x3)UNITY_MATRIX_VP, nW).xy;
                float w = _CC_Outline.a > 0 ? _CC_Outline.a : _Width;
                float2 px = w * (_ScreenParams.y / 1080.0) * 2.0 / _ScreenParams.xy;     // 像素 → 裁剪空间（按 1080p 等比）
                if (dot(nC, nC) > 1e-8) cs.xy += normalize(nC) * px * cs.w;
                o.positionCS = cs; o.fog = ComputeFogFactor(cs.z);
                return o;
            }
            half4 frag(V i) : SV_Target
            {
                half3 c = _CC_Outline.a > 0 ? _CC_Outline.rgb : _Color.rgb;
                return half4(MixFog(c, i.fog), 1);
            }
            ENDHLSL
        }
    }
}
