// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using System.Runtime.InteropServices;
using Fluxion.Core.Graphics;
using Fluxion.Rhi;
using Fluxion.Workbench.Interface;

namespace Fluxion.Workbench.Graphs;

/// <summary>Draws wires, all of them in one call. What they are is on the graphics card until it changes; to move the sheet costs nothing.</summary>
internal sealed class GraphWires : IOwnShading, IDisposable
{
    private const string Label = "graph wires";
    private const int Corners = 50;
    private const int FirstRoom = 256;

    [StructLayout(LayoutKind.Sequential)]
    private record struct Wire(Vector4 Ends, Color From, Color To, Vector4 Shape);

    [StructLayout(LayoutKind.Sequential)]
    private record struct View(Vector2 At, Vector2 Size, float Zoom, float Scale, Vector2 Unused);

    /// <summary>A wire is four parts of four numbers each.</summary>
    private const uint PartSize = 4 * sizeof(float), WireSize = 4 * PartSize;

    private readonly CommandList _commands = new(16);
    private Wire[] _wires = new Wire[FirstRoom];
    private int _count, _room;
    private bool _isOld;
    private GraphicsDevice? _graphics;
    private Pipeline _pipeline;
    private GpuBuffer _view, _instances;

    /// <summary>The place of the sheet in the upper left, and how large it is seen.</summary>
    public Vector2 At { get; set; }
    public float Zoom { get; set; } = 1;
    public int Count => _count;

    public void Clear() => (_count, _isOld) = (0, true);

    /// <param name="width">In units of the window.</param>
    /// <param name="dash">How long the parts of a broken one are; 0 for a whole one.</param>
    public void Add(in GraphCurve curve, Color from, Color to, float width, float dash = 0)
    {
        if (_count == _wires.Length) Array.Resize(ref _wires, _count * 2);
        _wires[_count++] = new(new(curve.From, curve.To.X, curve.To.Y), from, to, new(curve.Pull, width, dash, 0));
        _isOld = true;
    }

    public void Draw(GraphicsDevice graphics, in OwnPlace place)
    {
        if (_count == 0) return;
        var device = graphics.Device;
        if (_graphics is null) Make(graphics);
        if (_isOld)
        {
            _isOld = false;
            if (_room < _count)
            {
                if (_room > 0) device.Destroy(_instances);
                _room = _wires.Length;
                _instances = device.CreateBuffer(BufferKind.Vertex, (nuint)(_room * WireSize), true, Label);
            }
            device.UpdateBuffer(_instances, 0, MemoryMarshal.AsBytes(_wires.AsSpan(0, _count)));
        }
        var view = new View(At, place.Size, Zoom * place.Scale, place.Scale, default);
        device.UpdateBuffer(_view, 0, MemoryMarshal.AsBytes(new ReadOnlySpan<View>(in view)));
        _commands.Clear();
        _commands.BeginPass(place.Target.Pass());
        _commands.SetViewport(new Viewport(place.At.X, place.At.Y, place.Size.X, place.Size.Y));
        _commands.SetScissor(place.Cut);
        _commands.SetPipeline(_pipeline);
        _commands.SetVertexBuffer(0, _instances, 0);
        _commands.SetUniformBuffer(0, _view);
        _commands.Draw(Corners, (uint)_count);
        _commands.EndPass();
        device.Submit(_commands);
    }

    private void Make(GraphicsDevice graphics)
    {
        _graphics = graphics;
        var (shader, module) = graphics.CreateShader(GraphicsDevice.ReadShader(typeof(GraphWires).Assembly, "Fluxion.Workbench.Graphs.graph-wire.fxs"), Label);
        _pipeline = graphics.Device.CreatePipeline(new PipelineSetup
        {
            Shader = shader,
            Attributes =
            [
                new(0, VertexFormat.Float4, 0, 0), new(1, VertexFormat.Float4, PartSize, 0), new(2, VertexFormat.Float4, 2 * PartSize, 0), new(3, VertexFormat.Float4, 3 * PartSize, 0),
            ],
            Buffers = [new(WireSize, VertexStep.PerInstance)],
            Topology = Topology.TriangleStrip,
            Blend = BlendState.Alpha,
            UniformBlocks = [.. module.Blocks.Select(block => block.Name)],
            ColorFormats = [GraphicsDevice.ColorFormat],
            Label = Label,
        });
        _view = graphics.Device.CreateBuffer(BufferKind.Uniform, (nuint)Marshal.SizeOf<View>(), true, Label);
    }

    public void Dispose()
    {
        if (_graphics is not { Device: var device }) return;
        device.Destroy(_pipeline);
        device.Destroy(_view);
        if (_room > 0) device.Destroy(_instances);
        _graphics = null;
    }
}
