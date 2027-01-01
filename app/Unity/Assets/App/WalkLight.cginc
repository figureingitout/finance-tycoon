// The light of a late afternoon, for everything on a walk. See WalkPainter.cs. East is x, up is y and north is z, in meters.
#include "UnityCG.cginc"

static const float3 Sun = float3(0.426835, 0.613117, -0.664756); // Toward it: low in the southeast.
static const float3 SunLight = float3(8.2, 4.5, 2.05); // Before the paint, which gives back a part of it in every direction.
static const float3 Haze = float3(0.78, 0.43, 0.235);

float3 _Eye;
float _Clear; // So many meters before the haze begins.
float4 _SunAcross, _SunUp, _SunDeep; // From a place in the city to one in the picture of what the sun sees: 0 to 1 to the right, up and away from it.
sampler2D_float _SunDepths;
float _SunSide; // How many dots that picture has to a side.
sampler2D _Spots;
sampler2D _Air; // From above: the light between the buildings.
float4 _AirSize; // 1 by its width and depth in meters, and at the sea how deep the neighborhood is without the beach and where the picture ends in the south.
sampler2D _RoundNow, _RoundBefore;
float _RoundMix;

float Hash(float2 p)
{
    float3 q = frac(p.xyx * 0.1031);
    q += dot(q, q.yzx + 33.33);
    return frac((q.x + q.y) * q.z);
}

// ---- The sun and the sky ----

// How much of the sun gets here. It weighs nine dots of the picture, so that the edge of a shadow is soft.
float SunShare(float3 world, float3 normal)
{
    float3 from = world + normal * 0.09;
    float3 at = float3(dot(_SunAcross, float4(from, 1)), dot(_SunUp, float4(from, 1)), dot(_SunDeep, float4(from, 1)) - 0.0005);
    float2 off = abs(at.xy - 0.5);
    float edge = saturate((max(off.x, off.y) - 0.46) * 25); // Too far away for shadows.
    if (edge >= 1) return 1;
    float2 dots = at.xy * _SunSide, middle = floor(dots), part = dots - middle;
    float3 across = float3(1 - part.x, 1, part.x), up = float3(1 - part.y, 1, part.y);
    float lit = 0;
    for (int row = 0; row < 3; row++)
    {
        float3 depths;
        depths.x = tex2Dlod(_SunDepths, float4((middle + float2(-0.5, row - 0.5)) / _SunSide, 0, 0)).r;
        depths.y = tex2Dlod(_SunDepths, float4((middle + float2(0.5, row - 0.5)) / _SunSide, 0, 0)).r;
        depths.z = tex2Dlod(_SunDepths, float4((middle + float2(1.5, row - 0.5)) / _SunSide, 0, 0)).r;
        lit += dot(step(at.z, depths), across) * (row == 0 ? up.x : row == 1 ? up.y : up.z);
    }
    return lerp(lit * 0.25, 1, edge);
}

// The direction of a surface. Where thin parts of a model were joined it can have none at all, and dividing by its length would leave a blinding white dot.
float3 Straight(float3 normal)
{
    float size = dot(normal, normal);
    return size > 1e-6 ? normal / sqrt(size) : float3(0, 1, 0);
}

float3 Sky(float3 way)
{
    float high = max(way.y, 0);
    float toward = dot(normalize(way.xz + 0.0001), normalize(Sun.xz)) * 0.5 + 0.5; // The evening glows where the sun is, and is blue across from it.
    float3 low = lerp(float3(0.30, 0.36, 0.47), Haze, toward * toward);
    float3 color = lerp(low, float3(0.27, 0.40, 0.58), smoothstep(0, 0.26, high));
    color = lerp(color, float3(0.07, 0.17, 0.38), smoothstep(0.12, 0.85, high));
    float sun = max(dot(way, Sun), 0), wide = sun * sun * sun;
    wide *= wide;
    color += float3(1, 0.55, 0.24) * wide * 0.34;
    return way.y < 0 ? lerp(color, float3(0.06, 0.06, 0.066), smoothstep(0, -0.1, way.y)) : color;
}

// What the whole sky and the street give back to something that looks this way.
float3 Around(float3 normal)
{
    float3 light = lerp(float3(0.20, 0.225, 0.275), normal.y > 0 ? float3(0.235, 0.315, 0.46) : float3(0.115, 0.095, 0.08), abs(normal.y));
    return light + float3(0.075, 0.045, 0.015) * saturate(dot(normal, Sun) * 0.6 + 0.4);
}

// From WalkAir.cs: how much of the sky one sees here between the buildings, and the glow of windows and lamps nearby.
float2 Air(float3 world, float3 normal)
{
    float2 at = world.xz + normal.xz * 0.9;
    if (_AirSize.z > 0) at.y = at.y < 0 ? max(at.y, _AirSize.w) + 1 / _AirSize.y : at.y - floor(at.y / _AirSize.z) * _AirSize.z; // The beach is there only once, after all the rest.
    float4 air = tex2Dlod(_Air, float4(at * _AirSize.xy, 0, 0));
    float skyline = air.b * 40, open = lerp(1, air.r, saturate(1 - world.y / max(skyline, 1)));
    float faces = normal.y > 0.5 ? 1 : 0.62;
    return float2(lerp(0.3, 1, open), air.g * air.g * 2.4 * faces * exp(-max(world.y - 0.3, 0) * 0.42));
}

// What a smooth surface shows: the street all around the player, painted into four pictures next to each other. See DrawRound in WalkPainter.cs.
float3 Mirrored(float3 way, float rough)
{
    float2 flat = abs(way.xz);
    float ahead = max(max(flat.x, flat.y), 1e-5), up = way.y / ahead;
    float3 sky = Sky(way);
    if (up > 0.98) return sky;
    float side = flat.y >= flat.x ? (way.z > 0 ? 0 : 2) : way.x > 0 ? 1 : 3;
    float right = side < 0.5 ? way.x : side < 1.5 ? -way.z : side < 2.5 ? -way.x : way.z;
    float2 at = float2((clamp(right / ahead * 0.5 + 0.5, 0.006, 0.994) + side) * 0.25, clamp(up * 0.5 + 0.5, 0.006, 0.994));
    float3 seen = lerp(tex2Dlod(_RoundBefore, float4(at, 0, 0)).rgb, tex2Dlod(_RoundNow, float4(at, 0, 0)).rgb, _RoundMix);
    return lerp(seen, sky, smoothstep(0.7, 0.98, up));
}

// ---- Paint ----

float3 Lit(float3 paint, float rough, float metal, float3 normal, float3 toEye, float3 world)
{
    float facing = saturate(dot(normal, Sun)), eye = saturate(dot(normal, toEye)) + 0.001;
    float sun = facing > 0 ? facing * SunShare(world, normal) : 0;
    float2 air = Air(world, normal);
    float3 plain = paint * (1 - metal), mirror = lerp(float3(0.04, 0.04, 0.04), paint, metal);
    float3 color = plain * (SunLight / UNITY_PI * sun + Around(normal) * air.x + float3(1, 0.52, 0.2) * air.y);

    // The sun, the sky and the street in a smooth surface.
    float grazing = 1 - eye, grazing2 = grazing * grazing;
    float3 shine = mirror + (max(float3(1 - rough, 1 - rough, 1 - rough), mirror) - mirror) * grazing2 * grazing2 * grazing;
    float3 back = reflect(-toEye, normal);
#if defined(PLAIN_MIRRORS)
    float3 there = Around(normal);
#else
    float3 there = rough < 0.55 ? lerp(Mirrored(back, rough), Around(back) * air.x, smoothstep(0.2, 0.55, rough)) : Around(back) * air.x;
#endif
    color += shine * there * (1 - 0.5 * rough);
    float3 middle = normalize(toEye + Sun);
    float a = max(rough * rough, 0.004), a2 = a * a, nh = saturate(dot(normal, middle)), lh = saturate(dot(Sun, middle)), bend = nh * nh * (a2 - 1) + 1;
    color += mirror * SunLight * sun * min(a2 / (UNITY_PI * bend * bend) * 0.25 / max(0.1, lh * lh * (rough + 0.5)), 30);
    return color;
}

// Turns a surface along the slope of something worked out for every dot, such as the joints between bricks. The height is in meters.
float3 Bumped(float3 normal, float3 world, float height)
{
    float3 right = ddx(world), up = ddy(world), across = cross(up, normal), along = cross(normal, right);
    float size = dot(right, across);
    float3 slope = (size < 0 ? -1 : 1) * (ddx(height) * across + ddy(height) * along);
    return normalize(max(abs(size), 1e-9) * normal - slope);
}

// ---- What the lens gets ----

// Far away everything fades into the sky just over the roofs. The last number is how far it is, for the shade in corners: see WalkLens.shader.
float4 Seen(float3 color, float3 world)
{
    float3 way = world - _Eye;
    float far = length(way), thick = max(0, far - _Clear) * 0.0042;
    way /= far;
    return float4(min(lerp(Sky(normalize(float3(way.x, max(way.y, 0.012), way.z))), color, exp(-thick * thick)), 12), far);
}

// ---- What the sun sees ----

struct Deep
{
    float4 place : SV_POSITION;
    float deep : TEXCOORD0;
};

Deep FromSun(float3 world)
{
    Deep pixel;
    float3 at = float3(dot(_SunAcross, float4(world, 1)), dot(_SunUp, float4(world, 1)), dot(_SunDeep, float4(world, 1)));
    pixel.deep = at.z;
    pixel.place = float4(at.xy * 2 - 1, at.z, 1);
#if UNITY_UV_STARTS_AT_TOP
    pixel.place.y = -pixel.place.y;
#endif
#if defined(UNITY_REVERSED_Z)
    pixel.place.z = 1 - at.z;
#elif !UNITY_UV_STARTS_AT_TOP
    pixel.place.z = at.z * 2 - 1;
#endif
    return pixel;
}

float4 KeepDepth(Deep pixel) : SV_Target { return pixel.deep; }
