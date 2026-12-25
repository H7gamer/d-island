// D-Island - Copyright 2026 h7 (ibuildrigs) and contributors.
// Licensed under the D-Island License 1.0; see LICENSE.txt and NOTICE.txt.

// Refractive Liquid Glass: bends the captured background near the pill's edges like a lens, with
// slight colour fringing and a rim highlight towards the light. Compiled at runtime (GlassLensEffect)
// for ps_2_0, because WPF's software renderer and RenderTargetBitmap only run ps_2_0.
// Units are design units, relative to the lens box (the captured rectangle).

sampler2D input : register(s0);
float4 shape : register(c0); // pill centre x, y; half width, half height
float4 box   : register(c1); // box width, height; top radius; bottom radius
float4 lens  : register(c2); // 1 / bezel width; refraction distance; top-edge factor; dispersion
float4 light : register(c3); // light direction x, y; highlight strength; 1 / rim width
float4 inv   : register(c4); // 1 / box width; 1 / box height

float4 main(float2 uv : TEXCOORD) : COLOR
{
    float2 d = uv * box.xy - shape.xy;
    // Notch mode: the top edge sits on the screen bezel, so it neither bends nor glows. Squashing the
    // upper half towards the centre line moves that edge out of reach.
    d.y = d.y < 0 ? d.y * lens.z : d.y;
    float r = d.y < 0 ? box.z : box.w;

    // Rounded-rectangle distance, positive inside.
    float2 q = abs(d) - shape.zw + r;
    float2 qp = max(q, 0);
    float len = length(qp);
    float dist = r - len - min(max(q.x, q.y), 0);

    // Outward normal: radial in the corner arcs, otherwise the axis of the nearer edge.
    float2 axis = q.x > q.y ? float2(1, 0) : float2(0, 1);
    float2 n = (len > 0.0001 ? qp / max(len, 0.0001) : axis) * sign(d);

    float inside = dist >= 0 ? 1 : 0; // the notch shoulders get neither bending nor highlight
    float t = saturate(dist * lens.x);
    float bend = lens.y * (1 - t) * (1 - t) * inside;

    // A convex edge bends light inward, so the rim mirrors what's just inside it; red bends a little more, blue less.
    float2 off = -n * bend * inv.xy;
    float4 g = tex2D(input, uv + off);
    float red = tex2D(input, uv + off * (1 + lens.w)).r;
    float blue = tex2D(input, uv + off * (1 - lens.w)).b;
    float4 color = float4(red, g.g, blue, g.a);

    // Clear glass keeps the background vivid: a slight saturation boost.
    float luma = dot(color.rgb, float3(0.299, 0.587, 0.114));
    color.rgb = lerp(luma, color.rgb, 1.25);

    // Crisp specular rim: bright on the side facing the light, fainter on the opposite side.
    float nl = dot(n, light.xy);
    float lit = saturate(nl);
    float back = saturate(-nl);
    float rim = saturate(1 - dist * light.w);
    float glow = (lit * lit + 0.35 * back * back) * rim * rim * light.z * inside;
    color.rgb += glow * color.a; // premultiplied
    return color;
}
