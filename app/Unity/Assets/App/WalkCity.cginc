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
float3 _Player; // For the pass that sees through what stands in front of the player.

struct Pixel
{
    float4 place : SV_POSITION;
    nointerpolation float4 color : TEXCOORD0; // And how much it shines by itself.
    nointerpolation float4 rough : TEXCOORD1; // Roughness, metal, spots, size of the spots.
    nointerpolation float4 kind : TEXCOORD2; // 1 brick, 2 shingle, 3 clapboard, 4 slabs. Then opacity, shop window, worn.
    nointerpolation float4 seed : TEXCOORD3; // Chance for this building, and the size of the face.
    float3 inside : TEXCOORD4; // Where it is in the building.
    float3 normal : TEXCOORD5; // There too.
    float4 way : TEXCOORD6; // From the eye, in the building. Then the height in the city.
    float2 part : TEXCOORD7; // From 0 to 1 across the face.
    float3 world : TEXCOORD8;
#if defined(SEES_THROUGH)
    nointerpolation float4 player : TEXCOORD9;
    float4 screen : TEXCOORD10;
#endif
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
#if defined(SEES_THROUGH)
    pixel.player = mul(UNITY_MATRIX_VP, float4(_Player, 1));
    pixel.screen = pixel.place;
#endif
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
    if (pixel.screen.w < pixel.player.w - 1 && pixel.way.w > 3.2)
    {
        float2 off = (pixel.screen.xy / pixel.screen.w - pixel.player.xy / pixel.player.w) * float2(UNITY_MATRIX_P[1][1] / UNITY_MATRIX_P[0][0], 1);
        if (1 - smoothstep(0.45, 0.6, length(off)) > Hash(floor(pixel.place.xy)) * 0.98 + 0.01) discard;
    }
#endif
    float3 normal = normalize(pixel.normal), turned = abs(normal);
    float far = length(pixel.way.xyz), near = 1 - smoothstep(14, 60, far);
    float2 flat = turned.y > 0.8 ? pixel.inside.xz : float2(turned.x > turned.z ? pixel.inside.z : pixel.inside.x, pixel.inside.y / max(0.35, sqrt(max(0, 1 - normal.y * normal.y))));
    float2 spot = (flat + pixel.seed.xy * 40) * pixel.rough.w * 0.11;
    float mottled = tex2D(_Spots, spot).r * 0.65 + tex2D(_Spots, spot * 5.3).r * 0.35;
    float3 paint = pixel.color.rgb * (1 + (mottled - 0.5) * 3.2 * pixel.rough.z);
    float2 width = fwidth(flat) + 0.004;
    int kind = (int)(pixel.kind.x + 0.5);
    if (kind == 1 || kind == 2)
    {
        float2 brick = kind == 1 ? float2(0.42, 0.15) : float2(0.3, 0.22), cell = flat / brick;
        cell.x += 0.5 * (floor(cell.y) - 2 * floor(floor(cell.y) / 2));
        float one = Hash(floor(cell));
        float2 edge = abs(frac(cell) - 0.5) * brick, rim = brick * 0.5 - 0.012;
        float2 filled = 1 - smoothstep(rim - width, rim + width, edge);
        float3 close = lerp(paint * lerp(0.68, 1.06, one), kind == 1 ? paint * 1.15 + 0.05 : paint * 0.45, 1 - filled.x * filled.y);
        paint = lerp(paint * 0.92, close, near);
    }
    else if (kind == 3) paint *= lerp(1, lerp(0.62, 1.04, smoothstep(0, 0.16, frac(pixel.inside.y / 0.19))), near);
    else if (kind == 4)
    {
        float2 slab = abs(frac(flat / 1.5) - 0.5) * 1.5;
        paint *= lerp(1, lerp(1 + (Hash(floor(flat / 1.5)) - 0.5) * 0.12, 0.6, smoothstep(0.735, 0.748, max(slab.x, slab.y))), near);
    }
    if (pixel.kind.w > 0.5 && turned.y < 0.5) paint = lerp(paint, float3(0.03, 0.024, 0.017), 0.5 * smoothstep(0.5, 0.72, tex2D(_Spots, float2(flat.x * 0.16, flat.y * 0.018) + pixel.seed.xy).r));
    if (turned.y < 0.6) paint *= lerp(0.72, 1, smoothstep(0, 1.1, pixel.inside.y)); // Corners at the ground catch less light.
    paint = max(paint, 0);
    float rough = clamp(pixel.rough.x + (mottled - 0.5) * 0.15, 0.04, 1);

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
    return Seen(Lit(paint, rough, pixel.rough.y, normalize(mul((float3x3)unity_ObjectToWorld, normal)), normalize(_Eye - pixel.world), pixel.world) + shines, pixel.world);
}

Deep PlaceDeep(float4 place : POSITION) { return FromSun(mul(unity_ObjectToWorld, float4(place.xyz * Squeezed, 1)).xyz); }
