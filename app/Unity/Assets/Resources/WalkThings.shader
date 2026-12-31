// Paints everything on a walk that is not a building: trees, cars, people, the ground, the sky, soft shadows under feet and wheels, and the edge of a lot.
// See WalkPainter.cs. Trees and cars are drawn many at a time: the mesh holds copies, and each copy finds its place in a list.
Shader "Tycoon/WalkThings"
{
    SubShader
    {
        CGINCLUDE
        #pragma target 3.5
        #include "Assets/App/WalkLight.cginc"

        #define COPIES 12

        float4 _Where[COPIES]; // Where a copy stands, and how far it is turned around.
        float4 _Sizes[COPIES]; // How wide and high it is and how far it leans, or nothing for a copy that is not needed.
        float4 _Paints[COPIES]; // The color of a car.
        float4x4 _Joints[9];
        float4 _Clothes[6];
        float4 _Flat; // For plain colors, as a page has them.

        struct Corner
        {
            float4 place : POSITION;
            float3 normal : NORMAL;
            float4 color : COLOR; // What the fourth number means: see WalkShape.
            float2 spot : TEXCOORD0; // For a person: the joint and the color.
            float2 copy : TEXCOORD1;
        };

        struct Pixel
        {
            float4 place : SV_POSITION;
            float3 world : TEXCOORD0;
            float3 normal : TEXCOORD1;
            float4 color : TEXCOORD2;
            float2 spot : TEXCOORD3;
        };

        float3 Turned(float3 way, float angle)
        {
            float across = sin(angle), ahead = cos(angle);
            return float3(way.x * ahead + way.z * across, way.y, way.z * ahead - way.x * across);
        }

        float3 Leaning(float3 way, float angle)
        {
            float across = sin(angle), up = cos(angle);
            return float3(way.x * up - way.y * across, way.y * up + way.x * across, way.z);
        }

        float3 Standing(Corner corner, out int copy)
        {
            copy = (int)(corner.copy.x + 0.5);
            return Turned(Leaning(corner.place.xyz * _Sizes[copy].xyx, _Sizes[copy].z), _Where[copy].w) + _Where[copy].xyz;
        }

        Pixel PlaceCopy(Corner corner)
        {
            Pixel pixel;
            int copy;
            pixel.world = Standing(corner, copy);
            pixel.place = mul(UNITY_MATRIX_VP, float4(pixel.world, 1));
            pixel.normal = Turned(Leaning(corner.normal, _Sizes[copy].z), _Where[copy].w);
            pixel.color = corner.color.a > 0.5 && corner.color.a < 1.5 ? float4(_Paints[copy].rgb, 1) : corner.color;
            pixel.spot = corner.spot;
            return pixel;
        }

        float3 Joint(Corner corner) { return mul(_Joints[(int)(corner.spot.x + 0.5)], float4(corner.place.xyz, 1)).xyz; }

        Pixel PlacePerson(Corner corner)
        {
            Pixel pixel;
            pixel.world = Joint(corner);
            pixel.place = mul(UNITY_MATRIX_VP, float4(pixel.world, 1));
            pixel.normal = mul((float3x3)_Joints[(int)(corner.spot.x + 0.5)], corner.normal);
            pixel.color = float4(_Clothes[(int)(corner.spot.y + 0.5)].rgb, 0);
            pixel.spot = corner.spot;
            return pixel;
        }

        Pixel PlacePlain(Corner corner)
        {
            Pixel pixel;
            pixel.world = mul(unity_ObjectToWorld, float4(corner.place.xyz, 1)).xyz;
            pixel.place = mul(UNITY_MATRIX_VP, float4(pixel.world, 1));
            pixel.normal = corner.normal;
            pixel.color = 1;
            pixel.spot = corner.spot;
            return pixel;
        }

        float3 Facing(Pixel pixel, float3 toEye)
        {
            float3 normal = normalize(pixel.normal);
            return dot(normal, toEye) < 0 ? -normal : normal;
        }

        float4 ColorSolid(Pixel pixel) : SV_Target
        {
            float3 toEye = normalize(_Eye - pixel.world);
            if (pixel.color.a > 2.5) return Seen(pixel.color.rgb * 1.6, pixel.world);
            bool isPaint = pixel.color.a > 0.5 && pixel.color.a < 1.5, isGlass = pixel.color.a > 1.5;
            return Seen(Lit(pixel.color.rgb, isPaint ? 0.28 : isGlass ? 0.07 : 0.7, isPaint ? 0.35 : 0, Facing(pixel, toEye), toEye, pixel.world), pixel.world);
        }

        float4 ColorCloth(Pixel pixel) : SV_Target
        {
            float3 toEye = normalize(_Eye - pixel.world);
            return Seen(Lit(pixel.color.rgb, 0.85, 0, Facing(pixel, toEye), toEye, pixel.world), pixel.world);
        }

        sampler2D _Leaves;

        // Leaves let the sun through, and have soft edges.
        float4 ColorLeaves(Pixel pixel) : SV_Target
        {
            float2 leaf = tex2D(_Leaves, pixel.spot).rg;
            float edge = max(fwidth(leaf.g), 0.001), solid = saturate((leaf.g - 0.45) / edge + 0.5);
            clip(solid - 0.05);
            float3 normal = normalize(pixel.normal), paint = pixel.color.rgb * leaf.r * leaf.r;
            float sun = (saturate(dot(normal, Sun)) * 0.75 + 0.25) * SunShare(pixel.world, normal);
            return float4(Seen(paint * (SunLight / UNITY_PI * sun + Around(normal) * 0.8), pixel.world).rgb, solid);
        }

        float4 ColorGround(Pixel pixel) : SV_Target { return Seen(Lit(float3(0.024, 0.026, 0.031), 0.9, 0, float3(0, 1, 0), normalize(_Eye - pixel.world), pixel.world), pixel.world); }
        float4 ColorFlat(Pixel pixel) : SV_Target { return _Flat; }

        float4 ColorSoft(Pixel pixel) : SV_Target
        {
            float2 off = pixel.spot * 2 - 1;
            float dark = saturate(1 - dot(off, off));
            return float4(0, 0, 0, dark * _Flat.a);
        }

        struct Dome
        {
            float4 place : SV_POSITION;
            float3 way : TEXCOORD0;
        };

        Dome PlaceSky(float4 place : POSITION)
        {
            Dome pixel;
            pixel.way = place.xyz;
            pixel.place = mul(UNITY_MATRIX_VP, float4(_Eye + place.xyz * 100, 1));
#if defined(UNITY_REVERSED_Z)
            pixel.place.z = 0;
#else
            pixel.place.z = pixel.place.w * 0.99999;
#endif
            return pixel;
        }

        float4 ColorSky(Dome pixel) : SV_Target
        {
            float3 way = normalize(pixel.way), color = Sky(way);
            float sun = max(dot(way, Sun), 0);
            color += float3(1, 0.62, 0.32) * pow(sun, 60) * 0.5 + float3(1, 0.85, 0.6) * smoothstep(0.9993, 0.9997, sun) * 6;
            float2 at = way.xz / (max(way.y, 0) + 0.18) * 0.09;
            float cloud = tex2D(_Spots, at).r * 0.6 + tex2D(_Spots, at * 3.1).r * 0.4;
            color = lerp(color, float3(1, 0.86, 0.74), smoothstep(0.52, 0.78, cloud) * smoothstep(0.03, 0.25, way.y) * 0.55);
            return Shown(color);
        }

        Deep DeepCopy(Corner corner)
        {
            int copy;
            return FromSun(Standing(corner, copy));
        }

        struct DeepLeaf
        {
            float4 place : SV_POSITION;
            float deep : TEXCOORD0;
            float2 spot : TEXCOORD1;
        };

        DeepLeaf DeepLeaves(Corner corner)
        {
            int copy;
            Deep deep = FromSun(Standing(corner, copy));
            DeepLeaf pixel;
            pixel.place = deep.place;
            pixel.deep = deep.deep;
            pixel.spot = corner.spot;
            return pixel;
        }

        float4 KeepLeaves(DeepLeaf pixel) : SV_Target
        {
            clip(tex2D(_Leaves, pixel.spot).g - 0.45);
            return pixel.deep;
        }
        ENDCG

        Pass // 0: cars and trunks
        {
            Cull Off
            ColorMask RGB
            CGPROGRAM
            #pragma vertex PlaceCopy
            #pragma fragment ColorSolid
            ENDCG
        }
        Pass // 1: people
        {
            Cull Off
            ColorMask RGB
            CGPROGRAM
            #pragma vertex PlacePerson
            #pragma fragment ColorCloth
            ENDCG
        }
        Pass // 2: leaves
        {
            Cull Off
            ColorMask RGB
            AlphaToMask On
            CGPROGRAM
            #pragma vertex PlaceCopy
            #pragma fragment ColorLeaves
            ENDCG
        }
        Pass // 3: the ground beyond the city
        {
            ColorMask RGB
            Cull Off
            CGPROGRAM
            #pragma vertex PlacePlain
            #pragma fragment ColorGround
            ENDCG
        }
        Pass // 4: the sky, behind everything
        {
            ColorMask RGB
            Cull Off
            ZWrite Off
            CGPROGRAM
            #pragma vertex PlaceSky
            #pragma fragment ColorSky
            ENDCG
        }
        Pass // 5: soft shadows
        {
            ColorMask RGB
            Cull Off
            ZWrite Off
            Offset -1, -1
            Blend SrcAlpha OneMinusSrcAlpha
            CGPROGRAM
            #pragma vertex PlacePlain
            #pragma fragment ColorSoft
            ENDCG
        }
        Pass // 6: plain colors
        {
            ColorMask RGB
            Cull Off
            CGPROGRAM
            #pragma vertex PlacePlain
            #pragma fragment ColorFlat
            ENDCG
        }
        Pass // 7: cars and trunks, as the sun sees them
        {
            Cull Off
            CGPROGRAM
            #pragma vertex DeepCopy
            #pragma fragment KeepDepth
            ENDCG
        }
        Pass // 8: leaves, as the sun sees them
        {
            Cull Off
            CGPROGRAM
            #pragma vertex DeepLeaves
            #pragma fragment KeepLeaves
            ENDCG
        }
    }
}
