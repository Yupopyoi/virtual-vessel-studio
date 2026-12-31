// Copies a picture with its colors multiplied by their opacity, as StreamPart.shader lays parts over the stream
// (stream parts detailed design 5). Done before the picture is made smaller, so that the colors hidden in its clear
// pixels do not show at its edges. Loaded from Resources so that builds include it.
Shader "Hidden/VirtualVessel/StreamPicture"
{
    Properties
    {
        _MainTex ("Picture", 2D) = "black" {}
    }

    SubShader
    {
        Pass
        {
            Cull Off
            ZWrite Off
            ZTest Always
            Blend Off

            HLSLPROGRAM
            #pragma vertex vert_img
            #pragma fragment Fragment
            #include "UnityCG.cginc"

            sampler2D _MainTex;

            fixed4 Fragment(v2f_img input) : SV_Target
            {
                fixed4 color = tex2D(_MainTex, input.uv);
                return fixed4(color.rgb * color.a, color.a);
            }
            ENDHLSL
        }
    }
}
