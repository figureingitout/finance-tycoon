// Draws the pieces of a map that turns, eight pictures at a time. See TurnPainter.cs.
Shader "Tycoon/TurningMap"
{
    Properties
    {
        _Picture0 ("", 2D) = "white" {}
        _Picture1 ("", 2D) = "white" {}
        _Picture2 ("", 2D) = "white" {}
        _Picture3 ("", 2D) = "white" {}
        _Picture4 ("", 2D) = "white" {}
        _Picture5 ("", 2D) = "white" {}
        _Picture6 ("", 2D) = "white" {}
        _Picture7 ("", 2D) = "white" {}
    }
    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" }
        Pass
        {
            Cull Off
            ZWrite Off
            ZTest Always
            Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha // Leaves colors that are already multiplied by how much of the page they cover.

            CGPROGRAM
            #pragma vertex Place
            #pragma fragment Color
            #pragma target 3.0
            #include "UnityCG.cginc"

            sampler2D _Picture0, _Picture1, _Picture2, _Picture3, _Picture4, _Picture5, _Picture6, _Picture7;

            struct Corner
            {
                float4 place : POSITION;
                fixed4 tint : COLOR;
                float3 spot : TEXCOORD0; // In the picture, and which of the eight it is.
            };

            struct Pixel
            {
                float4 place : SV_POSITION;
                fixed4 tint : COLOR;
                float3 spot : TEXCOORD0;
            };

            Pixel Place(Corner corner)
            {
                Pixel pixel;
                pixel.place = UnityObjectToClipPos(corner.place);
                pixel.tint = corner.tint;
                pixel.spot = corner.spot;
                return pixel;
            }

            fixed4 Color(Pixel pixel) : SV_Target
            {
                float2 spot = pixel.spot.xy, right = ddx(spot), down = ddy(spot);
                int picture = (int)(pixel.spot.z + 0.5);
                fixed4 color;
                if (picture < 4)
                {
                    if (picture < 2) color = picture == 0 ? tex2Dgrad(_Picture0, spot, right, down) : tex2Dgrad(_Picture1, spot, right, down);
                    else color = picture == 2 ? tex2Dgrad(_Picture2, spot, right, down) : tex2Dgrad(_Picture3, spot, right, down);
                }
                else
                {
                    if (picture < 6) color = picture == 4 ? tex2Dgrad(_Picture4, spot, right, down) : tex2Dgrad(_Picture5, spot, right, down);
                    else color = picture == 6 ? tex2Dgrad(_Picture6, spot, right, down) : tex2Dgrad(_Picture7, spot, right, down);
                }
                return color * pixel.tint;
            }
            ENDCG
        }
    }
}
