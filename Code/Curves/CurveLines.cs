// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using System.Runtime.InteropServices;
using Fluxion.Core.Graphics;
using Fluxion.Rhi;
using Fluxion.Workbench.Interface;

namespace Fluxion.Workbench.Curves;

[StructLayout(LayoutKind.Sequential)]
internal record struct CurveLine(CurveBend Bend, ByteColor Color);

[StructLayout(LayoutKind.Sequential)]
internal record struct CurveLinesView(Vector2 Size, Vector2 From, Vector2 Beside, Vector2 Zoom, float Width, float Parts, Vector2 Unused);

/// <summary>Draws the lines of curves, all of them in one call. They are told once, and again only when any of them is another; what of them is in sight is told in each frame.</summary>
internal sealed class CurveLines() : OwnInstances<CurveLine, CurveLinesView>("Fluxion.Workbench.Curves.curve-line.fxs", VertexFormat.Float4, VertexFormat.Float4, VertexFormat.UByte4Norm)
{
    private double _from, _second = 1, _top, _value = 1;
    private uint _parts = 1;

    /// <summary>In units of the window.</summary>
    public float Width { get; set; } = 2;

    protected override uint Corners => 2 * (_parts + 1);

    public void Add(in CurveBend bend, Color color) => Add(new(bend, color));

    /// <param name="top">The value at the top.</param>
    public void See(AxisSight time, AxisSight values, double top) => (_from, _second, _top, _value) = (time.From, time.Unit, top, values.Unit);

    /// <summary>What of them is in sight where they stand in units of the window down from the top of all rows, and not at values.</summary>
    public void See(AxisSight time, double down) => (_from, _second, _top, _value) = (time.From, time.Unit, down, -1);

    protected override CurveLinesView ViewIn(in OwnPlace place)
    {
        var (zoom, from) = (new Vector2((float)(_second * place.Scale), (float)(-_value * place.Scale)), new Vector2((float)_from, (float)_top));
        _parts = PartsFor(zoom, place.Size.X);
        return new(place.Size, from, new((float)((_from - from.X) * zoom.X), (float)((_top - from.Y) * zoom.Y)), zoom, MathF.Max(1, Width * place.Scale), _parts, default);
    }

    /// <summary>In how many straight parts each is laid out, so that none of them is seen as straight: as the most bent of those in sight needs it.</summary>
    /// <param name="zoom">The pixels to a second and to one of the value.</param>
    /// <param name="width">Of what is seen, in pixels.</param>
    private uint PartsFor(Vector2 zoom, float width)
    {
        // A line of n parts is beside a cubic by up to three quarters of its bow over n times n.
        const float Beside = 0.12f, OfBow = 0.75f;
        const int Most = 96;
        var most = 0f;
        var (first, last) = ((float)_from, (float)(_from + width / zoom.X));
        foreach (ref readonly var line in Things)
        {
            var bend = line.Bend;
            if (bend.To.X < first || bend.From.X > last) continue;
            var bow = MathF.Max(((bend.From - 2 * bend.First + bend.Second) * zoom).Length(), ((bend.First - 2 * bend.Second + bend.To) * zoom).Length());
            // Only the share in sight is laid out, and the parts of that are as many.
            var share = MathF.Min(1, 2 * width / MathF.Max(1, (bend.To.X - bend.From.X) * zoom.X));
            most = MathF.Max(most, bow * share * share);
        }
        return (uint)Math.Clamp(MathF.Ceiling(MathF.Sqrt(OfBow * most / Beside)), 1, Most);
    }
}
