// The whole look of Blob. One pass over the window: find the nearest edge of the blended shapes,
// bend and tint the blurred picture of the screen behind it, then add rim light, shadow and icons.
// All lengths are physical pixels.

struct Shape
{
    float4 box;   // centre x, y, half width, half height
    float4 form;  // corner radius, stretch x, stretch y, art cell (-1 for none)
    float4 tint;  // colour, strength
    float4 ink;   // icon colour, icon opacity
    float4 more;  // 1 when the art has its own colours, art zoom, unused, unused
};

cbuffer Frame : register(b0)
{
    float2 size;      // window (or, while blurring, the step between samples)
    float scale;      // pixels per logical pixel (or the blur's sigma)
    float count;
    float blend;      // how far apart shapes still pull on each other
    float cell;       // side of one square in the art sheet
    float columns;    // squares per row in the art sheet
    float fade;       // opacity of everything
    float4 card;      // width, height and opacity of the card's text
    Shape shapes[16];
};

Texture2D behind : register(t0);
Texture2D art : register(t1);
Texture2D cardArt : register(t2);
SamplerState linearClamp : register(s0);

float4 VS(uint id : SV_VertexID) : SV_Position
{
    return float4(id == 1 ? 3 : -1, id == 2 ? -3 : 1, 0, 1);
}

float4 Blur(float4 pos : SV_Position, uniform float2 axis) : SV_Target
{
    float3 sum = 0;
    float total = 0;
    for (int i = -14; i <= 14; i++)
    {
        float w = exp(-0.5 * i * i / (scale * scale));
        sum += w * behind.SampleLevel(linearClamp, (pos.xy + axis * i) * size, 0).rgb;
        total += w;
    }
    return float4(sum / total, 1);
}
float4 BlurX(float4 pos : SV_Position) : SV_Target { return Blur(pos, float2(1, 0)); }
float4 BlurY(float4 pos : SV_Position) : SV_Target { return Blur(pos, float2(0, 1)); }

// Distance to a rounded box (a circle is one with full corners) and which way its edge faces.
float Distance(Shape s, float2 p, out float2 normal)
{
    p = (p - s.box.xy) / s.form.yz;
    float2 q = abs(p) - (s.box.zw - s.form.x);
    float2 m = max(q, 0);
    float l = length(m);
    normal = (l > 0.001 ? m / l : (q.x > q.y ? float2(1, 0) : float2(0, 1))) * sign(p);
    return (l + min(max(q.x, q.y), 0) - s.form.x) * min(s.form.y, s.form.z);
}

// All shapes melted together. Where two are close, their edges, colours and lenses mix too.
float Field(float2 p, out float2 normal, out float4 tint, out float depth)
{
    float d = 100000, k = max(blend, 0.01);
    normal = 0; tint = 0; depth = 1;
    for (int i = 0; i < (int)count; i++)
    {
        if (shapes[i].box.z > 0.5)
        {
            float2 n;
            float e = Distance(shapes[i], p, n);
            float h = saturate(0.5 + 0.5 * (d - e) / k);
            d = lerp(d, e, h) - k * h * (1 - h);
            normal = lerp(normal, n, h);
            tint = lerp(tint, shapes[i].tint, h);
            depth = lerp(depth, min(shapes[i].box.z, shapes[i].box.w), h);
        }
    }
    return d;
}

float4 Glass(float4 pos : SV_Position) : SV_Target
{
    float2 p = pos.xy, n, n2;
    float4 tint, t2;
    float depth, d2;
    float d = Field(p, n, tint, depth);
    if (d > 34 * scale) discard;

    float cover = saturate(0.5 - d);
    float4 result = 0;
    if (cover < 1)
    {
        float shadow = 0.2 * (1 - smoothstep(-15 * scale, 19 * scale, Field(p - float2(0, 8 * scale), n2, t2, d2)));
        result = float4(float3(0.086, 0.129, 0.227) * shadow, shadow) * (1 - cover);
    }

    if (cover > 0)
    {
        // A thick lens: flat in the middle, bending more and more towards the rim.
        float rim = min(24 * scale, depth * 0.84);
        float edge = saturate(1 + d / rim);
        float bend = (1 - sqrt(1 - edge * edge)) * min(32 * scale, depth);
        float3 c = behind.SampleLevel(linearClamp, (p - n * bend) / size, 0).rgb;
        float grey = dot(c, float3(0.213, 0.715, 0.072));
        c = saturate(grey + (c - grey) * 1.6);
        c = lerp(c, tint.rgb, tint.a);

        c = lerp(c, 1, 0.55 * saturate(n.y) * smoothstep(-9 * scale, 0, d));             // light pooling at the bottom
        float facing = abs(dot(n, float2(0.7071, 0.7071)));
        c = lerp(c, 1, saturate(d + 1.5 * scale + 0.5) * lerp(0.14, 0.92, facing * facing)); // rim light on two corners
        result += float4(c * cover, cover);
    }

    for (int i = 0; i < (int)count; i++)
    {
        float2 q = (p - shapes[i].box.xy) / (min(shapes[i].form.y, shapes[i].form.z) * max(shapes[i].more.y, 0.01)) + cell * 0.5;
        if (shapes[i].form.w >= 0 && shapes[i].ink.a > 0 && all(q > 0) && all(q < cell))
        {
            float row = floor((shapes[i].form.w + 0.5) / columns); // half a step in, so rounding can't pick the row above
            float2 at = float2(shapes[i].form.w - row * columns, row) * cell + q;
            float4 a = art.SampleLevel(linearClamp, at / float2(columns * cell, 2 * cell), 0);
            if (shapes[i].more.x < 0.5) a.rgb = shapes[i].ink.rgb * a.a;
            a *= shapes[i].ink.a;
            result = a + result * (1 - a.a);
        }
    }
    if (card.z > 0)
    {
        float2 q = p - shapes[0].box.xy + card.xy * 0.5;
        if (all(q > 0) && all(q < card.xy))
        {
            float4 a = cardArt.SampleLevel(linearClamp, q / card.xy, 0) * card.z * cover;
            result = a + result * (1 - a.a);
        }
    }
    return result * fade;
}
