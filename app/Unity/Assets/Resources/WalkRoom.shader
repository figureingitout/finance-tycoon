// Paints the inside of a home on a walk. The light was worked out before, see WalkGlow.cs; only the sun through the windows is added here. See WalkHome.cs.
Shader "Tycoon/WalkRoom"
{
    SubShader
    {
        CGINCLUDE
        #pragma target 3.5
        #include "Assets/App/WalkLight.cginc"

        sampler2D _Glow, _GlowWay, _Prints;
        float4 _MirrorLow[24], _MirrorHigh[24], _MirrorColor[24]; // The boxes around the mirror of the bathroom: corners, color, tiles.
        float _Sunny; // 0 in a casino, where no sun comes in.
        float4 _GlowSize; // Cells across, away and up, and how many there are in a meter.

        struct Corner
        {
            float4 place : POSITION;
            float3 normal : NORMAL;
            float4 color : COLOR; // The fourth number is twice what it is, and how rough. See WalkHome.Look.
            float2 spot : TEXCOORD0;
        };

        struct Pixel
        {
            float4 place : SV_POSITION;
            float3 world : TEXCOORD0;
            float3 normal : TEXCOORD1; // In the home.
            nointerpolation float4 paint : TEXCOORD2;
            float2 spot : TEXCOORD3;
            float3 inside : TEXCOORD4;
        };

        Pixel PlaceRoom(Corner corner)
        {
            Pixel pixel;
            pixel.inside = corner.place.xyz;
            pixel.world = mul(unity_ObjectToWorld, float4(corner.place.xyz, 1)).xyz;
            pixel.place = mul(UNITY_MATRIX_VP, float4(pixel.world, 1));
            pixel.normal = corner.normal;
            pixel.paint = corner.color;
            pixel.spot = corner.spot;
            return pixel;
        }

        // The light at a place in the home, and where most of it comes from.
        float3 Glow(float3 inside, out float3 way)
        {
            float3 at = clamp(inside * _GlowSize.w, 0, _GlowSize.xzy - 1.001);
            float low = floor(at.y), up = at.y - low, wide = _GlowSize.x * _GlowSize.z, deep = (at.z + 0.5) / _GlowSize.y;
            float2 one = float2((low * _GlowSize.x + at.x + 0.5) / wide, deep), two = float2(((low + 1) * _GlowSize.x + at.x + 0.5) / wide, deep);
            float3 root = lerp(tex2Dlod(_Glow, float4(one, 0, 0)).rgb, tex2Dlod(_Glow, float4(two, 0, 0)).rgb, up);
            way = lerp(tex2Dlod(_GlowWay, float4(one, 0, 0)).rgb, tex2Dlod(_GlowWay, float4(two, 0, 0)).rgb, up) * 2 - 1;
            return root * root * 4;
        }

        // What a mirror shows: the nearest of the boxes around it, in the light that is there.
        float3 Mirrored(float3 from, float3 way)
        {
            float3 per = 1 / (abs(way) < 1e-5 ? 1e-5 : way), side = 0;
            float nearest = 30;
            int what = -1;
            for (int i = 0; i < 24; i++)
            {
                float3 a = (_MirrorLow[i].xyz - from) * per, b = (_MirrorHigh[i].xyz - from) * per, first = min(a, b), last = max(a, b);
                float into = max(max(first.x, first.y), first.z);
                if (into > 0.001 && into < nearest && into <= min(min(last.x, last.y), last.z))
                {
                    nearest = into;
                    what = i;
                    side = into == first.x ? float3(-sign(way.x), 0, 0) : into == first.y ? float3(0, -sign(way.y), 0) : float3(0, 0, -sign(way.z));
                }
            }
            float3 at = from + way * nearest, light, where_;
            if (what < 0) return way.z > 0 ? float3(0.34, 0.42, 0.58) : 0.5 * Glow(from + way * 2.5, where_); // Out of the window, or through the door.
            light = Glow(at + side * 0.17, where_);
            float4 paint = _MirrorColor[what];
            if (paint.w > 0.5)
            {
                float2 tile = abs(frac((abs(side.y) > 0.5 ? at.xz : float2(at.x + at.z, at.y)) / 0.3) - 0.5) * 0.3;
                paint.rgb = lerp(paint.rgb, float3(0.42, 0.42, 0.40), smoothstep(0.145, 0.149, max(tile.x, tile.y)) * 0.7);
            }
            return paint.rgb * light * max(0.25, 0.62 + 0.75 * dot(side, where_));
        }

        float Line(float value, float at, float half_)
        {
            float soft = fwidth(value) + 0.0005;
            return saturate((half_ - abs(value - at)) / soft + 0.5);
        }

        // Made-up art: hills in the evening, or fields of color.
        float3 Art(float2 at, float seed, float3 paint)
        {
            float2 mat = abs(at - 0.5);
            if (max(mat.x, mat.y) > 0.43) return float3(0.72, 0.70, 0.65);
            float grain = 0.86 + 0.28 * tex2D(_Spots, at * float2(0.9, 2.3) + seed).r;
            if (seed < 0.5)
            {
                float3 color = lerp(float3(0.85, 0.42, 0.16), float3(0.10, 0.16, 0.30), smoothstep(0.35, 0.95, at.y));
                color = lerp(color, float3(1, 0.75, 0.42), smoothstep(0.075, 0.07, length((at - float2(0.3 + seed, 0.58)) * float2(1.6, 1))));
                for (int i = 0; i < 4; i++)
                {
                    float hill = 0.52 - i * 0.12 + 0.07 * sin(at.x * (5 + i * 2.3) + seed * 40 + i * 2) + 0.05 * tex2D(_Spots, float2(at.x * 0.4 + i * 0.3, seed)).r;
                    color = lerp(color, lerp(float3(0.22, 0.20, 0.30), float3(0.02, 0.035, 0.06), i / 3.0), smoothstep(hill + 0.004, hill - 0.004, at.y));
                }
                return color * grain;
            }
            float2 field = floor(at * float2(3, 2) + float2(0, floor(at.x * 3) * 0.5));
            float pick = Hash(field + seed * 17);
            float3 other = pick < 0.3 ? float3(0.62, 0.56, 0.45) : pick < 0.55 ? float3(0.05, 0.10, 0.18) : pick < 0.75 ? float3(0.55, 0.20, 0.09) : paint;
            return other * grain;
        }

        // A price that goes up, as on the pages of the game.
        float3 Chart(float2 at)
        {
            float3 color = float3(0.006, 0.010, 0.018);
            float step_ = floor(at.x * 34), part = frac(at.x * 34), rise = 0.2 + step_ / 34 * 0.42;
            float open = rise + (Hash(float2(step_, 3)) - 0.5) * 0.2, close = open + (Hash(float2(step_, 8)) - 0.42) * 0.14;
            float body = step(abs(part - 0.5), 0.3) * step(min(open, close), at.y) * step(at.y, max(open, close) + 0.006), wick = step(abs(part - 0.5), 0.07) * step(min(open, close) - 0.04, at.y) * step(at.y, max(open, close) + 0.05);
            color = lerp(color, close > open ? float3(0.10, 0.42, 0.95) : float3(0.95, 0.35, 0.10), max(body, wick) * step(0.03, at.x) * step(at.x, 0.82));
            color += 0.02 * Line(frac(at.y * 5), 0.5, 0.01);
            color += float3(0.25, 0.3, 0.36) * step(0.85, at.x) * step(at.x, 0.97) * step(0.55, frac(at.y * 16)) * step(Hash(floor(at.y * 16).xx), 0.8);
            return color;
        }

        // A loud carpet: suns with petals and diamonds between them, in the three colors of the house. One sun every two meters, and one between each four.
        float3 Carpet(float2 at, float which, float3 under)
        {
            int house = (int)(which * 4 + 0.5);
            float3 petal = house == 0 ? float3(0.69, 0.28, 0.03) : house == 1 ? float3(0.50, 0.34, 0.10) : house == 2 ? float3(0.55, 0.45, 0.28) : float3(0.62, 0.09, 0.36);
            float3 ring = house == 0 ? float3(0.012, 0.050, 0.125) : house == 1 ? float3(0.10, 0.015, 0.02) : house == 2 ? float3(0.50, 0.12, 0.04) : float3(0.03, 0.16, 0.42);
            float2 one = at / 2, cell = frac(one) - 0.5, other = frac(one + 0.5) - 0.5;
            float soft = max(fwidth(one.x) + fwidth(one.y), 0.0005) * 0.7;
            float2 sun = dot(cell, cell) < dot(other, other) ? cell : other;
            float far = length(sun), turn = (frac(atan2(sun.y, sun.x) / (2 * UNITY_PI) * 12 + 0.5) - 0.5) / 12 * 2 * UNITY_PI;
            float leaf = length(far * float2(cos(turn), sin(turn)) - float2(0.236, 0));
            float3 color = lerp(petal, under, smoothstep(0.058 - soft, 0.058 + soft, leaf));
            color = lerp(ring, color, smoothstep(0.208 - soft, 0.208 + soft, far));
            color = lerp(under, color, smoothstep(0.150 - soft, 0.150 + soft, far));
            color = lerp(petal, color, smoothstep(0.086 - soft, 0.086 + soft, far));
            float2 gap = abs(float2(frac(one.x) - 0.5, frac(one.y + 0.5) - 0.5)), gap2 = abs(float2(frac(one.x + 0.5) - 0.5, frac(one.y) - 0.5));
            float diamond = min(gap.x + gap.y, gap2.x + gap2.y);
            color = lerp(ring, color, smoothstep(0.110 - soft, 0.110 + soft, diamond));
            return lerp(under, color, smoothstep(0.042 - soft, 0.042 + soft, diamond));
        }

        float4 ColorRoom(Pixel pixel) : SV_Target
        {
            int stuff = (int)(pixel.paint.a * 0.5);
            float rough = pixel.paint.a - 2 * stuff, metal = 0, height = 0, far = length(_Eye - pixel.world), close = 1 - smoothstep(4, 14, far);
            float3 paint = pixel.paint.rgb, normal = normalize(pixel.normal);
            float2 at = pixel.spot;
            float3 toEye = (_Eye - pixel.world) / far;
            float3 facing = mul((float3x3)unity_ObjectToWorld, normal);
            if (dot(facing, toEye) < 0 && (stuff == 13 || stuff == 14)) { normal = -normal; facing = -facing; }
            if (stuff == 9) return Seen(paint * rough * 3.2, pixel.world);
            if (stuff == 16)
            {
                // Tongues of fire: hot below, thin and red above. They rise all the time.
                float2 fire = float2((at.x - 0.5) * 1.1 + rough, at.y * 0.48);
                float bend = (tex2D(_Spots, fire * 0.4 + float2(0.2, -_Time.y * 0.11)).r - 0.5) * fire.y * 1.6;
                float tongue = tex2D(_Spots, float2((fire.x + bend) * 0.9, fire.y * 0.25 - _Time.y * 0.13)).r * 0.7 + tex2D(_Spots, float2((fire.x + bend) * 2.1, fire.y * 0.6 - _Time.y * 0.29)).r * 0.3;
                float side = (at.x - 0.5) * 2, tall = 0.48 * saturate(0.1 + (tongue - 0.3) * 2.2) * (1 - side * side), hot = saturate(1 - fire.y / max(tall, 0.01));
                if (hot < 0.08) discard;
                return Seen(lerp(float3(1.6, 0.24, 0.02), lerp(float3(3.4, 1.0, 0.13), float3(4.6, 2.7, 1.0), smoothstep(0.45, 0.95, hot)), smoothstep(0.08, 0.5, hot)), pixel.world);
            }
            if (stuff == 18)
            {
                float4 lit = tex2D(_Prints, at);
                clip(lit.a - 0.4);
                return Seen(pow(lit.rgb, 2.2) * paint * rough * 2.6, pixel.world);
            }
            if (stuff == 8) return Seen(Chart(at) * rough * 1.4, pixel.world);
            if (stuff == 1)
            {
                float board = floor(at.y / 0.17), along = at.x / 1.6 + Hash(float2(board, 3)), one = Hash(float2(board, floor(along)));
                float grain = tex2D(_Spots, float2(at.x * 0.23 + one * 7, at.y * 3.1)).r, fine = tex2D(_Spots, float2(at.x * 0.9, at.y * 14) + one).r;
                float joint = max(Line(frac(at.y / 0.17) - 0.5, 0.5, 0.007) + Line(frac(at.y / 0.17) - 0.5, -0.5, 0.007), Line(frac(along) - 0.5, 0.5, 0.001) + Line(frac(along) - 0.5, -0.5, 0.001));
                paint *= (0.72 + 0.5 * one) * lerp(0.72, 1.28, grain) * lerp(0.9, 1.1, fine) * lerp(1, 0.4, saturate(joint) * close);
                rough += (grain - 0.5) * 0.3;
            }
            else if (stuff == 2)
            {
                float2 tile = abs(frac(at / float2(0.3, 0.3)) - 0.5) * 0.3;
                float joint = smoothstep(0.1465, 0.1485, max(tile.x, tile.y) + 0.0002);
                paint = lerp(paint * (0.94 + 0.12 * Hash(floor(at / 0.3))), float3(0.42, 0.42, 0.40), joint * close);
                rough = lerp(rough, 0.9, joint);
            }
            else if (stuff == 3)
            {
                float bent = tex2D(_Spots, at * 0.21).r, vein = abs(tex2D(_Spots, at * 0.16 + bent * 0.35).r - 0.5), thin = abs(tex2D(_Spots, at.yx * 0.33 + bent * 0.2).r - 0.52);
                paint *= lerp(0.74, 1, smoothstep(0, 0.045, vein)) * lerp(0.86, 1, smoothstep(0, 0.02, thin)) * lerp(0.9, 1.06, bent);
            }
            else if (stuff == 4 || stuff == 6)
            {
                float2 weave = at * (stuff == 6 ? 60 : 160);
                float thread = tex2D(_Spots, at * (stuff == 6 ? 5 : 9)).g, wide = tex2D(_Spots, at * 0.7).r;
                paint *= lerp(0.8, 1.2, wide) * lerp(1, 0.75 + 0.5 * thread, close);
                if (stuff == 6)
                {
                    // Woven: rows of diamonds in steps, with a border and a heart in two more tones.
                    float2 figure = abs(frac(at / 0.52) - 0.5);
                    float around = floor((figure.x + figure.y) * 14 + 0.5) / 14, sharp = smoothstep(0.03, 0.01, fwidth(at.x) + fwidth(at.y));
                    float3 drawn = around > 0.36 && around < 0.46 ? lerp(paint, float3(0.62, 0.56, 0.46), 0.55) : around < 0.16 ? lerp(paint, float3(0.50, 0.20, 0.12), 0.5) : around > 0.8 ? paint * 0.5 : paint * 0.85;
                    paint = lerp(paint * 0.95, drawn * (0.94 + 0.06 * sin(at.y * 320) * close), sharp);
                }
                float edge = 1 - saturate(dot(facing, toEye));
                paint *= 1 + 0.6 * edge * edge; // Soft cloth is lighter where one looks along it.
            }
            else if (stuff == 5)
            {
                float2 lies = abs(normal.y) > 0.5 ? at : at.yx;
                float grain = tex2D(_Spots, float2(lies.x * 0.22, lies.y * 2.6) + 0.3).r, fine = tex2D(_Spots, float2(lies.x, lies.y * 13)).r;
                paint *= lerp(0.62, 1.38, grain) * lerp(0.88, 1.12, fine);
            }
            else if (stuff == 12)
            {
                float2 brick = at / float2(0.23, 0.085);
                brick.x += 0.5 * fmod(abs(floor(brick.y)), 2);
                float2 off = abs(frac(brick) - 0.5) * float2(0.23, 0.085);
                float joint = max(smoothstep(0.1085, 0.1115, off.x), smoothstep(0.036, 0.039, off.y));
                paint *= (0.62 + 0.7 * Hash(floor(brick))) * lerp(0.85, 1.15, tex2D(_Spots, at * 1.7).r);
                paint = lerp(paint, float3(0.33, 0.30, 0.26), joint * lerp(0.5, 0.9, close));
            }
            else if (stuff == 17 || stuff == 19)
            {
                if (stuff == 19)
                {
                    // The wheel turns slowly. Its print is round, so it can be turned in the picture.
                    float2 middle = float2(1256.0, 2048.0 - 216.0) / 2048.0, off = at - middle;
                    float s_, c_;
                    sincos(_Time.y * 0.5, s_, c_);
                    at = middle + float2(off.x * c_ - off.y * s_, off.x * s_ + off.y * c_);
                }
                else if (rough > 0.9) paint *= lerp(0.86, 1.14, tex2D(_Spots, pixel.inside.xz * 9).g); // Felt.
                float4 print_ = tex2D(_Prints, at);
                paint = lerp(paint, pow(print_.rgb, 2.2), print_.a);
            }
            else if (stuff == 20)
            {
                float thread = tex2D(_Spots, at * 6).g, wide = tex2D(_Spots, at * 0.5).r;
                paint = Carpet(at, rough, paint) * lerp(0.9, 1.1, wide) * lerp(1, 0.78 + 0.44 * thread, close);
                rough = 0.97;
            }
            else if (stuff == 7) { paint = Art(at, rough, paint); rough = 0.5; }
            else if (stuff == 10) metal = 1;
            else if (stuff == 14)
            {
                float2 leaf = float2(abs(at.x - 0.5) * 2, at.y);
                if (leaf.x > 1.1 * sqrt(saturate(leaf.y * 1.4)) * (leaf.y > 0.55 ? 1 - (leaf.y - 0.55) * 1.9 : 1)) discard;
                paint *= lerp(0.6, 1.15, leaf.y) * lerp(1.3, 1, smoothstep(0, 0.1, leaf.x));
            }
            else if (stuff == 0) paint *= lerp(0.95, 1.05, tex2D(_Spots, at * 0.6).r);

            if (stuff == 15)
            {
                float3 from = mul(toEye, (float3x3)unity_ObjectToWorld);
                return Seen(Mirrored(pixel.inside + normal * 0.01, reflect(-from, normal)) * float3(0.90, 0.93, 0.92), pixel.world);
            }

            float3 way, otherWay;
            float3 light = Glow(pixel.inside + normal * 0.17, way);
            float toward = dot(normal, way);
            float3 color = paint * (1 - metal) * light * max(0.25, 0.62 + 0.75 * toward) * (stuff == 14 ? 1.2 : 1);
            float sun = saturate(dot(facing, Sun)) * _Sunny;
            if (sun > 0) color += paint * (1 - metal) * SunLight / UNITY_PI * sun * SunShare(pixel.world, facing * 0.35);

            // What shines shows the light a little further along.
            float3 back = reflect(-mul(toEye, (float3x3)unity_ObjectToWorld), normal), mirror = lerp(float3(0.04, 0.04, 0.04), paint, metal);
            float grazing = 1 - saturate(dot(facing, toEye)), grazing2 = grazing * grazing, smooth_ = 1 - saturate(rough);
            float3 shine = mirror + (max(smooth_.xxx, mirror) - mirror) * grazing2 * grazing2 * grazing;
            float3 there = Glow(pixel.inside + normal * 0.1 + back * 0.9, otherWay), here = normalize(way + 0.0001);
            there = there * 0.55 * (0.75 + 0.5 * dot(back, -otherWay)) + light * pow(saturate(dot(back, here)), 2 + 60 * smooth_ * smooth_) * (1 + 8 * smooth_ * smooth_) * saturate(length(way) * 1.6);
            color += shine * there * smooth_ * (metal > 0.5 ? 1.6 : 1.1);
            return Seen(color, pixel.world);
        }

        Deep DeepRoom(float4 place : POSITION) { return FromSun(mul(unity_ObjectToWorld, float4(place.xyz, 1)).xyz); }
        ENDCG

        Pass // 0: what one sees
        {
            Cull Off
            CGPROGRAM
            #pragma vertex PlaceRoom
            #pragma fragment ColorRoom
            ENDCG
        }
        Pass // 1: as the sun sees it
        {
            Cull Off
            CGPROGRAM
            #pragma vertex DeepRoom
            #pragma fragment KeepDepth
            ENDCG
        }
    }
}
