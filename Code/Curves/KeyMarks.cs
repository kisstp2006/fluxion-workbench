// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using System.Runtime.InteropServices;
using Fluxion.Core.Graphics;
using Fluxion.Rhi;
using Fluxion.Workbench.Interface;

namespace Fluxion.Workbench.Curves;

/// <summary>What a key looks like.</summary>
public enum KeyShape
{
    /// <summary>A square that stands on a corner, as any key.</summary>
    Usual = 1,
    /// <summary>One that stands level: its value waits until the next.</summary>
    Step = 2,
}

/// <summary>A colour in four bytes, as the graphics card takes it.</summary>
[StructLayout(LayoutKind.Sequential)]
internal readonly record struct ByteColor(byte R, byte G, byte B, byte A)
{
    public static implicit operator ByteColor(Color color) => new(Of(color.R), Of(color.G), Of(color.B), Of(color.A));

    private static byte Of(float share) => (byte)MathF.Round(Math.Clamp(share, 0, 1) * byte.MaxValue);
}

/// <summary>Draws the marks of keys and the lines that join them, thousands of them in one call. They are told once, and again only when any of them is another; where they are scrolled and zoomed to is told in
/// each frame with <see cref="See(AxisSight, double)"/>. Each stands on whole pixels. What is added later lies over what was there.
/// <code>
/// _marks.Clear();
/// _marks.Join(first.Time, last.Time, middle, look.Joins);
/// foreach (var key in keys) _marks.Add(key.Time, middle, look.Usual);
/// …
/// _marks.See(sight, down);
/// pass.Shade(_marks);
/// </code></summary>
public sealed class KeyMarks : IOwnShading, IDisposable
{
    [StructLayout(LayoutKind.Sequential)]
    private record struct Mark(float From, float To, float Across, float Shape, ByteColor Color);

    [StructLayout(LayoutKind.Sequential)]
    private record struct View(Vector2 Size, Vector2 From, Vector2 Beside, Vector2 Zoom, float Mark, float Thick, Vector2 Unused);

    private sealed class Instances() : OwnInstances<Mark, View>("Fluxion.Workbench.Curves.key-mark.fxs", VertexFormat.Float4, VertexFormat.UByte4Norm)
    {
        public double From, Second = 1, Across, AcrossUnit = 1;
        public float Size = TimeLook.Key;

        protected override uint Corners => 4;

        public new void Add(in Mark mark) => base.Add(mark);

        protected override View ViewIn(in OwnPlace place)
        {
            var (zoom, from) = (new Vector2((float)(Second * place.Scale), (float)(AcrossUnit * place.Scale)), new Vector2((float)From, (float)Across));
            return new(place.Size, from, new((float)((From - from.X) * zoom.X), (float)((Across - from.Y) * zoom.Y)), zoom, 2 * MathF.Round(Size * place.Scale / 2), MathF.Max(1, MathF.Round(TimeLook.Link * place.Scale)), default);
        }
    }

    private readonly Instances _instances = new();

    /// <summary>How many there are, with the lines that join them.</summary>
    public int Count => _instances.Count;

    /// <summary>How large a mark is from corner to corner, in units of the window.</summary>
    public float Size { get => _instances.Size; set => _instances.Size = value; }

    public void Clear() => _instances.Clear();

    /// <param name="across">Where it stands across the time, in units of the window from the top of all rows; or a value, for keys on a curve.</param>
    public void Add(double seconds, float across, Color color, KeyShape shape = KeyShape.Usual) => _instances.Add(new((float)seconds, (float)seconds, across, (float)shape, color));

    /// <summary>A line from one key to another, under what is added after it.</summary>
    public void Join(double from, double to, float across, Color color) => _instances.Add(new((float)from, (float)to, across, 0, color));

    /// <summary>What of them is in sight.</summary>
    /// <param name="down">How far the rows are scrolled down, in units of the window.</param>
    public void See(AxisSight time, double down) => (_instances.From, _instances.Second, _instances.Across, _instances.AcrossUnit) = (time.From, time.Unit, down, 1);

    /// <summary>What of keys on a curve is in sight, which stand at their values.</summary>
    /// <param name="top">The value at the top.</param>
    public void See(AxisSight time, AxisSight values, double top) => (_instances.From, _instances.Second, _instances.Across, _instances.AcrossUnit) = (time.From, time.Unit, top, -values.Unit);

    void IOwnShading.Draw(GraphicsDevice graphics, in OwnPlace place) => _instances.Draw(graphics, place);

    public void Dispose() => _instances.Dispose();
}
