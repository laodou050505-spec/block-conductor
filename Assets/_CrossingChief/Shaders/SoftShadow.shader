// 车底接地阴影：一块柔和的椭圆暗斑（乘法混合，不写深度），让车贴住路面、和背景分开
Shader "CrossingChief/SoftShadow"
{
    Properties { _Strength ("深浅", Range(0,1)) = 0.55 }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Geometry+460" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Blend DstColor Zero
            ZWrite Off Cull Off Offset -1, -1
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial) half _Strength; CBUFFER_END
            struct A { float4 positionOS : POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };
            V vert(A v) { V o; UNITY_SETUP_INSTANCE_ID(v); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o); o.positionCS = TransformObjectToHClip(v.positionOS.xyz); o.uv = v.uv; return o; }
            half4 frag(V i) : SV_Target
            {
                float2 p = i.uv * 2 - 1;
                float d = length(p);
                half k = (1 - smoothstep(0.35, 1.0, d)) * _Strength;
                return half4((1 - k).xxx, 1);
            }
            ENDHLSL
        }
    }
}
