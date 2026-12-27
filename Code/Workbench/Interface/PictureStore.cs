// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.InteropServices;
using Fluxion.Core.Graphics;
using Fluxion.RendererCore.UI;
using Command = Fluxion.RendererCore.UI.Command;
using Fluxion.Rhi;

namespace Fluxion.Workbench.Interface;

/// <summary>A picture the interface can show.</summary>
/// <param name="Number">What it is called by; 0 is no picture.</param>
/// <param name="Opaque">Drawn without its alpha, as the picture of a scene is.</param>
/// <param name="IsSharp">With <paramref name="Opaque"/>: made larger its pixels are seen as they are, and not smoothed.</param>
public readonly record struct PictureId(int Number, bool Opaque = false, bool IsSharp = false)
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
        public bool Owned, IsSharp;
        /// <summary>The pixels of one read from a file, which is often shown much smaller than it is.</summary>
        public byte[]? Pixels;
    }

    private readonly GraphicsDevice _graphics;
    private readonly Batcher _batcher;
    private readonly List<Entry> _entries = [default];
    private readonly Stack<int> _free = [];
    /// <summary>What was made of a picture for a smaller place, by that one and the width in pixels.</summary>
    private readonly Dictionary<(int Of, int Width), PictureId> _smaller = [];
    private readonly CommandList _commands = new(capacity: 8);
    private Pipeline _pipeline;
    private Sampler _sampler, _sharp;
    /// <summary>The interface's renderer does not know the textures there are now yet.</summary>
    private bool _isOld;
    private readonly List<ulong> _told = [];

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
        var id = Add(picture.Pixels, picture.Width, picture.Height);
        _entries[id.Number] = _entries[id.Number] with { Pixels = picture.Pixels };
        return id;
    }

    /// <summary>A picture for a place of so many pixels. One of a file that is more than so much larger is made as small as that by the mean of its pixels:
    /// read as it is, most of them would be left out, and its edges be toothed.</summary>
    internal PictureId For(PictureId id, int width)
    {
        const float LargestAsItIs = 1.5f;
        var entry = _entries[id.Number];
        if (entry.Pixels is null || width <= 0 || entry.Width < width * LargestAsItIs) return id;
        if (_smaller.TryGetValue((id.Number, width), out var known)) return known;
        var height = Math.Max(1, (int)MathF.Round((float)width * entry.Height / entry.Width));
        return _smaller[(id.Number, width)] = Add(Shrunk(entry.Pixels, entry.Width, entry.Height, width, height), width, height);
    }

    /// <summary>A picture made smaller: each pixel is the mean of those it stands for, the clear ones counting for less.</summary>
    public static byte[] Shrunk(ReadOnlySpan<byte> pixels, int fromWidth, int fromHeight, int width, int height)
    {
        const int Channels = 4, Alpha = 3, Full = 255;
        var small = new byte[width * height * Channels];
        for (var y = 0; y < height; y++)
            for (var x = 0; x < width; x++)
            {
                var (left, right) = (x * fromWidth / width, Math.Max(x * fromWidth / width + 1, (x + 1) * fromWidth / width));
                var (top, bottom) = (y * fromHeight / height, Math.Max(y * fromHeight / height + 1, (y + 1) * fromHeight / height));
                var (red, green, blue, alpha) = (0L, 0L, 0L, 0L);
                for (var row = top; row < bottom; row++)
                    for (var at = (row * fromWidth + left) * Channels; at < (row * fromWidth + right) * Channels; at += Channels)
                    {
                        var weight = pixels[at + Alpha];
                        (red, green, blue, alpha) = (red + pixels[at] * weight, green + pixels[at + 1] * weight, blue + pixels[at + 2] * weight, alpha + weight);
                    }
                var into = small.AsSpan((y * width + x) * Channels, Channels);
                if (alpha > 0) (into[0], into[1], into[2]) = ((byte)(red / alpha), (byte)(green / alpha), (byte)(blue / alpha));
                into[Alpha] = (byte)Math.Min(Full, alpha / ((right - left) * (bottom - top)));
            }
        return small;
    }

    /// <summary>Shows a texture that somebody else owns and draws into. It is to be removed before that is destroyed.</summary>
    public PictureId Add(Texture texture, int width, int height, bool opaque = true) =>
        new(Put(new Entry { Texture = texture, Width = width, Height = height }), opaque);

    /// <summary>Gives a picture another texture, as after a view has another size, or in each frame.</summary>
    public void Replace(PictureId id, Texture texture, int width, int height)
    {
        LetGo(_entries[id.Number]);
        _entries[id.Number] = new Entry { Texture = texture, Width = width, Height = height, IsSharp = id.IsSharp };
        _isOld = true;
    }

    public (int Width, int Height) SizeOf(PictureId id) => (_entries[id.Number].Width, _entries[id.Number].Height);

    public void Remove(PictureId id)
    {
        // Taken away twice, its number would be given to two others.
        if (id.IsNone || _entries[id.Number].Texture.IsNone) return;
        foreach (var (of, small) in _smaller.Where(each => each.Key.Of == id.Number).ToArray())
        {
            _smaller.Remove(of);
            Remove(small);
        }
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
        _told.Clear();
        foreach (var entry in _entries) _told.Add(entry.Texture.Bits);
        _batcher.SetTextures(CollectionsMarshal.AsSpan(_told));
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
            _sharp = _graphics.Device.CreateSampler(new SamplerDesc { MinFilter = Filter.Nearest, MagFilter = Filter.Nearest });
        }
        var box = command.Box;
        _commands.Clear();
        _commands.BeginPass(target.Pass());
        _commands.SetViewport(new Viewport(box.X, box.Y, box.Width, box.Height));
        if (scissor is { } cut) _commands.SetScissor(cut);
        else _commands.NoScissor();
        _commands.SetPipeline(_pipeline);
        _commands.SetTexture(0, entry.Texture, entry.IsSharp ? _sharp : _sampler);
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
        _graphics.Device.Destroy(_sharp);
    }
}
