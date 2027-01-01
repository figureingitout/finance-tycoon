// How a building of a walk is painted. Included by WalkCity.shader, once for each of its ways to draw.
#include "Assets/App/WalkLight.cginc"

struct Corner
{
    float4 place : POSITION; // In centimeters, squeezed into -1 to 1.
    float4 normal : NORMAL; // And a chance for the face, and which coat of paint it has: see WalkCorner.
    float4 look : COLOR; // The number of the look, which of the four corners, and how wide and high the face is in tenths of a meter.
};

static const float Squeezed = 327.67;

float4 _Colors[256], _Rough[256], _Kinds[256];
float4 _Coats[4]; // The paint of walls, roof and front door from 1 to 3, with 1 in the fourth place if there is any.
float _Gone; // For the pass that cuts a building open: how much of what is over the ground floor is gone, from 0 to 1.
float _Clears; // Over this height, things between the eye and the player dissolve, such as an umbrella on the beach or a fence. 0 for never.

struct Pixel
{
    float4 place : SV_POSITION;
    nointerpolation float4 color : TEXCOORD0; // And how much it shines by itself.
    nointerpolation float4 rough : TEXCOORD1; // Roughness, metal, spots, size of the spots.
    nointerpolation float4 kind : TEXCOORD2; // 1 brick, 2 shingle, 3 clapboard, 4 slabs, 5 asphalt, 6 grass, 7 boards, 8 leaves, 9 clay tile, 10 limestone, 11 stone, 12 concrete, 13 ribbed metal, 14 flat roof, 15 small pavers, 16 plaster, 17 window, 18 sand. Then opacity, shop window, worn.
    nointerpolation float4 seed : TEXCOORD3; // Chance for this building, and the size of the face.
    float3 inside : TEXCOORD4; // Where it is in the building.
    float4 normal : TEXCOORD5; // There too. Then a chance for the face, the same all over it.
    float4 way : TEXCOORD6; // From the eye, in the building. Then the height in the city.
    float2 part : TEXCOORD7; // From 0 to 1 across the face.
    float3 world : TEXCOORD8;
};

Pixel Place(Corner corner)
{
    Pixel pixel;
    int look = (int)(corner.look.x * 255 + 0.5), number = (int)(corner.look.y * 255 + 0.5);
    pixel.color = _Colors[look];
    pixel.rough = _Rough[look];
    pixel.kind = _Kinds[look];
    float4 coat = _Coats[(int)(corner.normal.w * 127 + 0.5) / 32];
    if (coat.a > 0.5) pixel.color.rgb = pixel.kind.w > 0.5 ? lerp(coat.rgb, float3(0.156, 0.136, 0.102), 0.3) : coat.rgb;
    pixel.inside = corner.place.xyz * Squeezed;
    float4 world = mul(unity_ObjectToWorld, float4(pixel.inside, 1));
    pixel.world = world.xyz;
    pixel.place = mul(UNITY_MATRIX_VP, world);
    pixel.normal = corner.normal;
    pixel.part = float2(number == 1 || number == 2 ? 1 : 0, number >= 2 ? 1 : 0);
    pixel.seed = float4(frac(unity_ObjectToWorld._m03_m23 * 0.0371), corner.look.zw * 25.5);
    pixel.way = float4(mul(world.xyz - _Eye, (float3x3)unity_ObjectToWorld), world.y); // Turned back, since a building only turns.
    return pixel;
}

float3 Tint(float hue, float much, float light) { return light * (1 - much + much * saturate(abs(frac(hue + float3(0, 0.667, 0.333)) * 6 - 3) - 1)); }

// A room behind every window, worked out for each dot: walls, a floor, a lamp, furniture, pictures, or the shelves of a shop. Gives its light, and the
// curtain or blind that hangs right behind the glass, which gets the light of the day: its paint, and how much of the glass it covers.
float3 Room(Pixel pixel, float lamp, float3 glow, bool isShop, out float4 cloth)
{
    float3 normal = normalize(pixel.normal.xyz), side = normalize(float3(-normal.z, 0, normal.x) + 0.00001), way = normalize(pixel.way.xyz);
    float2 size = pixel.seed.zw, at = pixel.part * size, seed = float2(floor(pixel.normal.w * 127 + 0.5), pixel.seed.x * 100 + pixel.seed.y * 57);
    float a = Hash(seed), b = Hash(seed + 11.3), c = Hash(seed + 23.7), e = Hash(seed + 41.1);
    float into = max(0.03, -dot(way, normal)), across = dot(way, side), up = way.y;
    across = abs(across) < 0.0001 ? 0.0001 : across;
    up = abs(up) < 0.0001 ? 0.0001 : up;
    float2 low = float2(-0.4 - a * 1.4, isShop ? -0.5 : -0.85), high = size + float2(0.4 + b * 1.6, 0.35);
    float depth = isShop ? 3.2 + a * 2 : 3.2 + b * 1.5;
    float back = depth / into, wall = ((across > 0 ? high.x : low.x) - at.x) / across, flat = ((up > 0 ? high.y : low.y) - at.y) / up, far = min(back, min(wall, flat));
    float3 hit = float3(at + float2(across, up) * far, into * far);
    float2 share = (hit.xy - low) / (high - low);
    float3 paint = e > 0.8 ? float3(0.34, 0.42, 0.46) : lerp(float3(0.62, 0.52, 0.40), float3(0.52, 0.54, 0.55), c), seen = paint * 0.78;
    if (far == back)
    {
        seen = paint * (0.55 + 0.45 * share.y);
        if (isShop) // Shelves with things for sale.
        {
            float2 place = float2(hit.x / 0.32, share.y * 6), number = floor(place), part = place - number;
            float q = Hash(number + seed.x * 7), hue = Hash(number + 3 + seed.x);
            seen = float3(0.30, 0.22, 0.15);
            if (part.y < 0.1) seen = float3(0.62, 0.50, 0.36);
            else if (q > 0.18 && part.y < 0.35 + 0.5 * q && abs(part.x - 0.5) < 0.4 && number.y < 5) seen = Tint(hue, 0.15 + 0.35 * q, 0.2 + 0.45 * q);
        }
        else
        {
            if (abs(share.x - 0.3 - 0.4 * a) < 0.13 && abs(share.y - 0.62) < 0.13) seen = b > 0.5 ? float3(0.60, 0.45, 0.30) : float3(0.13, 0.19, 0.26);
            if (share.y < 0.36 && abs(share.x - 0.55 - 0.2 * b) < 0.3) seen = lerp(float3(0.16, 0.12, 0.09), float3(0.22, 0.26, 0.32), c);
        }
    }
    else if (far == flat)
    {
        seen = up > 0 ? float3(0.72, 0.70, 0.66) : float3(0.24, 0.17, 0.11);
        float2 lie = isShop ? abs(frac(hit.xz / 2.4) - 0.5) * 2.4 : hit.xz - float2(size.x * 0.5, 1.6);
        if (up > 0 && isShop && lie.x < 0.6 && lie.y < 0.16) seen = float3(3, 2.8, 2.4);
        if (up > 0 && !isShop && dot(lie, lie) < 0.035) seen = float3(4, 3.2, 2.2);
    }
    if (isShop)
    {
        for (int i = 1; i >= 0; i--) // Stands in the window, the nearer one last.
        {
            float reach = (0.55 + 0.8 * i) / into;
            float2 there = at + float2(across, up) * reach;
            float number = floor(there.x / 0.9), q = Hash(float2(number, i) + seed.x * 5);
            if (reach < far && there.y < 0.25 + 0.75 * q && abs(there.x / 0.9 - number - 0.5) < 0.32) seen = Tint(q * 7, 0.28, 0.42) * (0.5 + 0.5 * smoothstep(-0.4, 0.7, there.y));
        }
    }
    else
    {
        float reach = (0.9 + a) / into; // A chair, or the back of a sofa.
        float2 there = at + float2(across, up) * reach;
        if (reach < far && there.y < -0.1 + 0.35 * b && frac((there.x + a) / 1.8) < 0.64) seen *= 0.35;
    }
    float3 warm = lerp(float3(1, 0.60, 0.27), float3(1, 0.76, 0.48), b) * glow;
    seen *= warm * lamp * (0.55 + 0.45 * exp(-hit.z * 0.16)) + float3(0.55, 0.68, 0.85) * 0.09 * exp(-hit.z * 0.55);

    cloth = 0;
    if (!isShop)
    {
        float2 near = (at + float2(across, up) * min(0.12 / into, 1)) / size;
        cloth.rgb = e > 0.86 ? float3(0.42, 0.30, 0.26) : e < 0.08 ? float3(0.25, 0.32, 0.40) : lerp(float3(0.80, 0.76, 0.68), float3(0.66, 0.69, 0.72), c);
        if (a < 0.40)
        {
            float wide = a < 0.06 ? 0.52 : 0.16 + 0.24 * b;
            cloth.a = step(min(near.x, 1 - near.x), wide);
            cloth.rgb *= 0.74 + 0.26 * sin(near.x * size.x * 74 + 6 * tex2D(_Spots, float2(near.x * size.x * 0.7 + b, 0.5)).r + 2 * sin(near.y * 2 + b * 6));
        }
        else if (a < 0.74)
        {
            cloth.a = step(1 - (0.12 + 0.6 * b * b), near.y);
            cloth.rgb *= 0.80 + 0.20 * smoothstep(0.1, 0.35, frac(near.y * size.y * 16));
        }
        seen = lerp(seen, cloth.rgb * warm * lamp * 0.62, cloth.a);
    }
    return seen;
}

float4 Color(Pixel pixel) : SV_Target
{
#if defined(SEES_THROUGH)
    if (_Gone > 0.004 && pixel.way.w > 3.2 + 70 * (1 - _Gone) * (1 - _Gone)) discard; // The cut comes down from the roof.
    if (_Clears > 0 && pixel.way.w > _Clears) clip(smoothstep(3.6, 5.2, length(pixel.way.xyz)) - 0.02 - 0.96 * frac(52.9829 * frac(dot(floor(pixel.place.xy), float2(0.06711, 0.00584)))));
#endif
    float3 normal = normalize(pixel.normal.xyz), turned = abs(normal);
    float far = length(pixel.way.xyz), near = 1 - smoothstep(14, 60, far);
    float2 flat = turned.y > 0.8 ? pixel.inside.xz : float2(turned.x > turned.z ? pixel.inside.z : pixel.inside.x, pixel.inside.y / max(0.35, sqrt(max(0, 1 - normal.y * normal.y))));
    float2 spot = (flat + pixel.seed.xy * 40) * pixel.rough.w * 0.11;
    float mottled = tex2D(_Spots, spot).r * 0.65 + tex2D(_Spots, spot * 5.3).r * 0.35;
    float3 paint = pixel.color.rgb * (1 + (mottled - 0.5) * 3.2 * pixel.rough.z);
    float height = 0, rough = clamp(pixel.rough.x + (mottled - 0.5) * 0.15, 0.04, 1);
    float2 width = fwidth(flat) + 0.004;
    int kind = (int)(pixel.kind.x + 0.5);
    if (kind == 1 || kind == 2 || (kind > 8 && kind < 13) || kind == 15)
    {
        // Pieces in rows: how wide and high each is, and how wide the joints are.
        float3 piece = kind == 1 ? float3(0.23, 0.085, 0.006) : kind == 2 ? float3(0.26, 0.17, 0.007) : kind == 9 ? float3(0.26, 0.36, 0) : kind == 10 ? float3(0.85, 0.42, 0.009) : kind == 11 ? float3(0.5, 0.26, 0.009) : kind == 12 ? float3(1.8, 1.1, 0.011) : float3(0.24, 0.12, 0.007);
        float2 cell = flat / piece.xy;
        float row = floor(cell.y);
        if (kind == 10 || kind == 11) cell.x /= 0.75 + 0.5 * Hash(float2(row, 1)); // Every row of stones has its own width.
        cell.x += kind == 1 || kind == 15 ? 0.5 * (row - 2 * floor(row * 0.5)) : kind == 9 || kind == 12 ? 0 : Hash(float2(row, 5));
        float2 number = floor(cell), at = cell - number;
        float one = Hash(number), other = Hash(number + 37), grain = tex2D(_Spots, flat * 1.9).g;
        float2 edge = abs(at - 0.5) * piece.xy, rim = piece.xy * 0.5 - piece.z;
        float2 filled = 1 - smoothstep(rim - width, rim + width, edge);
        float solid = filled.x * filled.y;
        float3 tone = 1 + (other - 0.5) * float3(0.10, -0.05, -0.12), close; // No two were fired or cut alike.
        if (kind == 1)
        {
            paint *= float3(0.86, 0.72, 0.68);
            tone *= (0.74 + 0.5 * one) * (other > 0.93 ? 0.6 : 1) * (0.8 + 0.4 * grain);
            close = lerp(lerp(paint, float3(0.42, 0.39, 0.35), 0.5) * 0.7, paint * tone, solid);
            height = solid * 0.007 + grain * 0.0016;
        }
        else if (kind == 2)
        {
            close = paint * tone * (0.62 + 0.72 * one) * (0.75 + 0.5 * grain) * lerp(0.5, 1, smoothstep(0, 0.2, at.y)) * lerp(0.6, 1, filled.x);
            height = (1 - at.y) * 0.016 + one * 0.004;
        }
        else if (kind == 9)
        {
            float hump = sin(at.x * UNITY_PI);
            close = paint * tone * (0.75 + 0.6 * one) * lerp(0.5, 1, smoothstep(0, 0.25, at.y)) * (0.4 + 0.7 * hump);
            height = hump * 0.045 + (1 - at.y) * 0.02;
        }
        else if (kind == 15)
        {
            close = paint * tone * (0.8 + 0.4 * one) * (0.8 + 0.4 * grain) * lerp(0.5, 1, solid);
            height = solid * 0.006;
        }
        else
        {
            close = paint * lerp(1, tone, kind == 11 ? 0.8 : 0.35) * (kind == 11 ? 0.74 + 0.46 * one : 0.88 + 0.22 * one) * (0.88 + 0.24 * grain) * lerp(0.6, 1, solid);
            height = solid * 0.007 + grain * 0.0012;
        }
        float seen = lerp(near, 1, smoothstep(0.3, 1.5, piece.x) * 0.5) * smoothstep(1.4, 0.5, max(width.x / piece.x, width.y / piece.y)); // Pieces smaller than a dot would flicker.
        paint = lerp(paint * 0.92, close, seen);
        height *= seen;
    }
    else if (kind == 3)
    {
        float board = pixel.inside.y / 0.16, row = floor(board), seen = near * smoothstep(1.2, 0.4, width.y / 0.16);
        board -= row;
        paint *= lerp(1, lerp(0.58, 1.03, smoothstep(0, 0.14, board)) * (0.92 + 0.14 * Hash(float2(row, floor(flat.x / 3.6 + row * 0.37)))), seen);
        height = -board * 0.018 * seen;
    }
    else if (kind == 13)
    {
        float rib = frac(flat.x / 0.3), high = smoothstep(0, 0.12, rib) * (1 - smoothstep(0.38, 0.5, rib)), seen = near * step(1.2, min(pixel.seed.z, pixel.seed.w)); // Not on rails and posts.
        paint *= lerp(1, 0.8 + 0.25 * high, seen);
        height = high * 0.03 * seen;
    }
    else if (kind == 14)
    {
        float strip = frac(flat.x / 1.05) * 1.05, seam = 1 - smoothstep(0.015, 0.03 + width.x, min(strip, 1.05 - strip)), wet = smoothstep(0.52, 0.62, tex2D(_Spots, flat * 0.047 + 0.6).r);
        paint *= lerp(1, (1 - 0.3 * seam) * (0.8 + 0.4 * tex2D(_Spots, flat * 2.3).g), near) * (1 - 0.3 * wet);
        rough -= 0.35 * wet;
        height = seam * 0.006 * near;
    }
    else if (kind == 16)
    {
        float grain = tex2D(_Spots, flat * 1.3).g;
        paint *= lerp(1, 0.94 + 0.12 * grain, near);
        height = grain * 0.004 * (1 - smoothstep(5, 24, far));
    }
    else if (kind == 4)
    {
        float2 slab = abs(frac(flat / 1.5) - 0.5) * 1.5;
        float joint = smoothstep(0.735, 0.748, max(slab.x, slab.y)), stain = tex2D(_Spots, flat * 0.045 + 0.3).r, grain = tex2D(_Spots, flat * 2.1).g;
        paint *= lerp(1, lerp(1 + (Hash(floor(flat / 1.5)) - 0.5) * 0.2, 0.42, joint), near) * lerp(0.7, 1.12, smoothstep(0.3, 0.62, stain)) * (1 + (grain - 0.5) * 0.22 * near);
        height = -joint * 0.01 * near;
    }
    else if (kind == 5)
    {
        // Stones in tar, old repairs, cracks, and lanes that tires have polished.
        float grain = tex2D(_Spots, flat * 2.7).g, wide = tex2D(_Spots, flat * 0.021).r, crack = abs(tex2D(_Spots, flat * 0.052 + 0.17).r - 0.5), fresh = smoothstep(0.60, 0.61, tex2D(_Spots, floor(flat * 0.4) * 0.137).r);
        paint *= lerp(0.72, 1.4, smoothstep(0.3, 0.7, wide)) * (1 + (grain - 0.5) * 0.9 * near) * lerp(1, 0.62, fresh * 0.7);
        paint *= lerp(1, 0.35, smoothstep(0.006, 0.0015, crack) * near);
        rough = lerp(0.62, 0.9, saturate(wide * 1.5 - 0.3)) - fresh * 0.12;
        height = (grain - 0.5) * 0.004 * (1 - smoothstep(3, 14, far));
    }
    else if (kind == 6)
    {
        float blades = tex2D(_Spots, flat * float2(1.9, 0.9)).g, tuft = tex2D(_Spots, flat * 0.37).r, wide = tex2D(_Spots, flat * 0.031).r;
        paint *= lerp(float3(0.62, 0.72, 0.6), float3(1.42, 1.18, 0.9), smoothstep(0.34, 0.66, wide)) * lerp(0.6, 1.35, tuft) * lerp(1, 0.55 + 0.9 * blades, near);
        height = (tuft * 0.05 + blades * 0.012) * (1 - smoothstep(5, 24, far));
    }
    else if (kind == 7)
    {
        float2 lies = pixel.seed.z > pixel.seed.w ? flat : flat.yx; // Along the longer side.
        float board = lies.y / 0.16, joint = smoothstep(0.44, 0.49, abs(frac(board) - 0.5)), grain = tex2D(_Spots, float2(lies.x * 0.35, lies.y * 5.5) + Hash(floor(board).xx)).r;
        paint *= lerp(1, (0.72 + 0.45 * Hash(floor(board).xx + 0.7)) * lerp(0.65, 1.25, grain) * lerp(1, 0.35, joint), near);
        height = -joint * 0.006 * near;
    }
    else if (kind == 8)
    {
        float leaves = tex2D(_Spots, flat * 1.3).g * 0.5 + tex2D(_Spots, flat * 0.8).r * 0.5;
        paint *= lerp(1, lerp(0.35, 1.6, leaves), near);
        height = leaves * 0.05 * near;
    }
    else if (kind == 18 && turned.y > 0.5)
    {
        float grain = tex2D(_Spots, flat * 0.83).g, wide = tex2D(_Spots, flat * 0.09).r; // Like the beach, see ColorSea in WalkThings.shader.
        paint *= (0.84 + 0.32 * wide) * (0.88 + 0.24 * lerp(0.5, grain, near));
        height = (grain * 0.02 + wide * 0.08) * (1 - smoothstep(5, 30, far));
    }
    if (pixel.kind.w > 0.5 && turned.y < 0.5) paint = lerp(paint, float3(0.03, 0.024, 0.017), 0.5 * smoothstep(0.5, 0.72, tex2D(_Spots, float2(flat.x * 0.16, flat.y * 0.018) + pixel.seed.xy).r));
    if (turned.y < 0.6 && kind != 6 && kind != 8)
    {
        // Rain has run down the walls, and their foot stays damp.
        float rain = tex2D(_Spots, float2(flat.x * 0.34, flat.y * 0.024) + pixel.seed.xy).r, uneven = tex2D(_Spots, flat * 0.19).r;
        paint *= 1 - 0.26 * smoothstep(0.52, 0.76, rain) * smoothstep(0.6, 0.9, pixel.seed.z);
        paint *= lerp(0.6, 1, smoothstep(0.05, 1.3, pixel.inside.y + (uneven - 0.5) * 1.1));
    }
    paint = max(paint, 0);

    float3 shines = 0;
    bool isShop = pixel.kind.z > 0.5;
    if (kind == 17 && turned.y < 0.3 && min(pixel.seed.z, pixel.seed.w) > 0.35 && pixel.seed.w < 5)
    {
        float4 cloth;
        shines = Room(pixel, pixel.color.a * (isShop ? 0.95 : 1.25), lerp(float3(1, 1, 1), pixel.color.rgb, 0.2 * step(0.01, pixel.color.a)), isShop, cloth);
        paint = cloth.rgb * cloth.a * 0.8 + 0.004;
        rough = 0.07;
    }
    else if (pixel.color.a > 0) shines = pixel.color.rgb * pixel.color.a;
    normal = dot(normal, pixel.way.xyz) > 0 ? -normal : normal; // Seen from behind.
    normal = normalize(mul((float3x3)unity_ObjectToWorld, normal));
    if (kind > 0) normal = Bumped(normal, pixel.world, height);
    else if (rough < 0.13 && turned.y < 0.5) // No pane sits quite straight, and none is quite flat. That is how one knows it is glass.
    {
        float2 pane = floor(flat / float2(1.5, 1.8));
        float3 bent = float3(Hash(pane) - 0.5, Hash(pane + 7) - 0.5, Hash(pane + 13) - 0.5) * 0.02;
        normal = normalize(normal + bent + (tex2D(_Spots, flat * 0.06).r - 0.5) * 0.03);
    }
    return Seen(Lit(paint, rough, pixel.rough.y, normal, normalize(_Eye - pixel.world), pixel.world) + shines, pixel.world);
}

Deep PlaceDeep(float4 place : POSITION) { return FromSun(mul(unity_ObjectToWorld, float4(place.xyz * Squeezed, 1)).xyz); }
