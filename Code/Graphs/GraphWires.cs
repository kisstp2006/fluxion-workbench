// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using System.Runtime.InteropServices;
using Fluxion.Rhi;
using Fluxion.Workbench.Interface;

namespace Fluxion.Workbench.Graphs;

[StructLayout(LayoutKind.Sequential)]
internal record struct GraphWireShape(Vector4 Ends, Color From, Color To, Vector4 Shape);

[StructLayout(LayoutKind.Sequential)]
internal record struct GraphWireView(Vector2 At, Vector2 Size, float Zoom, float Scale, Vector2 Unused);

/// <summary>Draws wires, all of them in one call.</summary>
internal sealed class GraphWires() : OwnInstances<GraphWireShape, GraphWireView>("Fluxion.Workbench.Graphs.graph-wire.fxs", VertexFormat.Float4, VertexFormat.Float4, VertexFormat.Float4, VertexFormat.Float4)
{
    protected override uint Corners => 50;

    /// <summary>The place of the sheet in the upper left, and how large it is seen.</summary>
    public Vector2 At { get; set; }
    public float Zoom { get; set; } = 1;

    /// <param name="width">In units of the window.</param>
    /// <param name="dash">How long the parts of a broken one are; 0 for a whole one.</param>
    public void Add(in GraphCurve curve, Color from, Color to, float width, float dash = 0) => Add(new(new(curve.From, curve.To.X, curve.To.Y), from, to, new(curve.Pull, width, dash, (float)curve.Way)));

    protected override GraphWireView ViewIn(in OwnPlace place) => new(At, place.Size, Zoom * place.Scale, place.Scale, default);
}
