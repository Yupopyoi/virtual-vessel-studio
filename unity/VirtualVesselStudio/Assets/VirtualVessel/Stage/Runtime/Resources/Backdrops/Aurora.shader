// A moving backdrop (Stage detailed design 7.5): slow bands of pastel light flowing across the top, like an
// aurora, over the default backdrop's colors. Loaded from Resources so that builds include it.
Shader "VirtualVessel/Backdrop/Aurora"
{
    Properties
    {
        _Aspect ("Width / height of the quad", Float) = 1.7778
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" "RenderPipeline" = "UniversalPipeline" }

        Pass
        {
            Cull Off
            ZWrite On

            HLSLPROGRAM
            #pragma vertex Vertex
            #pragma fragment Fragment
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _Aspect;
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
                output.uv = input.uv;
                return output;
            }

            // The default backdrop's colors (DefaultBackdrop): plum at the top, indigo, navy at the bottom.
            float3 Gradient(float v)
            {
                float3 top = float3(0.17, 0.12, 0.24);
                float3 middle = float3(0.11, 0.10, 0.20);
                float3 bottom = float3(0.06, 0.08, 0.16);
                return v > 0.5 ? lerp(middle, top, smoothstep(0, 1, (v - 0.5) * 2)) : lerp(bottom, middle, smoothstep(0, 1, v * 2));
            }

            // How much calmer it is behind the avatar, in the middle: 1 there, 0 at the sides.
            float Calm(float2 uv)
            {
                float2 d = uv - 0.5;
                return exp(-(d.x * d.x * 9) - (d.y * d.y * 5));
            }

            float Hash(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            half4 Fragment(Varyings input) : SV_Target
            {
                float2 uv = input.uv;
                float t = _Time.y * 0.05;
                float3 color = Gradient(uv.y);
                float x = uv.x * _Aspect;

                // Three bands, each a wave that drifts on its own; brighter toward the top.
                float3 tints[3] = { float3(0.55, 0.95, 0.80), float3(1.00, 0.70, 0.88), float3(0.75, 0.72, 1.00) };
                [unroll]
                for (int i = 0; i < 3; i++)
                {
                    float phase = i * 2.1;
                    float center = 0.72 - i * 0.09 + 0.06 * sin(x * (1.3 + i * 0.4) + t * (3 + i) + phase) + 0.03 * sin(x * 3.7 - t * 5 + phase);
                    float band = exp(-pow((uv.y - center) / (0.05 + 0.02 * sin(x * 2 + t * 4 + phase)), 2));
                    float shimmer = 0.6 + 0.4 * sin(x * 9 + t * 11 + phase);
                    color += tints[i] * band * shimmer * 0.22 * smoothstep(0.25, 0.9, uv.y);
                }

                color = lerp(color, Gradient(uv.y) + float3(0.09, 0.08, 0.13), 0.45 * Calm(uv));
                // The colors are DefaultBackdrop's, which are sRGB values in an sRGB texture; in the project's linear
                // color space they are converted, or they come out pale.
                #if !defined(UNITY_COLORSPACE_GAMMA)
                color = SRGBToLinear(saturate(color));
                #endif
                return half4(color, 1);
            }
            ENDHLSL
        }
    }
}
