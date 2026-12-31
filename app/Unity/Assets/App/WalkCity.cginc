// How a building of a walk is painted. Included by WalkCity.shader, once for each of its ways to draw.
#include "Assets/App/WalkLight.cginc"

struct Corner
{
    float4 place : POSITION; // In centimeters, squeezed into -1 to 1.
    float4 normal : NORMAL;
    float4 look : COLOR; // The number of the look, which of the four corners, and how wide and high the face is in tenths of a meter.
};

static const float Squeezed = 327.67;

float4 _Colors[256], _Rough[256], _Kinds[256];
float _Gone; // For the pass that cuts a building open: how much of what is over the ground floor is gone, from 0 to 1.

struct Pixel
{
    float4 place : SV_POSITION;
    nointerpolation float4 color : TEXCOORD0; // And how much it shines by itself.
    nointerpolation float4 rough : TEXCOORD1; // Roughness, metal, spots, size of the spots.
    nointerpolation float4 kind : TEXCOORD2; // 1 brick, 2 shingle, 3 clapboard, 4 slabs, 5 asphalt, 6 grass, 7 boards, 8 leaves. Then opacity, shop window, worn.
    nointerpolation float4 seed : TEXCOORD3; // Chance for this building, and the size of the face.
    float3 inside : TEXCOORD4; // Where it is in the building.
    float3 normal : TEXCOORD5; // There too.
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
    pixel.inside = corner.place.xyz * Squeezed;
    float4 world = mul(unity_ObjectToWorld, float4(pixel.inside, 1));
    pixel.world = world.xyz;
    pixel.place = mul(UNITY_MATRIX_VP, world);
    pixel.normal = corner.normal.xyz;
    pixel.part = float2(number == 1 || number == 2 ? 1 : 0, number >= 2 ? 1 : 0);
    pixel.seed = float4(frac(unity_ObjectToWorld._m03_m23 * 0.0371), corner.look.zw * 25.5);
    pixel.way = float4(mul(world.xyz - _Eye, (float3x3)unity_ObjectToWorld), world.y); // Turned back, since a building only turns.
    return pixel;
}

// A small room behind the glass, so that a lit window has depth when somebody walks past it.
float3 Room(Pixel pixel, float3 warm, bool isShop)
{
    float3 normal = normalize(pixel.normal), side = normalize(float3(-normal.z, 0, normal.x) + 0.00001), way = normalize(pixel.way.xyz);
    float2 size = pixel.seed.zw;
    float into = max(0.05, -dot(way, normal)), across = dot(way, side), up = way.y, depth = isShop ? 5 : 3.2;
    float luck = Hash(floor(pixel.inside.xz * 1.3 + pixel.inside.y) + pixel.seed.xy * 91);
    float2 at = pixel.part * size, low = float2(-0.7, isShop ? -0.5 : -0.7), high = size + float2(0.7, isShop ? 0.25 : 0.45);
    across = abs(across) < 0.0001 ? 0.0001 : across;
    up = abs(up) < 0.0001 ? 0.0001 : up;
    float back = depth / into, wall = ((across > 0 ? high.x : low.x) - at.x) / across, flat = ((up > 0 ? high.y : low.y) - at.y) / up;
    float far = min(back, min(wall, flat)), deep = far * into / depth;
    float2 hit = at + float2(across, up) * far;
    float3 paint = lerp(float3(0.95, 0.82, 0.66), float3(0.7, 0.78, 0.8), luck * luck) * warm;
    float lamp = 1 / (1 + 2.2 * length(float3(hit.x - size.x * 0.5, hit.y - high.y + 0.3, (deep - 0.55) * depth)));
    float3 seen = paint * (0.22 + 1.5 * lamp);
    if (far == flat) seen *= up < 0 ? float3(0.5, 0.36, 0.26) : float3(1.25, 1.25, 1.25);
    if (far == back)
    {
        if (isShop)
        {
            float shelf = step(0.25, frac(hit.y * 2.1)) * step(0.12, frac(hit.x * 1.7 + luck));
            seen *= lerp(0.55, 1.15 - 0.5 * Hash(floor(hit * float2(1.7, 2.1)) + luck), shelf);
        }
        else seen *= 1 - step(abs(hit.x - size.x * (0.3 + 0.4 * luck)), 0.45) * step(abs(hit.y - size.y * 0.62), 0.34) * 0.6;
        seen *= 1 - 0.5 * smoothstep(0.55, 0, hit.y - low.y);
    }
    if (!isShop)
    {
        float drape = smoothstep(0.30, 0.22, min(pixel.part.x, 1 - pixel.part.x) + (luck - 0.5) * 0.3);
        seen = lerp(seen, paint * (0.42 + 0.16 * sin(at.x * 60)), drape * 0.85);
    }
    return seen;
}

float4 Color(Pixel pixel) : SV_Target
{
#if defined(SEES_THROUGH)
    if (_Gone > 0.004 && pixel.way.w > 3.2 + 70 * (1 - _Gone) * (1 - _Gone)) discard; // The cut comes down from the roof.
#endif
    float3 normal = normalize(pixel.normal), turned = abs(normal);
    float far = length(pixel.way.xyz), near = 1 - smoothstep(14, 60, far);
    float2 flat = turned.y > 0.8 ? pixel.inside.xz : float2(turned.x > turned.z ? pixel.inside.z : pixel.inside.x, pixel.inside.y / max(0.35, sqrt(max(0, 1 - normal.y * normal.y))));
    float2 spot = (flat + pixel.seed.xy * 40) * pixel.rough.w * 0.11;
    float mottled = tex2D(_Spots, spot).r * 0.65 + tex2D(_Spots, spot * 5.3).r * 0.35;
    float3 paint = pixel.color.rgb * (1 + (mottled - 0.5) * 3.2 * pixel.rough.z);
    float height = 0, rough = clamp(pixel.rough.x + (mottled - 0.5) * 0.15, 0.04, 1);
    float2 width = fwidth(flat) + 0.004;
    int kind = (int)(pixel.kind.x + 0.5);
    if (kind == 1 || kind == 2)
    {
        float2 brick = kind == 1 ? float2(0.3, 0.1) : float2(0.3, 0.22), cell = flat / brick;
        cell.x += 0.5 * (floor(cell.y) - 2 * floor(floor(cell.y) / 2));
        float one = Hash(floor(cell));
        if (kind == 1) paint *= float3(0.86, 0.72, 0.68);
        float2 edge = abs(frac(cell) - 0.5) * brick, rim = brick * 0.5 - (kind == 1 ? 0.007 : 0.012);
        float2 filled = 1 - smoothstep(rim - width, rim + width, edge);
        float3 close = lerp(paint * lerp(0.68, 1.06, one), kind == 1 ? paint * 1.15 + 0.05 : paint * 0.45, 1 - filled.x * filled.y);
        paint = lerp(paint * 0.92, close, near);
        height = filled.x * filled.y * 0.012 * near;
    }
    else if (kind == 3)
    {
        float board = frac(pixel.inside.y / 0.19);
        paint *= lerp(1, lerp(0.62, 1.04, smoothstep(0, 0.16, board)), near);
        height = -board * 0.016 * near;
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
    if (pixel.kind.w > 0.5 && turned.y < 0.5) paint = lerp(paint, float3(0.03, 0.024, 0.017), 0.5 * smoothstep(0.5, 0.72, tex2D(_Spots, float2(flat.x * 0.16, flat.y * 0.018) + pixel.seed.xy).r));
    if (turned.y < 0.6) paint *= lerp(0.72, 1, smoothstep(0, 1.1, pixel.inside.y)); // Corners at the ground catch less light.
    paint = max(paint, 0);

    float3 shines = 0;
    if (pixel.color.a > 0)
    {
        bool isRoom = turned.y < 0.3 && pixel.seed.w > 0.8 && pixel.seed.z > 0.4 && pixel.seed.w < 4;
        shines = isRoom ? Room(pixel, lerp(float3(1, 1, 1), pixel.color.rgb, 0.55), pixel.kind.z > 0.5) * (0.5 + pixel.color.a * 0.75) : pixel.color.rgb * pixel.color.a;
        if (isRoom)
        {
            paint = 0.02;
            rough = 0.08;
        }
    }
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
