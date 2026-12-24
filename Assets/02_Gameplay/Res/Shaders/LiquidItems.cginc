// Bubbles, ice cubes and clouds floating in a liquid, shared by the pipes (liquid.shader), the hoses (Hose2D.shader) and the
// tanks (tank_liquid.shader). _ItemTex = Sprites/Liquid/liquid_items.png, 4 cells: bubble, ice, cloud, steam;
// R = how white (0 = colour of the liquid), A = cover.
#ifndef LIQUID_ITEMS
#define LIQUID_ITEMS
sampler2D _ItemTex;

float ItemHash (float n) { return frac(sin(n * 12.9898 + 4.1) * 43758.5453); }

// cell 0..3 drawn at d (-1..1 = its box); px = size of a screen pixel in d
float2 Item (float cell, float2 d, float px)
{
    if (max(abs(d.x), abs(d.y)) > 1) return 0;
    float2 uv = float2((cell + d.x * 0.5 + 0.5) * 0.25, d.y * 0.5 + 0.5);
    return tex2Dgrad(_ItemTex, uv, float2(px * 0.125, 0), float2(0, px * 0.5)).ra;
}

float3 OverItem (float3 c, float2 item, float3 body, float alpha) { return lerp(c, lerp(body, 1, item.x), item.y * alpha); }

// Carried along a pipe: st = (distance along, distance across), w = half width of the liquid, px = size of a screen pixel,
// look = (share of bubbles, their alpha, extra item: 0 none 1 ice 2 cloud, bubble size), flow = travel in half widths per second.
float3 PipeItems (float3 c, float2 st, float w, float px, float4 look, float flow)
{
    float3 body = c;
    for (int k = 0; k < 5; k++)
    {
        bool big = k == 0, extra = k > 2;
        if (extra && (look.z < 0.5 || (look.z > 1.5 && k > 3))) break;
        float cell = w * (extra ? (look.z > 1.5 ? 5.2 : 1.6 + 0.4 * (k - 3)) : big ? 3.3 : 1.7 + 0.4 * k);
        float x = (st.x - _Time.y * w * flow * (1 + 0.08 * k)) / cell, id = floor(x);
        float h = ItemHash(fmod(id, 61.0) + 17.0 * k), h2 = frac(h * 57.31), h3 = frac(h * 131.7);
        if (!extra && h3 > look.x) continue;
        float r = extra ? w * (look.z > 1.5 ? 0.72 : lerp(0.32, 0.44, h2)) : w * look.w * (big ? lerp(0.38, 0.52, h2) : lerp(0.15, 0.27, h2));
        float room = saturate(r / cell);
        float2 d = float2((x - id - lerp(room, 1 - room, h)) * cell, st.y - (h2 - 0.5) * 2 * (w * 0.92 - r) - w * 0.05 * sin(_Time.y * 3.0 + h * 40.0));
        if (extra && look.z < 1.5) { float a = (h3 - 0.5) * 2.4 + _Time.y * (h - 0.5), sa = sin(a), ca = cos(a); d = float2(d.x * ca - d.y * sa, d.x * sa + d.y * ca); }
        c = OverItem(c, Item(extra ? look.z : 0, d / r, px / r), body, extra ? 0.8 : look.y);
    }
    return c;
}
#endif
