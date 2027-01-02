// What a lens and an eye add to a walk: shade in corners, light that spills over from bright windows, and the change from real light to the colors of a page.
// See WalkPainter.cs. Everything here is drawn over the whole picture.
Shader "Tycoon/WalkLens"
{
    SubShader
    {
        CGINCLUDE
        #pragma target 3.5
        #include "UnityCG.cginc"

        sampler2D _Light; // The walk as it is, with how far away each dot is.
        sampler2D _From; // What a pass works on.
        sampler2D _Shade, _Spill;
        float4 _Dot; // The size of a dot of what it reads.
        float4 _Lens; // How far the picture reaches to the right and up, one meter ahead. Then its height in dots, and how large a place shades another, 1 outside and less in a room.

        struct Pixel
        {
            float4 place : SV_POSITION;
            float2 at : TEXCOORD0;
        };

        Pixel Place(float4 place : POSITION)
        {
            Pixel pixel;
            pixel.at = place.xz * 0.5 + 0.5;
            pixel.place = float4(place.xz, 0.5, 1);
        #if UNITY_UV_STARTS_AT_TOP
            pixel.place.y = -pixel.place.y;
        #endif
            return pixel;
        }

        float3 Point(float2 at)
        {
            float far = tex2Dlod(_Light, float4(at, 0, 0)).a;
            return normalize(float3((at * 2 - 1) * _Lens.xy, 1)) * far;
        }

        // Looks at eight places nearby. Those in front of the surface keep light away from it.
        float4 Shade(Pixel pixel) : SV_Target
        {
            float3 here = Point(pixel.at);
            if (here.z > 70 || here.z < 0.2) return 1; // The sky, and leaves.
            float3 left = here - Point(pixel.at - float2(_Dot.x, 0)), right = Point(pixel.at + float2(_Dot.x, 0)) - here;
            float3 down = here - Point(pixel.at - float2(0, _Dot.y)), up = Point(pixel.at + float2(0, _Dot.y)) - here;
            float3 normal = normalize(cross(abs(up.z) < abs(down.z) ? up : down, abs(right.z) < abs(left.z) ? right : left));
            if (dot(normal, here) > 0) normal = -normal;
            float2 cell = floor(pixel.place.xy);
            float turn = frac(52.9829189 * frac(dot(cell, float2(0.06711056, 0.00583715)))) * 6.2831853, reach = 0.85 * _Lens.w / here.z;
            float dark = 0;
            for (int i = 0; i < 8; i++)
            {
                float angle = turn + i * 2.399963, far = sqrt((i + 0.5) / 8);
                float2 to = pixel.at + float2(cos(angle), sin(angle)) * far * min(reach, 0.16) / (_Lens.xy * 2);
                float3 way = Point(to) - here;
                float size = dot(way, way);
                dark += max(0, dot(way, normal) - 0.012 - here.z * 0.0016) / (size + 0.03) * saturate(1.6 - size / _Lens.w);
            }
            float light = saturate(1 - dark * 0.3 * _Lens.w);
            return lerp(light, 1, smoothstep(45, 70, here.z));
        }

        float4 Soft(Pixel pixel) : SV_Target
        {
            float here = tex2Dlod(_Light, float4(pixel.at, 0, 0)).a, sum = 0, all = 0;
            for (int i = 0; i < 16; i++)
            {
                float2 to = pixel.at + (float2(i % 4, i / 4) - 1.5) * _Dot.xy;
                float weighs = 0.001 + saturate(1 - abs(tex2Dlod(_Light, float4(to, 0, 0)).a - here) / (0.12 + here * 0.03));
                sum += tex2Dlod(_From, float4(to, 0, 0)).r * weighs;
                all += weighs;
            }
            return sum / all;
        }

        // Four neighbors at once, only what is brighter than a sunny wall.
        float4 Bright(Pixel pixel) : SV_Target
        {
            float3 sum = 0;
            for (int i = 0; i < 4; i++)
            {
                float3 light = tex2Dlod(_From, float4(pixel.at + (float2(i % 2, i / 2) * 2 - 1) * _Dot.xy, 0, 0)).rgb;
                float most = max(light.r, max(light.g, light.b));
                sum += light * saturate((most - 0.75) / 0.75) / (1 + most * 0.25);
            }
            return float4(sum * 0.25, 1);
        }

        float4 Smaller(Pixel pixel) : SV_Target
        {
            float3 sum = tex2Dlod(_From, float4(pixel.at, 0, 0)).rgb * 4;
            for (int i = 0; i < 4; i++) sum += tex2Dlod(_From, float4(pixel.at + (float2(i % 2, i / 2) * 2 - 1) * _Dot.xy, 0, 0)).rgb;
            return float4(sum / 8, 1);
        }

        // Added to the next larger one.
        float4 Larger(Pixel pixel) : SV_Target
        {
            float3 sum = 0;
            for (int i = 0; i < 4; i++)
            {
                float2 way = float2(i % 2, i / 2) * 2 - 1;
                sum += tex2Dlod(_From, float4(pixel.at + way * _Dot.xy * 0.5, 0, 0)).rgb * 2 + tex2Dlod(_From, float4(pixel.at + (i < 2 ? float2(way.x, 0) : float2(0, way.x)) * _Dot.xy, 0, 0)).rgb;
            }
            return float4(sum / 12, 1);
        }

        float3 Curve(float3 x)
        {
            float3 x2 = x * x, x4 = x2 * x2;
            return 15.5 * x4 * x2 - 40.14 * x4 * x + 31.96 * x4 - 6.868 * x2 * x + 0.4298 * x2 + 0.1191 * x - 0.00232;
        }

        // Bright light turns pale instead of garish, as in the pictures of the map. This is the AgX curve that Blender uses too, with more contrast. Gives colors as a page has them.
        float4 Shown(Pixel pixel) : SV_Target
        {
            float4 light = tex2Dlod(_Light, float4(pixel.at, 0, 0));
            float shade = light.a > 70 ? 1 : tex2Dlod(_Shade, float4(pixel.at, 0, 0)).r;
            float3 color = light.rgb * lerp(float3(shade, shade, shade), float3(1, 1, 1), saturate(light.rgb * 0.35)); // What shines keeps its light.
            color += tex2Dlod(_Spill, float4(pixel.at, 0, 0)).rgb * 0.16;
            color *= 1.5;
            color = mul(color, float3x3(0.6274, 0.0691, 0.0164, 0.3293, 0.9195, 0.0880, 0.0433, 0.0113, 0.8956));
            color = mul(color, float3x3(0.856627153, 0.137318973, 0.111898213, 0.095121241, 0.761241991, 0.076799419, 0.048251606, 0.101439036, 0.811302368));
            color = Curve(saturate((log2(max(color, 1e-10)) + 12.47393) / 16.499999));
            color = pow(max(color, 0), 1.3); // The contrast.
            color = lerp(dot(color, float3(0.2126, 0.7152, 0.0722)).xxx, color, 1.3);
            color = mul(color, float3x3(1.127100582, -0.141329763, -0.141329763, -0.110606643, 1.157823702, -0.110606643, -0.016493939, -0.016493939, 1.251936407));
            color = pow(max(color, 0), 2.2);
            color = mul(color, float3x3(1.6605, -0.1246, -0.0182, -0.5876, 1.1329, -0.1006, -0.0728, -0.0083, 1.1187));
            color = pow(saturate(color), 1 / 2.2);
            float noise = frac(52.9829189 * frac(dot(floor(pixel.place.xy), float2(0.06711056, 0.00583715)))) - 0.5;
            return float4(color + noise / 255, 1); // Less than one step of a color, so that the sky has no bands.
        }
        ENDCG

        Pass // 0: shade in corners
        {
            Cull Off
            ZWrite Off
            ZTest Always
            CGPROGRAM
            #pragma vertex Place
            #pragma fragment Shade
            ENDCG
        }
        Pass // 1: the same, softer
        {
            Cull Off
            ZWrite Off
            ZTest Always
            CGPROGRAM
            #pragma vertex Place
            #pragma fragment Soft
            ENDCG
        }
        Pass // 2: only what is bright
        {
            Cull Off
            ZWrite Off
            ZTest Always
            CGPROGRAM
            #pragma vertex Place
            #pragma fragment Bright
            ENDCG
        }
        Pass // 3: half as large
        {
            Cull Off
            ZWrite Off
            ZTest Always
            CGPROGRAM
            #pragma vertex Place
            #pragma fragment Smaller
            ENDCG
        }
        Pass // 4: twice as large, added
        {
            Cull Off
            ZWrite Off
            ZTest Always
            Blend One One
            CGPROGRAM
            #pragma vertex Place
            #pragma fragment Larger
            ENDCG
        }
        Pass // 5: all of it together
        {
            Cull Off
            ZWrite Off
            ZTest Always
            CGPROGRAM
            #pragma vertex Place
            #pragma fragment Shown
            ENDCG
        }
    }
}
