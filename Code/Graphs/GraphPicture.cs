// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Core.Graphics;
using Fluxion.Workbench.Look;

namespace Fluxion.Workbench.Graphs;

/// <summary>A box of a <see cref="GraphPicture"/>, in the units of its graph.</summary>
public readonly record struct PictureBox(Vector2 At, Vector2 Size, Color Colour);
/// <summary>A line of a <see cref="GraphPicture"/>, in the units of its graph.</summary>
public readonly record struct PictureLine(Vector2 From, Vector2 To, Color Colour);

/// <summary>A graph from far away as pixels, as the small picture of its file: boxes in the colours of their families, and lines between them. It needs neither a window nor the graphics card.
/// <code>return Task.FromResult(GraphPicture.OfCards(shown.Graph, shell.Looks.Theme, size, cancelled));</code></summary>
public sealed class GraphPicture
{
    /// <summary>In pixels: how thick a line is at least. As shares of the picture: what stays free around it, and how wide the widest box is at most.</summary>
    private const float Thin = 1.2f, Edge = 0.08f, LargestBox = 0.34f;
    private const int BytesOfPixel = 4;

    private readonly int _size;
    private readonly byte[] _pixels;

    private GraphPicture(int size) => (_size, _pixels) = (size, new byte[size * size * BytesOfPixel]);

    /// <returns>Red, green, blue and alpha with a byte each; null where there are no boxes.</returns>
    public static (byte[] Pixels, int Width, int Height)? Of(IReadOnlyCollection<PictureBox> boxes, IEnumerable<PictureLine> lines, int size, CancellationToken cancelled = default)
    {
        const float PixelsOfLine = 96;
        if (boxes.Count == 0 || size < 1) return null;
        var (least, most, widest) = (new Vector2(float.MaxValue), new Vector2(float.MinValue), 1f);
        foreach (var box in boxes) (least, most, widest) = (Vector2.Min(least, box.At), Vector2.Max(most, box.At + box.Size), MathF.Max(widest, box.Size.X));
        var whole = most - least;
        var scale = MathF.Min(size * (1 - 2 * Edge) / MathF.Max(MathF.Max(whole.X, whole.Y), 1), size * LargestBox / widest);
        var aside = (new Vector2(size) - whole * scale) / 2 - least * scale;
        var picture = new GraphPicture(size);
        foreach (var line in lines)
        {
            cancelled.ThrowIfCancellationRequested();
            picture.Draw(line.From * scale + aside, line.To * scale + aside, MathF.Max(Thin, size / PixelsOfLine), line.Colour);
        }
        foreach (var box in boxes) picture.Fill(box.At * scale + aside, Vector2.Max(box.Size * scale, Vector2.One), box.Colour);
        return (picture._pixels, size, size);
    }

    /// <summary>Of a graph of cards, whose sizes are known without a sheet.</summary>
    /// <returns>Null where it has no cards, or none of them was given a place yet.</returns>
    public static (byte[] Pixels, int Width, int Height)? OfCards(GraphModel graph, Theme theme, int size, CancellationToken cancelled = default)
    {
        const float ArrowAlpha = 0.8f;
        if (graph.IsUnplaced) return null;
        var cards = graph.Nodes.Where(static node => node.Card is not null).ToDictionary(static node => node.Key, node => new PictureBox(node.At,
            node.Card!.IsPill ? new(GraphLook.PillWidth, GraphLook.PillHeight) : new(GraphLook.CardWidth, GraphLook.CardHeight), theme.Of(GraphLook.Families + node.Family, theme[Ink.Quiet])));
        var arrow = theme.Of("graph.arrow", Color.White).WithAlpha(ArrowAlpha);
        var lines = new List<PictureLine>();
        foreach (var wire in graph.Wires)
        {
            if (!cards.TryGetValue(wire.From.Node, out var from) || !cards.TryGetValue(wire.To.Node, out var to) || from == to) continue;
            var way = ArrowLane.Between(from.At, from.Size, to.At, to.Size);
            lines.Add(new(way.From, way.To, arrow));
        }
        return Of(cards.Values, lines, size, cancelled);
    }

    private void Draw(Vector2 from, Vector2 to, float thick, Color colour)
    {
        var way = to - from;
        var length = MathF.Max(way.LengthSquared(), 1e-6f);
        Cover(Vector2.Min(from, to) - new Vector2(thick), Vector2.Max(from, to) + new Vector2(thick), colour,
            point => Vector2.Distance(point, from + way * Math.Clamp(Vector2.Dot(point - from, way) / length, 0, 1)) - thick / 2);
    }

    private void Fill(Vector2 at, Vector2 large, Color colour)
    {
        const float RoundShare = 0.35f;
        var (middle, half) = (at + large / 2, large / 2);
        // Round corners, of what stays of a box when it is small.
        var round = MathF.Min(half.X, half.Y) * RoundShare;
        Cover(at, at + large, colour, point =>
        {
            var beyond = Vector2.Abs(point - middle) - half + new Vector2(round);
            return Vector2.Max(beyond, Vector2.Zero).Length() + MathF.Min(MathF.Max(beyond.X, beyond.Y), 0) - round;
        });
    }

    /// <summary>The edges are smooth: how much of a pixel is covered comes from how far it is from the edge.</summary>
    /// <param name="outside">How far a point is outside of the shape, in pixels; below nought inside.</param>
    private void Cover(Vector2 least, Vector2 most, Color colour, Func<Vector2, float> outside)
    {
        for (var y = Math.Max((int)least.Y - 1, 0); y < Math.Min((int)most.Y + 2, _size); y++)
            for (var x = Math.Max((int)least.X - 1, 0); x < Math.Min((int)most.X + 2, _size); x++)
                if (Math.Clamp(0.5f - outside(new(x + 0.5f, y + 0.5f)), 0, 1) * colour.A is > 0 and var share) Put(_pixels.AsSpan((y * _size + x) * BytesOfPixel, BytesOfPixel), colour, share);
    }

    private static void Put(Span<byte> pixel, Color colour, float share)
    {
        const float Full = byte.MaxValue;
        var before = pixel[3] / Full;
        var after = share + before * (1 - share);
        byte Mixed(byte now, float given) => (byte)MathF.Round((given * share + now / Full * before * (1 - share)) / after * Full);
        (pixel[0], pixel[1], pixel[2], pixel[3]) = (Mixed(pixel[0], colour.R), Mixed(pixel[1], colour.G), Mixed(pixel[2], colour.B), (byte)MathF.Round(after * Full));
    }
}
