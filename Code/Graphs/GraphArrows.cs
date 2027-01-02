// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using System.Runtime.InteropServices;
using Fluxion.Core.Graphics;
using Fluxion.Rhi;
using Fluxion.Workbench.Interface;

namespace Fluxion.Workbench.Graphs;

/// <summary>An arrow between two cards, as it lies: which way it goes, how far aside of the line between their middles, and where its words stand.</summary>
/// <param name="Aside">To its own left.</param>
/// <param name="Home">The share of its way where its head and its words are, while nothing else is there.</param>
/// <param name="WordsSide">1 where its words stand at its left, -1 at its right, 0 where that is as it goes: above it, or right of one that goes up or down.</param>
/// <param name="Nth">Which it is of those from a card to itself.</param>
internal readonly record struct ArrowLane(float Aside, float Home, int WordsSide, int Nth)
{
    /// <summary>The share of its way where they are.</summary>
    public float Spot { get; init; } = Home;
    /// <summary>How much farther aside its words stand than they would, past a card that is in their place.</summary>
    public float Past { get; init; }

    /// <summary>How far an arrow stays from the edges of cards, and two arrows from each other.</summary>
    private const float BesideCard = 5, Apart = 18;
    private const float LongestRound = 30, RoundPull = 52, RoundStep = 22;
    public const float HeadSize = 13;

    public static ArrowLane Alone { get; } = new(0, 0.5f, 0, 0);

    /// <summary>Gives each of the arrows between two cards a lane: those that go one way lie at their own left, as on a road.</summary>
    /// <param name="forth">Arrows from the first to the second of the two.</param>
    /// <param name="back">Those from the second to the first.</param>
    /// <param name="least">How high the lower of the two cards is.</param>
    public static void Share(List<WireBox> wires, List<int> forth, List<int> back, float least)
    {
        const float InsideCard = 9, SpotStep = 0.17f;
        var count = forth.Count + back.Count;
        if (count == 1) return;
        var apart = MathF.Min(Apart, (least - 2 * InsideCard) / (count - 1));
        for (var index = 0; index < count; index++)
        {
            var isForth = index < forth.Count;
            var wire = isForth ? forth[index] : back[index - forth.Count];
            var left = (count - 1) / 2f - index;
            // Within others an arrow has its words farther along, where the outer ones have none.
            var inside = Math.Min(index, count - 1 - index);
            var spot = 0.5f + SpotStep * ((inside + 1) / 2) * (inside % 2 == 0 ? 1 : -1);
            var side = MathF.Sign(left);
            wires[wire] = wires[wire] with { Lane = new(left * apart * (isForth ? 1 : -1), Math.Clamp(spot, 0.2f, 0.8f), isForth ? side : -side, 0) };
        }
    }

    public GraphCurve Between(NodeBox from, NodeBox to)
    {
        if (from == to)
        {
            var (edge, half) = (new Vector2(from.End.X + BesideCard, from.At.Y + from.Size.Y / 2), MathF.Min(LongestRound, from.Size.Y - 2 * BesideCard) / 2);
            return GraphCurve.Round(edge - new Vector2(0, half), edge + new Vector2(0, half), RoundPull + RoundStep * Nth);
        }
        return Between(from.At, from.Size, to.At, to.Size, Aside);
    }

    /// <summary>The line between the middles of two boxes, or so much left of it, from the edge of the one to that of the other. What has no size is a place.</summary>
    public static GraphCurve Between(Vector2 from, Vector2 fromSize, Vector2 to, Vector2 toSize, float aside = 0)
    {
        var (start, end) = (from + fromSize / 2, to + toSize / 2);
        var length = Vector2.Distance(start, end);
        if (length < 1) return GraphCurve.Straight(start, start);
        var way = (end - start) / length;
        var left = new Vector2(way.Y, -way.X) * aside;
        var (atStart, atEnd) = (WayOut(fromSize, left, way), WayOut(toSize, left, -way));
        return atStart + atEnd >= length ? GraphCurve.Straight(start + left, start + left) : GraphCurve.Straight(start + left + way * atStart, end + left - way * atEnd);
    }

    /// <summary>How far it is to the edge of a box from a place beside its middle.</summary>
    private static float WayOut(Vector2 size, Vector2 from, Vector2 way)
    {
        if (size == Vector2.Zero) return 0;
        var half = size / 2 + new Vector2(BesideCard);
        float Along(float place, float step, float edge) => MathF.Abs(step) < 1e-5f ? float.MaxValue : ((step > 0 ? edge : -edge) - place) / step;
        return MathF.Max(0, MathF.Min(Along(from.X, way.X, half.X), Along(from.Y, way.Y, half.Y)));
    }

    /// <summary>The middle of an arrow's words, so far beside it that they do not touch it.</summary>
    public Vector2 WordsAt(in GraphCurve curve, Vector2 size)
    {
        const float Beside = 10;
        var way = curve.WayAt(Spot);
        var aside = new Vector2(way.Y, -way.X);
        var isLeft = WordsSide != 0 ? WordsSide > 0 : curve.Way == CurveWay.Round || (MathF.Abs(way.X) > MathF.Abs(way.Y) ? aside.Y < 0 : aside.X > 0);
        if (!isLeft) aside = -aside;
        return curve.At(Spot) + aside * (MathF.Abs(aside.X) * size.X / 2 + MathF.Abs(aside.Y) * size.Y / 2 + Beside + Past);
    }
}

[StructLayout(LayoutKind.Sequential)]
internal record struct ArrowHeadShape(Vector4 Place, Color Color, Vector4 Size);

/// <summary>Draws the heads of arrows, all of them in one call.</summary>
internal sealed class GraphArrowHeads() : OwnInstances<ArrowHeadShape, GraphWireView>("Fluxion.Workbench.Graphs.graph-arrow.fxs", VertexFormat.Float4, VertexFormat.Float4, VertexFormat.Float4)
{
    protected override uint Corners => 4;

    /// <summary>The place of the sheet in the upper left, and how large it is seen.</summary>
    public Vector2 At { get; set; }
    public float Zoom { get; set; } = 1;

    public void Add(Vector2 middle, Vector2 way, Color color, float size) => Add(new ArrowHeadShape(new(middle, way.X, way.Y), color, new(size, 0, 0, 0)));

    protected override GraphWireView ViewIn(in OwnPlace place) => new(At, place.Size, Zoom * place.Scale, place.Scale, default);
}
