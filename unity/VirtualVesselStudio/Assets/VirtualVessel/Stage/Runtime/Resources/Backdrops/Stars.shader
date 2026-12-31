// A moving backdrop (Stage detailed design 7.5): stars that twinkle slowly over the default backdrop's colors,
// fewer behind the avatar. Loaded from Resources so that builds include it.
Shader "VirtualVessel/Backdrop/Stars"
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

            float StarLayer(float2 p, float t, float density)
            {
                float2 cell = floor(p);
                float2 local = frac(p) - 0.5;
                float h = Hash(cell);
                if (h > density)
                {
                    return 0;
                }

                float2 offset = float2(Hash(cell + 7.1), Hash(cell + 3.3)) - 0.5;
                float d = length(local - offset * 0.7);
                float twinkle = 0.5 + 0.5 * sin(t * (1.5 + h * 3) + h * 40);
                // A soft glow that twinkles around a small steady core, so stars still show on a 720-line stream.
                float glow = smoothstep(0.16, 0.0, d);
                return glow * glow * (0.35 + 0.65 * twinkle) + smoothstep(0.04, 0.0, d);
            }

            half4 Fragment(Varyings input) : SV_Target
            {
                float2 uv = input.uv;
                float t = _Time.y;
                float2 p = float2(uv.x * _Aspect, uv.y);
                float3 color = Gradient(uv.y);

                // Two layers, the far one drifting more slowly.
                float near = StarLayer(p * 18 + float2(t * 0.010, 0), t, 0.18);
                float far = StarLayer(p * 34 + float2(t * 0.004, 0), t * 0.7, 0.25) * 0.5;
                float3 starColor = lerp(float3(0.80, 0.78, 1.00), float3(1.00, 0.95, 0.70), Hash(floor(p * 18)));
                color += starColor * (near + far) * 0.8 * (1 - 0.6 * Calm(uv));
                color = lerp(color, Gradient(uv.y) + float3(0.09, 0.08, 0.13), 0.35 * Calm(uv));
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
