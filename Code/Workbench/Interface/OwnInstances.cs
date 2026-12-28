// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Fluxion.Core.Graphics;
using Fluxion.Rhi;

namespace Fluxion.Workbench.Interface;

/// <summary>Many things of one kind in an <see cref="IOwnDrawing"/> that a shader draws in one call, as the wires of a graph. They stay on the graphics card until any of
/// them changes, so that to move and to zoom them costs next to nothing, however many there are.</summary>
/// <typeparam name="TThing">What the shader is told of each: its attributes, in their order.</typeparam>
/// <typeparam name="TView">What it is told of all of them: its uniform block, which changes from frame to frame.</typeparam>
/// <param name="shader">The name that the file of the shader has in the assembly of the class. It draws a strip of triangles for each thing.</param>
/// <param name="attributes">What kind of number each attribute is.</param>
public abstract class OwnInstances<TThing, TView>(string shader, params VertexFormat[] attributes) : IOwnShading, IDisposable where TThing : unmanaged where TView : unmanaged
{
    private const int FirstRoom = 256;

    private readonly CommandList _commands = new(16);
    private TThing[] _things = new TThing[FirstRoom];
    /// <summary>How many there is room for on the graphics card.</summary>
    private int _room;
    private bool _isOld;
    private GraphicsDevice? _graphics;
    private Pipeline _pipeline;
    private Rhi.Shader _shader;
    private GpuBuffer _view, _instances;

    public int Count { get; private set; }
    protected ReadOnlySpan<TThing> Things => _things.AsSpan(0, Count);

    public void Clear() => (Count, _isOld) = (0, true);

    protected void Add(in TThing thing)
    {
        if (Count == _things.Length) Array.Resize(ref _things, Count * 2);
        _things[Count++] = thing;
        _isOld = true;
    }

    /// <summary>What the shader is told of all of them in this frame.</summary>
    protected abstract TView ViewIn(in OwnPlace place);

    /// <summary>How many corners the strip of each has now.</summary>
    protected abstract uint Corners { get; }

    public void Draw(GraphicsDevice graphics, in OwnPlace place)
    {
        if (Count == 0) return;
        var device = graphics.Device;
        if (_graphics is null) Make(graphics);
        var size = (uint)Unsafe.SizeOf<TThing>();
        if (_isOld)
        {
            _isOld = false;
            if (_room < Count)
            {
                if (_room > 0) device.Destroy(_instances);
                _room = _things.Length;
                _instances = device.CreateBuffer(BufferKind.Vertex, (nuint)(_room * size), true, shader);
            }
            device.UpdateBuffer(_instances, 0, MemoryMarshal.AsBytes(_things.AsSpan(0, Count)));
        }
        var view = ViewIn(place);
        device.UpdateBuffer(_view, 0, MemoryMarshal.AsBytes(new ReadOnlySpan<TView>(in view)));
        _commands.Clear();
        _commands.BeginPass(place.Target.Pass());
        _commands.SetViewport(new Viewport(place.At.X, place.At.Y, place.Size.X, place.Size.Y));
        _commands.SetScissor(place.Cut);
        _commands.SetPipeline(_pipeline);
        _commands.SetVertexBuffer(0, _instances);
        _commands.SetUniformBuffer(0, _view);
        _commands.Draw(Corners, (uint)Count);
        _commands.EndPass();
        device.Submit(_commands);
    }

    private void Make(GraphicsDevice graphics)
    {
        _graphics = graphics;
        (_shader, var module) = graphics.CreateShader(GraphicsDevice.ReadShader(GetType().Assembly, shader), shader);
        var (described, offset) = (new VertexAttribute[attributes.Length], 0u);
        for (var place = 0; place < attributes.Length; place++)
        {
            described[place] = new((uint)place, attributes[place], offset);
            offset += SizeOf(attributes[place]);
        }
        if (offset != Unsafe.SizeOf<TThing>()) throw new InvalidOperationException($"the attributes of {shader} are {offset} bytes, and {typeof(TThing).Name} is {Unsafe.SizeOf<TThing>()}");
        _pipeline = graphics.Device.CreatePipeline(new PipelineSetup
        {
            Shader = _shader,
            Attributes = described,
            Buffers = [new(offset, VertexStep.PerInstance)],
            Topology = Topology.TriangleStrip,
            Blend = BlendState.Alpha,
            UniformBlocks = [.. module.Blocks.Select(static block => block.Name)],
            ColorFormats = [GraphicsDevice.ColorFormat],
            Label = shader,
        });
        _view = graphics.Device.CreateBuffer(BufferKind.Uniform, (nuint)Unsafe.SizeOf<TView>(), true, shader);
    }

    /// <summary>In bytes.</summary>
    private static uint SizeOf(VertexFormat format) => format switch
    {
        VertexFormat.Float2 => 2 * sizeof(float),
        VertexFormat.Float3 => 3 * sizeof(float),
        VertexFormat.Float4 => 4 * sizeof(float),
        _ => sizeof(float),
    };

    public void Dispose()
    {
        if (_graphics is not { Device: var device }) return;
        device.Destroy(_pipeline);
        device.Destroy(_shader);
        device.Destroy(_view);
        if (_room > 0) device.Destroy(_instances);
        (_graphics, _room, _isOld) = (null, 0, true);
        GC.SuppressFinalize(this);
    }
}
