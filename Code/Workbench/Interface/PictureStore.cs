// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Graphics;
using Fluxion.RendererCore.UI;
using Command = Fluxion.RendererCore.UI.Command;
using Fluxion.Rhi;

namespace Fluxion.Workbench.Interface;

/// <summary>A picture the interface can show.</summary>
/// <param name="Number">What it is called by; 0 is no picture.</param>
/// <param name="Opaque">Drawn without its alpha, as the picture of a scene is.</param>
public readonly record struct PictureId(int Number, bool Opaque = false)
{
    public bool IsNone => Number == 0;
}

/// <summary>The pictures the interface shows: pixels handed to it, and textures of the graphics device that others draw
/// into, such as a view's.</summary>
public sealed class PictureStore : IDisposable
{
    /// <summary>Custom draws from this number on are the store's own.</summary>
    internal const uint FirstCustom = 1u << 24;
    private const uint CoveringVertices = 3;

    private struct Entry
    {
        public Texture Texture;
        public int Width, Height;
        public bool Owned;
    }

    private readonly GraphicsDevice _graphics;
    private readonly Batcher _batcher;
    private readonly List<Entry> _entries = [default];
    private readonly Stack<int> _free = [];
    private readonly CommandList _commands = new(capacity: 8);
    private Pipeline _pipeline;
    private Sampler _sampler;
    /// <summary>The interface's renderer does not know the textures there are now yet.</summary>
    private bool _isOld;

    internal PictureStore(GraphicsDevice graphics, Batcher batcher) => (_graphics, _batcher) = (graphics, batcher);

    /// <summary>Keeps a picture of pixels.</summary>
    /// <param name="pixels">Red, green, blue and alpha, eight bits each, the top row first.</param>
    public PictureId Add(ReadOnlySpan<byte> pixels, int width, int height)
    {
        var texture = _graphics.Device.CreateTexture(new TextureDesc { Width = (uint)width, Height = (uint)height, Format = Format.Rgba8Unorm, Usage = Usage.Sampled },
            pixels, "interface picture");
        return new(Put(new Entry { Texture = texture, Width = width, Height = height, Owned = true }));
    }

    /// <summary>Reads a picture file: PNG, JPEG and what else the engine reads.</summary>
    public PictureId Add(ReadOnlySpan<byte> file)
    {
        var picture = Fluxion.Image.Image.Decode(file.ToArray());
        return Add(picture.Pixels, picture.Width, picture.Height);
    }

    /// <summary>Shows a texture that somebody else owns and draws into. It is to be removed before that is destroyed.</summary>
    public PictureId Add(Texture texture, int width, int height, bool opaque = true) =>
        new(Put(new Entry { Texture = texture, Width = width, Height = height }), opaque);

    /// <summary>Gives a picture another texture, as after a view has another size.</summary>
    public void Replace(PictureId id, Texture texture, int width, int height)
    {
        LetGo(_entries[id.Number]);
        _entries[id.Number] = new Entry { Texture = texture, Width = width, Height = height };
        _isOld = true;
    }

    public (int Width, int Height) SizeOf(PictureId id) => (_entries[id.Number].Width, _entries[id.Number].Height);

    public void Remove(PictureId id)
    {
        // Taken away twice, its number would be given to two others.
        if (id.IsNone || _entries[id.Number].Texture.IsNone) return;
        LetGo(_entries[id.Number]);
        _entries[id.Number] = default;
        _free.Push(id.Number);
        _isOld = true;
    }

    private int Put(in Entry entry)
    {
        if (!_free.TryPop(out var number))
        {
            number = _entries.Count;
            _entries.Add(default);
        }
        _entries[number] = entry;
        _isOld = true;
        return number;
    }

    private void LetGo(in Entry entry)
    {
        if (entry.Owned) _graphics.Device.Destroy(entry.Texture);
    }

    /// <summary>Has the renderer know the textures there are, once before it draws, however many came and went.</summary>
    internal void Tell()
    {
        if (!_isOld) return;
        _isOld = false;
        _batcher.SetTextures([.. _entries.Select(static entry => entry.Texture.Bits)]);
    }

    /// <summary>Draws a texture over its box without its alpha.</summary>
    internal void DrawOpaque(in Command command, Rect? scissor, in RenderTarget target)
    {
        var entry = _entries[(int)(command.As.Custom.Data - FirstCustom)];
        if (entry.Texture.IsNone) return;
        if (_pipeline.IsNone)
        {
            _pipeline = _graphics.CreatePicturePipeline(typeof(PictureStore).Assembly, "Fluxion.Workbench.opaque-picture.fxs", GraphicsDevice.ColorFormat);
            _sampler = _graphics.Device.CreateSampler(new SamplerDesc());
        }
        var box = command.Box;
        _commands.Clear();
        _commands.BeginPass(target.Pass());
        _commands.SetViewport(new Viewport(box.X, box.Y, box.Width, box.Height));
        if (scissor is { } cut) _commands.SetScissor(cut);
        else _commands.NoScissor();
        _commands.SetPipeline(_pipeline);
        _commands.SetTexture(0, entry.Texture, _sampler);
        _commands.Draw(CoveringVertices);
        _commands.EndPass();
        _graphics.Device.Submit(_commands);
    }

    public void Dispose()
    {
        foreach (var entry in _entries) LetGo(entry);
        if (_pipeline.IsNone) return;
        _graphics.Device.Destroy(_pipeline);
        _graphics.Device.Destroy(_sampler);
    }
}
