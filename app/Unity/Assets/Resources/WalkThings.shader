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
        float4 _Sizes[COPIES]; // How wide and high it is and how far it leans, or nothing for a copy that is not needed. Then 1 for red leaves.
        float4 _Paints[COPIES]; // The color of a car.
        float4x4 _Joints[13];
        float4 _Clothes[7];
        float4 _Flat; // For plain colors.

        struct Corner
        {
            float4 place : POSITION;
            float3 normal : NORMAL;
            float4 color : COLOR; // What the fourth number means: see WalkShape.
            float2 spot : TEXCOORD0; // For a person: both joints as first + 16 x second, and the color. See WalkPeople.cs.
            float2 copy : TEXCOORD1;
        };

        struct Pixel
        {
            float4 place : SV_POSITION;
            float3 world : TEXCOORD0;
            float3 normal : TEXCOORD1;
            float4 color : TEXCOORD2;
            float2 spot : TEXCOORD3;
            float4 part : TEXCOORD4; // Of a car, see WalkShape.Body.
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
            pixel.part = corner.color;
            pixel.color = (corner.color.a > 0.5 && corner.color.a < 1.5) || (corner.color.a > 3.5 && corner.color.a < 5.5) ? float4(_Paints[copy].rgb, 1) : corner.color;
            if (_Sizes[copy].w > 0.5 && corner.color.g > corner.color.r) pixel.color.rgb = corner.color.ggg * float3(1.75, 0.34, 0.2);
            pixel.spot = corner.spot;
            return pixel;
        }

        Pixel PlacePerson(Corner corner)
        {
            Pixel pixel;
            int both = (int)(corner.spot.x + 0.5), second = both / 16, first = both - second * 16, color = (int)(corner.spot.y + 0.5);
            float4x4 bone = _Joints[first] * corner.color.y + _Joints[second] * (1 - corner.color.y); // The share of the first one.
            pixel.world = mul(bone, float4(corner.place.xyz, 1)).xyz;
            pixel.place = mul(UNITY_MATRIX_VP, float4(pixel.world, 1));
            pixel.normal = mul((float3x3)bone, corner.normal);
            pixel.color = float4(_Clothes[color].rgb, 0);
            float tint = corner.color.z;
            if (color == 0) pixel.color.rgb *= 1 - tint * float3(0.22, 0.56, 0.52); // Lips and cheeks.
            else if (color == 5 && tint > 0.5) pixel.color.rgb = float3(0.5, 0.48, 0.45); // The white of an eye.
            else if (color == 4 && tint > 0.5) pixel.color.rgb = float3(0.012, 0.007, 0.004);
            pixel.part = float4(corner.color.x, tint, color, 0);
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
            pixel.part = 0;
            pixel.spot = corner.spot;
            return pixel;
        }

        float3 Facing(Pixel pixel, float3 toEye)
        {
            float3 normal = normalize(pixel.normal);
            return dot(normal, toEye) < 0 ? -normal : normal;
        }

        // 1 between two edges, with a soft border as wide as a dot of the screen.
        float Within(float value, float low, float high)
        {
            float soft = fwidth(value) + 0.0005;
            return saturate((value - low) / soft + 0.5) * saturate((high - value) / soft + 0.5);
        }

        // What stands in a shop gets the light of that room, and shows its lamps, its walls and the window. The last number of _Flat is how high the ceiling is.
        float3 Shown(float3 paint, float rough, float metal, float3 normal, float3 toEye, float3 world)
        {
            if (_Flat.a <= 0) return Lit(paint, rough, metal, normal, toEye, world);
            float3 back = reflect(-toEye, normal), plain = paint * (1 - metal), mirror = lerp(float3(0.04, 0.04, 0.04), paint, metal);
            float high = max(_Flat.a - world.y, 0.1), up = max(back.y, 0.001), away = length(back.xz) * high / up, soft = 0.03 + rough * 1.2;
            float strip = abs(frac((world.x + back.x * high / up) / 3) - 0.5) * 3; // Rows of lamps, three meters apart.
            float lamps = (1 - smoothstep(0.08, 0.1 + soft, strip)) * saturate(0.1 / (0.1 + soft) * 1.6);
            float3 there = lerp(0.35, 0.75, smoothstep(-0.1, 0.25, back.y)) * _Flat.rgb;
            there = lerp(there * (0.55 + 0.45 * smoothstep(-1, -0.05, back.y)), _Flat.rgb * (0.8 + 7 * lamps), smoothstep(14, 7, away) * step(0.001, back.y));
            float grazing = 1 - saturate(dot(normal, toEye)), grazing2 = grazing * grazing;
            float3 shine = mirror + (max((1 - rough).xxx, mirror) - mirror) * grazing2 * grazing2 * grazing;
            return plain * _Flat.rgb * (0.68 + 0.38 * normal.y) + shine * there * (1 - 0.5 * rough);
        }

        // The body and the windows of a car, with everything on them that needs no shape of its own.
        float4 ColorCar(Pixel pixel, float3 toEye)
        {
            float apart = frac(pixel.part.a) * 10, along = pixel.spot.x, high = pixel.spot.y, aside = abs(pixel.part.x), lamp = pixel.part.y, end = pixel.part.z, share = along / apart;
            float3 normal = Facing(pixel, toEye), paint = pixel.color.rgb, shines = 0;
            float rough = 0.22, metal = 0.3;
            if (pixel.part.a > 4.95)
            {
                // Frames: beside the windshield and the rear window, and between the doors.
                float frame = Within(aside, 0.885, 0.955) * step(high, 10);
                frame = max(frame, step(0.9, aside) * max(Within(share, 0.44, 0.475), Within(share, 0.02, 0.055)));
                paint = lerp(float3(0.004, 0.006, 0.008), paint * 0.9, frame * step(0.02, frame));
                rough = lerp(0.05, 0.25, frame);
                metal *= frame;
            }
            else
            {
                float side = step(0.93, aside), front = step(0, end), from = abs(end);
                float gap = side * step(0.3, high) * max(max(Within(share, 0.085, 0.09), Within(share, 0.45, 0.455)), Within(share, 0.84, 0.845));
                gap = max(gap, step(0.32, from) * step(aside, 0.93) * step(0.55, normal.y) * Within(aside, 0.80, 0.812));
                gap = max(gap, front < 0.5 ? step(aside, 0.8) * Within(lamp, 0.07, 0.078) * step(from, 0.3) : step(aside, 0.8) * Within(from, 0.17, 0.178) * step(0.5, normal.y));
                float handle = side * Within(high, 0.80, 0.822) * max(Within(share, 0.12, 0.18), Within(share, 0.485, 0.545));
                paint = lerp(paint, paint * 0.12, saturate(gap + handle * 0.7));

                float2 wheel = float2(min(abs(along), abs(along - apart)), high - 0.34);
                float arch = side * (1 - smoothstep(0.395, 0.402 + fwidth(length(wheel)), length(wheel)));
                float low = max(1 - smoothstep(0.285, 0.295, high), step(from, 0.45) * step(aside, 0.86) * (1 - smoothstep(-0.29, -0.28, lamp))), grille = front * step(from, 0.3) * Within(aside, -1, 0.62) * Within(lamp, -0.24, -0.075);
                float dark = max(max(arch, low), grille);
                paint = lerp(paint, float3(0.006, 0.006, 0.007) * (1 + grille * 5 * step(0.5, frac(high * 36))), dark);
                rough = lerp(rough, 0.6, dark);
                metal *= 1 - dark;

                // A plate at the back, and lamps around the corners.
                float plate = (1 - front) * step(from, 0.25) * Within(aside, -1, 0.3) * Within(lamp, -0.24, -0.13);
                paint = lerp(paint, float3(0.5, 0.5, 0.47), plate);
                float lamps = step(from, 0.34) * Within(aside, 0.52, 2) * Within(lamp, -0.045, 0.045);
                paint = lerp(paint, front > 0.5 ? float3(0.25, 0.25, 0.26) : float3(0.10, 0.004, 0.003), lamps);
                rough = lerp(rough, 0.08, lamps);
                shines = front > 0.5 ? float3(3.6, 3.1, 2.3) * lamps * Within(lamp, -0.012, 0.03) : float3(2.6, 0.07, 0.035) * step(from, 0.34) * max(Within(aside, 0.54, 2) * Within(lamp, -0.03, 0.03), Within(aside, -1, 0.6) * Within(lamp, -0.008, 0.008) * 0.6);
            }
            return Seen(Shown(paint, rough, metal, normal, toEye, pixel.world) + shines, pixel.world);
        }

        float4 ColorSolid(Pixel pixel) : SV_Target
        {
            float3 toEye = normalize(_Eye - pixel.world);
            if (pixel.part.a > 5.5) return Seen(Shown(pixel.color.rgb, 0.2, 0.92, Facing(pixel, toEye), toEye, pixel.world), pixel.world);
            if (pixel.color.a > 2.5) return Seen(pixel.color.rgb * 3, pixel.world);
            if (pixel.part.a > 3.5) return ColorCar(pixel, toEye);
            if (pixel.color.a < 0.2) pixel.color.rgb *= lerp(0.7, 1.25, tex2D(_Spots, float2(pixel.world.x + pixel.world.z, pixel.world.y * 0.22) * 1.3).r); // Bark, and used rubber.
            bool isPaint = pixel.color.a > 0.5 && pixel.color.a < 1.5, isGlass = pixel.color.a > 1.5;
            return Seen(Shown(pixel.color.rgb, isPaint ? 0.28 : isGlass ? 0.07 : 0.7, isPaint ? 0.35 : 0, Facing(pixel, toEye), toEye, pixel.world), pixel.world);
        }

        float4 ColorCloth(Pixel pixel) : SV_Target
        {
            float3 toEye = normalize(_Eye - pixel.world), normal = Facing(pixel, toEye), paint = pixel.color.rgb;
            float kind = pixel.part.z, isSkin = 1 - step(0.5, kind), isHair = step(0.5, kind) * step(kind, 1.5), isLeather = step(3.5, kind) * step(kind, 4.5), isEye = step(3.5, kind) * step(kind, 5.5) * step(0.5, pixel.part.y);
            float shade = lerp(0.3, 1, pixel.part.x), edge = 1 - saturate(dot(normal, toEye)); // Folds, under the chin, between arm and body.
            if (_Flat.a > 0) // In a home, by the light at that place. See WalkGlow.cs.
            {
                float side = 0.72 + 0.4 * normal.y + 0.25 * normal.x;
                float3 soft = lerp(float3(1, 1, 1) * side, float3(side * 0.85 + 0.2, side, side), isSkin);
                return Seen(paint * _Flat.rgb * soft * shade + _Flat.rgb * (isHair * 0.02 + isLeather * 0.03 + isEye * 0.05) * edge, pixel.world);
            }
            float rough = 0.85 - isSkin * 0.3 - isHair * 0.35 - isLeather * 0.45 - isEye * 0.7;
            float3 lit = Lit(paint, max(rough, 0.1), 0, normal, toEye, pixel.world);

            // Light goes a little way into skin, so shade begins softly and red. Cloth is a little lighter at its edge.
            float sun = dot(normal, Sun);
            lit += isSkin * paint * float3(0.22, 0.09, 0.05) * SunLight / UNITY_PI * smoothstep(-0.4, 0, sun) * (1 - smoothstep(0, 0.5, sun)) * 0.35 * SunShare(pixel.world, normal);
            float isCloth = 1 - max(max(isSkin, isHair), max(isLeather, isEye));
            lit += isCloth * paint * Around(normal) * edge * edge * 0.5;
            return Seen(lit * shade, pixel.world);
        }

        sampler2D _Leaves;

        // Leaves let the sun through, and have soft edges.
        float4 ColorLeaves(Pixel pixel) : SV_Target
        {
            float2 leaf = tex2D(_Leaves, pixel.spot).rg;
            float edge = max(fwidth(leaf.g), 0.001), solid = saturate((leaf.g - 0.45) / edge + 0.5);
            float3 lies = normalize(cross(ddx(pixel.world), ddy(pixel.world)));
            solid *= smoothstep(0.1, 0.34, abs(dot(lies, normalize(_Eye - pixel.world)))); // Seen from its edge a flat piece would look like a stroke.
            clip(solid - 0.05);
            float3 normal = normalize(pixel.normal), paint = pixel.color.rgb * leaf.r * leaf.r;
            float sun = (saturate(dot(normal, Sun)) * 0.7 + 0.3) * SunShare(pixel.world, normal);
            float2 air = Air(pixel.world, float3(0, 1, 0));
            return float4(Seen(paint * (SunLight / UNITY_PI * sun + Around(normal) * air.x + float3(1, 0.52, 0.2) * air.y), pixel.world).rgb, solid);
        }

        float4 ColorGround(Pixel pixel) : SV_Target { return Seen(Lit(float3(0.024, 0.026, 0.031), 0.9, 0, float3(0, 1, 0), normalize(_Eye - pixel.world), pixel.world), pixel.world); }
        float4 ColorFlat(Pixel pixel) : SV_Target { return _Flat; }

        float4 ColorSoft(Pixel pixel) : SV_Target
        {
            float2 off = pixel.spot * 2 - 1;
            float dark = saturate(1 - dot(off, off));
            return float4(0, 0, 0, smoothstep(0, 0.75, dark) * _Flat.a);
        }

        float _Seconds;

        // How high the sand lies, with the dents that feet leave.
        float SandAt(float2 at) { return tex2D(_Spots, at * 0.83).g * 0.018 + tex2D(_Spots, at * 0.09 + 0.3).r * 0.15 - smoothstep(0.48, 0.72, tex2D(_Spots, at * 0.37 + 0.6).r) * 0.05; }

        // The beach and the sea: dry sand, wet sand, foam, and water that gets deeper. The edge of the water is the same as in WalkShore.cs.
        float4 ColorSea(Pixel pixel) : SV_Target
        {
            float2 at = pixel.world.xz;
            float turn = at.x / 281.4 * 2 * UNITY_PI, far = length(pixel.world - _Eye), time = _Seconds;
            float edge = -81.8 + 1.6 * sin(3 * turn + 0.6) + 0.9 * sin(7 * turn + 2) + 0.5 * sin(16 * turn + 1);
            float2 broad = tex2D(_Spots, at * 0.021).rg, middle = tex2D(_Spots, at * 0.09 + 0.3).rg, fine = tex2D(_Spots, at * 0.83).rg;
            float into = edge - at.y + (middle.r - 0.5) * 1.2; // How far out in the water.
            float runs = 0.75 * sin(time * 0.62 + broad.r * 7) + 0.35 * sin(time * 0.41 + at.x * 0.13), water = into + runs; // Each wave runs up the sand and back.
            float3 toEye = normalize(_Eye - pixel.world), normal = float3(0, 1, 0), paint;
            float rough, near = 1 - smoothstep(6, 45, far);

            // Three rows of waves roll in and break. The same all along would look like a machine, so they come and go.
            float bend = water + (broad.g - 0.5) * 9, roll = bend / 8.5 + time * 0.115, number = floor(roll), share = roll - number;
            float much = smoothstep(0.38, 0.6, tex2D(_Spots, float2(at.x * 0.0085 + number * 0.37, number * 0.19 + time * 0.002)).r) * smoothstep(27, 9, water) * smoothstep(0.5, 2.5, water);
            float lace = smoothstep(0.42, 0.62, tex2D(_Spots, at * 0.31 + float2(0, time * 0.02)).r * 0.6 + fine.r * 0.4);
            float foam = much * max(smoothstep(0, 0.035, share) * (1 - smoothstep(0.07, 0.16, share)), smoothstep(0.02, 0.1, share) * (1 - smoothstep(0.2, 0.75, share)) * lace);
            float rim = smoothstep(0, 0.07, water) * (1 - smoothstep(0.12, 0.5 + middle.g * 0.9, water));
            foam = saturate(max(foam, max(rim, 0.75 * lace * smoothstep(0.1, 0.5, water) * (1 - smoothstep(1, 5.5, water)))));

            if (water < 0)
            {
                float prints = smoothstep(0.48, 0.72, tex2D(_Spots, at * 0.37 + 0.6).r) * smoothstep(-4, -9, into); // Where many people walked.
                float wet = smoothstep(-3.6 - 2 * middle.g, -0.9, into), damp = smoothstep(-0.9, -0.1, water), weed = smoothstep(0.55, 0.63, tex2D(_Spots, at * 0.45 + 0.1).g) * exp(-pow((into + 5.6 + 1.8 * (broad.g - 0.5)) / 0.22, 2));
                paint = float3(0.60, 0.46, 0.285) * (0.84 + 0.32 * broad.r) * (0.9 + 0.2 * middle.r) * (0.88 + 0.24 * lerp(0.5, fine.g, near)) * (1 - 0.14 * prints);
                paint = lerp(paint, float3(0.10, 0.08, 0.045), 0.6 * weed);
                paint *= lerp(float3(1, 1, 1), float3(0.44, 0.42, 0.43), wet);
                rough = lerp(0.95, 0.16, wet * max(damp, 0.35 + 0.4 * smoothstep(-2.2, -0.6, into)));
                float here = SandAt(at); // The slope from three places close to each other, which is smoother than from one dot of the screen to the next.
                normal = normalize(normal - float3(SandAt(at + float2(0.05, 0)) - here, 0, SandAt(at + float2(0, 0.05)) - here) * 20 * (1 - wet) * (1 - smoothstep(8, 40, far)));
            }
            else
            {
                float deep = 1 - exp(-water / 15);
                paint = lerp(float3(0.15, 0.30, 0.27), float3(0.008, 0.065, 0.105), smoothstep(0, 1, deep * 1.1));
                paint = lerp(paint, float3(0.24, 0.24, 0.17), 0.6 * exp(-water / 1.8)) * (0.8 + 0.4 * broad.r);

                // Ripples in two sizes that move against each other, and the slope of each rolling wave.
                float2 small = tex2D(_Spots, at * 0.17 + float2(time * 0.013, time * 0.021)).rg + tex2D(_Spots, at.yx * 0.23 - float2(time * 0.017, time * 0.009)).gr - 1, large = tex2D(_Spots, at * 0.031 + float2(time * 0.004, time * 0.007)).rg - 0.5;
                float calm = smoothstep(0, 3, water);
                normal.xz += (small * 0.30 * (1 - smoothstep(20, 160, far)) + large * 0.34) * calm;
                float crest = exp(-pow((share - 0.05) / 0.045, 2)) * much, back = exp(-pow((share - 0.2) / 0.1, 2)) * much;
                normal.z += (crest * 0.55 - back * 0.28) * (1 - smoothstep(60, 200, far));
                normal = normalize(normal);
                rough = lerp(0.1, 0.3, smoothstep(15, 220, far));
                paint = lerp(paint, float3(0.10, 0.30, 0.26), crest * 0.5); // Light comes through a wave.
            }
            paint = lerp(paint, float3(0.82, 0.84, 0.84), foam * 0.92);
            rough = lerp(rough, 0.85, foam);
            normal = normalize(lerp(normal, float3(0, 1, 0), foam * 0.6));
            float4 color = Seen(Lit(paint, rough, 0, normal, toEye, pixel.world), pixel.world);
            return color;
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
            color += float3(1, 0.55, 0.24) * pow(sun, 60) * 0.7 + float3(1, 0.8, 0.5) * smoothstep(0.9993, 0.9997, sun) * 10;
            float2 at = way.xz / (max(way.y, 0) + 0.18) * 0.09;
            float cloud = tex2D(_Spots, at).r * 0.6 + tex2D(_Spots, at * 3.1).r * 0.4;
            float thick = tex2D(_Spots, at + Sun.xz * 0.012).r * 0.6 + tex2D(_Spots, (at + Sun.xz * 0.012) * 3.1).r * 0.4; // More cloud toward the sun means shade on this side.
            float3 lit = lerp(float3(0.36, 0.33, 0.40), float3(1.15, 0.72, 0.46), saturate(0.55 + (cloud - thick) * 7 + sun * 0.3));
            color = lerp(color, lit, smoothstep(0.47, 0.72, cloud) * smoothstep(0.02, 0.22, way.y) * 0.8);
            return float4(min(color, 12), 1000);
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
            CGPROGRAM
            #pragma vertex PlaceCopy
            #pragma fragment ColorSolid
            ENDCG
        }
        Pass // 1: people
        {
            Cull Off
            CGPROGRAM
            #pragma vertex PlacePerson
            #pragma fragment ColorCloth
            ENDCG
        }
        Pass // 2: leaves
        {
            Cull Off
            Blend One Zero, Zero Zero // How solid a leaf is says how many dots it gets. What it leaves there is 0, so that WalkLens.shader puts no shade of the wall behind on it.
            AlphaToMask On
            CGPROGRAM
            #pragma vertex PlaceCopy
            #pragma fragment ColorLeaves
            ENDCG
        }
        Pass // 3: the ground beyond the city
        {
            Cull Off
            CGPROGRAM
            #pragma vertex PlacePlain
            #pragma fragment ColorGround
            ENDCG
        }
        Pass // 4: the sky, behind everything
        {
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
        Pass // 9: the sand and the sea
        {
            Cull Off
            CGPROGRAM
            #pragma vertex PlacePlain
            #pragma fragment ColorSea
            ENDCG
        }
    }
}
