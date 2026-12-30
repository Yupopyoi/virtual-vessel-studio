// A transition over the whole stream (Stage detailed design 7.8): a picture or a video with its own opacity, or the
// stream as it last looked, which is solid whatever its alpha says. Unlike a part's, the colors are not multiplied by
// their opacity. Loaded from Resources so that builds include it.
Shader "VirtualVessel/StreamTransition"
{
    Properties
    {
        _MainTex ("Transition", 2D) = "black" {}
        _Opacity ("Opacity", Range(0, 1)) = 1
        _Solid ("Solid", Range(0, 1)) = 0
    }

    SubShader
    {
        // After the parts, which are transparent too.
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent+100" "RenderPipeline" = "UniversalPipeline" }

        Pass
        {
            // Both faces: the layer's mirrored axes would otherwise cull the quad.
            Cull Off
            ZWrite Off
            Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma vertex Vertex
            #pragma fragment Fragment
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                float _Opacity;
                float _Solid;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            Varyings Vertex(Attributes input)
            {
                Varyings output;
                output.positionHCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = TRANSFORM_TEX(input.uv, _MainTex);
                return output;
            }

            half4 Fragment(Varyings input) : SV_Target
            {
                half4 color = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv);
                return half4(color.rgb, max(color.a, _Solid) * _Opacity);
            }
            ENDHLSL
        }
    }
}
