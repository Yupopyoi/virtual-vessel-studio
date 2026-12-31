// A moving backdrop (Stage detailed design 7.5): soft round lights rising slowly, out of focus, over the
// default backdrop's colors, fewer behind the avatar. Loaded from Resources so that builds include it.
Shader "VirtualVessel/Backdrop/Bokeh"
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
                float t = _Time.y * 0.03;
                float3 color = Gradient(uv.y);
                float3 tints[4] = { float3(1.00, 0.95, 0.66), float3(1.00, 0.73, 0.86), float3(0.74, 0.95, 0.85), float3(0.80, 0.78, 1.00) };

                [loop]
                for (int i = 0; i < 18; i++)
                {
                    float h = Hash(float2(i, 1.7));
                    float h2 = Hash(float2(i, 9.3));

                    // Each light rises at its own speed and comes back at the bottom; the sides are kept for them.
                    float side = h < 0.5 ? h * 0.6 : 0.4 + h * 0.6;
                    float2 center = float2(side * _Aspect + 0.05 * sin(t * 6 + i), frac(h2 + t * (0.4 + h * 0.6)) * 1.3 - 0.15);
                    float radius = 0.04 + 0.07 * Hash(float2(i, 4.4));
                    float d = length(float2(uv.x * _Aspect, uv.y) - center);
                    float disc = smoothstep(radius, radius * 0.6, d);
                    color += tints[i % 4] * disc * 0.10;
                }

                color = lerp(color, Gradient(uv.y) + float3(0.09, 0.08, 0.13), 0.5 * Calm(uv));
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
