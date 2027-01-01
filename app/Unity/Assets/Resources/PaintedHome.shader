// Paints the walls, the roof and the front door of a home in other colors. See Pictures.cs and art/marks.py.
Shader "Tycoon/PaintedHome"
{
    Properties
    {
        _MainTex ("", 2D) = "white" {}
        _Mark ("", 2D) = "black" {}
    }
    SubShader
    {
        Pass
        {
            Cull Off
            ZWrite Off
            ZTest Always
            Blend Off

            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment Color
            #pragma target 3.0
            #include "UnityCG.cginc"

            sampler2D _MainTex, _Mark;

            // The colors before and after for red, green and blue in the mark, already in linear light. In the fourth number of a new color: 1 if it changes.
            float4 _Old0, _Old1, _Old2, _New0, _New1, _New2;

            // Light and shadow stay: the picture is divided by the old color and multiplied by the new one. What would get brighter than
            // white runs softly into it, and a little of the light that is lost that way whitens the color, as on a photo.
            float3 Paint(float3 seen, float4 before, float4 after)
            {
                float3 lit = seen * (after.rgb + 0.004) / (before.rgb + 0.004);

                // A strong color such as brick red has almost no blue, and dividing by that turns mortar and white frames blue.
                // So there the old color is taken out as far as the picture shows it, the new one comes in, and all else stays. What stays is nearly gray,
                // or tiles that are a little redder or browner than the others would come out purple and green.
                float high = max(before.r, max(before.g, before.b)), low = min(before.r, min(before.g, before.b));
                float3 top = step(high, before.rgb), bottom = step(before.rgb, low);
                float there = max(0, dot(seen, top) / dot(top, float3(1, 1, 1)) - dot(seen, bottom) / dot(bottom, float3(1, 1, 1))) / max(high - low, 0.001);
                float3 rest = seen - there * before.rgb;
                rest = lerp(rest, dot(rest, float3(1, 1, 1)) / 3, 0.85);
                lit = lerp(lit, max(0, rest + there * after.rgb), smoothstep(0.35, 0.7, (high - low) / (high + 0.004)));
                float most = max(lit.r, max(lit.g, lit.b)), least = 0.15, held = most;
                if (most > least) held = least + (1 - least) * (1 - exp(-(most - least) / (1 - least)));
                float brighter = max(after.r, max(after.g, after.b)) / max(before.r, max(before.g, before.b)) - 1;
                return lit * held / max(most, 0.0001) + min(most - held, 1) * 0.1 * saturate(brighter);
            }

            float4 Color(v2f_img pixel) : SV_Target
            {
                float4 color = tex2D(_MainTex, pixel.uv), mark = tex2D(_Mark, pixel.uv);
                float3 seen = color.rgb;
                #ifdef UNITY_COLORSPACE_GAMMA
                seen = GammaToLinearSpace(seen);
                #else
                mark.rgb = LinearToGammaSpace(mark.rgb);
                #endif

                // Behind the edge of a home the mark repeats the nearest color, where the picture only has the shadow.
                float3 part = mark.rgb * saturate(mark.a * 4) * float3(_New0.a, _New1.a, _New2.a);
                part /= max(1, part.r + part.g + part.b);
                float3 painted = seen + part.r * (Paint(seen, _Old0, _New0) - seen) + part.g * (Paint(seen, _Old1, _New1) - seen) + part.b * (Paint(seen, _Old2, _New2) - seen);
                painted = saturate(painted);
                #ifdef UNITY_COLORSPACE_GAMMA
                painted = LinearToGammaSpace(painted);
                #endif
                return float4(painted, color.a);
            }
            ENDCG
        }
    }
}
