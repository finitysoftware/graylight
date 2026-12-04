using System.Runtime.InteropServices;
using Vortice.D3DCompiler;
using Vortice.Direct3D;

namespace Graylight.Desktop.Graphics;

// The output is premultiplied alpha, which DWM uses as the window's transparency against the desktop.
static class Shaders
{
    const string HlslSource = @"
        cbuffer ViewCB : register(b0)
        {
            float4x4 Transform;
            float4 TintColor;
            float Opacity;
            float Dither;
            float2 Size;
            float CornerRadius;
            float Rim;
        };

        // Bound only for PSForMonitor. The layout matches MonitorConstants.
        cbuffer MonitorCB : register(b1)
        {
            float4 MixRed, MixGreen, MixBlue;
            float4 Stored[256];
        };

        Texture2D    gTex     : register(t0);
        SamplerState gSampler : register(s0);

        struct VSIn  { float2 pos : POSITION; float2 uv : TEXCOORD0; };
        struct PSIn  { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };

        PSIn VSMain(VSIn v)
        {
            PSIn o;
            o.pos = mul(float4(v.pos, 0.0, 1.0), Transform);
            o.uv  = v.uv;
            return o;
        }

        // A solid colour when the tint has any alpha, the texture otherwise. Both are straight alpha.
        float4 Colour(PSIn p)
        {
            return TintColor.a > 0.0 ? TintColor : gTex.Sample(gSampler, p.uv);
        }

        // How much of the pixel lies in a box of this half size centred on the quad, its corners rounded by the radius,
        // with an edge one pixel soft. The distance is measured from the box's edge, or from the circle a corner is cut
        // along.
        float Inside(float2 fromCentre, float2 halfSize, float radius)
        {
            float2 beyond = abs(fromCentre) - (halfSize - radius);
            float distance = length(max(beyond, 0.0)) + min(max(beyond.x, beyond.y), 0.0) - radius;
            return saturate(0.5 - distance);
        }

        // Rounds the quad's corners by CornerRadius pixels; a radius of zero leaves them square. On a rounded quad, a Rim
        // leaves only a band that wide along the edge, its inner corners rounded by as much less.
        float Coverage(PSIn p)
        {
            if (CornerRadius <= 0.0) return 1.0;

            float2 fromCentre = (p.uv - 0.5) * Size;
            float covered = Inside(fromCentre, Size * 0.5, CornerRadius);
            return Rim > 0.0 ? covered - Inside(fromCentre, Size * 0.5 - Rim, CornerRadius - Rim) : covered;
        }

        // Premultiplies, so one multiply fades colour and coverage together. A gradient finer than one 8-bit step per
        // pixel would band, so per-pixel noise of half a step either way makes the rounding fall on both sides.
        float4 Finished(PSIn p, float4 color)
        {
            float4 result = float4(color.rgb * color.a, color.a) * Opacity * Coverage(p);

            float noise = frac(52.9829189 * frac(dot(p.pos.xy, float2(0.06711056, 0.00583715))));
            return result + (noise - 0.5) / 255.0 * Dither;
        }

        float4 PSMain(PSIn p) : SV_TARGET
        {
            return Finished(p, Colour(p));
        }

        // sRGB decoded to linear light, mixed into the monitor's primaries, clipped to what it can show, and taken back
        // through its curves: DisplayTransform.Steps (256) points spaced evenly in the cube root of the light,
        // interpolated between the nearest two.
        float3 ForMonitor(float3 srgb)
        {
            float3 light = srgb <= 0.04045 ? srgb / 12.92 : pow((srgb + 0.055) / 1.055, 2.4);
            float3 mixed = saturate(float3(dot(MixRed.rgb, light), dot(MixGreen.rgb, light), dot(MixBlue.rgb, light)));

            float3 position = pow(mixed, 1.0 / 3.0) * 255.0;
            int3 below = min(int3(position), 254);
            float3 between = position - below;
            return float3(lerp(Stored[below.r].r, Stored[below.r + 1].r, between.r),
                          lerp(Stored[below.g].g, Stored[below.g + 1].g, between.g),
                          lerp(Stored[below.b].b, Stored[below.b + 1].b, between.b));
        }

        float4 PSForMonitor(PSIn p) : SV_TARGET
        {
            float4 color = Colour(p);
            return Finished(p, float4(ForMonitor(color.rgb), color.a));
        }

        // One triangle covering the whole target, built from the vertex id alone.
        float4 VSWholeTarget(uint id : SV_VertexID) : SV_POSITION
        {
            float2 corner = float2((id << 1) & 2, id & 2);
            return float4(corner * float2(2.0, -2.0) + float2(-1.0, 1.0), 0.0, 1.0);
        }

        // Averages the two by two texels each target pixel stands for. An odd size halves down, leaving the last row or
        // column out; a source one texel wide or high reads that texel twice. Colours are straight alpha, so they are
        // weighted by alpha; where all four are transparent, 0/0 is NaN, which a UNORM target stores as zero.
        float4 PSHalve(float4 pos : SV_POSITION) : SV_TARGET
        {
            uint width, height;
            gTex.GetDimensions(width, height);

            int2 near = int2(pos.xy) * 2;
            int2 far = min(near + 1, int2(width, height) - 1);
            float4 a = gTex.Load(int3(near, 0));
            float4 b = gTex.Load(int3(far.x, near.y, 0));
            float4 c = gTex.Load(int3(near.x, far.y, 0));
            float4 d = gTex.Load(int3(far, 0));

            float alpha = a.a + b.a + c.a + d.a;
            float3 colour = a.rgb * a.a + b.rgb * b.a + c.rgb * c.a + d.rgb * d.a;
            return float4(colour / alpha, alpha * 0.25);
        }
    ";

    public static byte[] Compile(string entryPoint, string profile)
    {
        Compiler.Compile(HlslSource, entryPoint, "main", profile, out Blob? blob, out Blob? errors);
        using (errors)
        using (blob)
        {
            if (blob is null) throw new InvalidOperationException($"{entryPoint} failed to compile: {errors?.AsString()}");

            byte[] bytes = new byte[(int)(nuint)blob.BufferSize];
            Marshal.Copy(blob.BufferPointer, bytes, 0, bytes.Length);
            return bytes;
        }
    }
}
