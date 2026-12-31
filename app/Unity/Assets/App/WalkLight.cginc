// The light of a late afternoon, for everything on a walk. See WalkPainter.cs. East is x, up is y and north is z, in meters.
#include "UnityCG.cginc"

static const float3 Sun = float3(0.426835, 0.613117, -0.664756); // Toward it: low in the southeast.
static const float3 SunLight = float3(6, 3.744, 2); // Before the paint, which gives back a part of it in every direction.
static const float3 Haze = float3(0.694, 0.474, 0.323);

float3 _Eye;
float _Clear; // So many meters before the haze begins.
float4 _SunAcross, _SunUp, _SunDeep; // From a place in the city to one in the picture of what the sun sees: 0 to 1 to the right, up and away from it.
sampler2D_float _SunDepths;
float _SunSide; // How many dots that picture has to a side.
sampler2D _Spots;

float Hash(float2 p)
{
    float3 q = frac(p.xyx * 0.1031);
    q += dot(q, q.yzx + 33.33);
    return frac((q.x + q.y) * q.z);
}

// ---- The sun and the sky ----

float SunShare(float3 world, float3 normal)
{
    float3 from = world + normal * 0.07;
    float3 at = float3(dot(_SunAcross, float4(from, 1)), dot(_SunUp, float4(from, 1)), dot(_SunDeep, float4(from, 1)) - 0.0004);
    float2 off = abs(at.xy - 0.5);
    float edge = saturate((max(off.x, off.y) - 0.46) * 25); // Too far away for shadows.
    if (edge >= 1) return 1;
    float2 dots = at.xy * _SunSide - 0.5, corner = floor(dots), part = dots - corner;
    float2 low = (corner + 0.5) / _SunSide, high = (corner + 1.5) / _SunSide;
    float4 depths = float4(tex2Dlod(_SunDepths, float4(low, 0, 0)).r, tex2Dlod(_SunDepths, float4(high.x, low.y, 0, 0)).r, tex2Dlod(_SunDepths, float4(low.x, high.y, 0, 0)).r, tex2Dlod(_SunDepths, float4(high, 0, 0)).r);
    float4 lit = step(at.z, depths);
    return lerp(lerp(lerp(lit.x, lit.y, part.x), lerp(lit.z, lit.w, part.x), part.y), 1, edge);
}

float3 Sky(float3 way)
{
    float high = max(way.y, 0);
    float3 color = lerp(Haze, float3(0.50, 0.60, 0.70), smoothstep(0, 0.22, high));
    color = lerp(color, float3(0.17, 0.32, 0.55), smoothstep(0.15, 0.85, high));
    float sun = max(dot(way, Sun), 0), wide = sun * sun * sun;
    wide *= wide;
    color += float3(1, 0.62, 0.32) * wide * 0.28;
    return way.y < 0 ? lerp(color, float3(0.13, 0.13, 0.14), smoothstep(0, -0.12, way.y)) : color;
}

// What the whole sky and the street give back to something that looks this way.
float3 Around(float3 normal)
{
    float3 light = lerp(float3(0.345, 0.35, 0.382), normal.y > 0 ? float3(0.425, 0.495, 0.624) : float3(0.13, 0.13, 0.14), abs(normal.y));
    return light + float3(0.04, 0.028, 0.012) * saturate(dot(normal, Sun));
}

// ---- Paint ----

float3 Lit(float3 paint, float rough, float metal, float3 normal, float3 toEye, float3 world)
{
    float facing = saturate(dot(normal, Sun)), eye = saturate(dot(normal, toEye)) + 0.001;
    float sun = facing > 0 ? facing * SunShare(world, normal) : 0;
    float3 plain = paint * (1 - metal), mirror = lerp(float3(0.04, 0.04, 0.04), paint, metal);
    float3 color = plain * (SunLight / UNITY_PI * sun + Around(normal) * 0.8);

    // The sun and the sky in a smooth surface.
    float grazing = 1 - eye, grazing2 = grazing * grazing;
    float3 shine = mirror + (max(float3(1 - rough, 1 - rough, 1 - rough), mirror) - mirror) * grazing2 * grazing2 * grazing;
    float3 back = reflect(-toEye, normal);
    color += shine * lerp(Sky(back), Around(normal), saturate(rough * 1.3)) * 0.8 * (1 - 0.5 * rough);
    float3 middle = normalize(toEye + Sun);
    float a = max(rough * rough, 0.004), a2 = a * a, nh = saturate(dot(normal, middle)), lh = saturate(dot(Sun, middle)), bend = nh * nh * (a2 - 1) + 1;
    color += mirror * SunLight * sun * min(a2 / (UNITY_PI * bend * bend) * 0.25 / max(0.1, lh * lh * (rough + 0.5)) , 40);
    return color;
}

// ---- What the page shows ----

float3 Curve(float3 x)
{
    float3 x2 = x * x, x4 = x2 * x2;
    return 15.5 * x4 * x2 - 40.14 * x4 * x + 31.96 * x4 - 6.868 * x2 * x + 0.4298 * x2 + 0.1191 * x - 0.00232;
}

// Bright light turns pale instead of garish, as in the pictures of the map. This is the AgX curve that Blender uses too. Gives colors as a page has them.
float4 Shown(float3 color)
{
    color *= 1.25;
    color = mul(color, float3x3(0.6274, 0.0691, 0.0164, 0.3293, 0.9195, 0.0880, 0.0433, 0.0113, 0.8956));
    color = mul(color, float3x3(0.856627153, 0.137318973, 0.111898213, 0.095121241, 0.761241991, 0.076799419, 0.048251606, 0.101439036, 0.811302368));
    color = Curve(saturate((log2(max(color, 1e-10)) + 12.47393) / 16.499999));
    color = mul(color, float3x3(1.127100582, -0.141329763, -0.141329763, -0.110606643, 1.157823702, -0.110606643, -0.016493939, -0.016493939, 1.251936407));
    color = pow(max(color, 0), 2.2);
    color = mul(color, float3x3(1.6605, -0.1246, -0.0182, -0.5876, 1.1329, -0.1006, -0.0728, -0.0083, 1.1187));
    return float4(pow(saturate(color), 1 / 2.2), 1);
}

// Far away everything fades into the sky just over the roofs.
float4 Seen(float3 color, float3 world)
{
    float3 way = world - _Eye;
    float far = length(way), thick = max(0, far - _Clear) * 0.0052;
    way /= far;
    return Shown(lerp(Sky(normalize(float3(way.x, max(way.y, 0.01), way.z))), color, exp(-thick * thick)));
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
