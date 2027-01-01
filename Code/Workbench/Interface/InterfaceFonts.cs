// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Graphics;
using FontFace = Fluxion.RendererCore.Fonts.Font;

namespace Fluxion.Workbench.Interface;

/// <summary>Words on one line as a picture: white, with how much of each pixel they cover as its alpha.</summary>
/// <param name="Middle">How far down the middle of its large letters is, in pixels.</param>
public readonly record struct WordPicture(byte[] Pixels, int Width, int Height, float Middle);

/// <summary>The faces of the window: words, strong words, icons, code and slanted words. All windows of a program share them.</summary>
public sealed class InterfaceFonts : IDisposable
{
    /// <summary>Faces for code, the first that the system has.</summary>
    private static readonly string[] CodeFiles = ["JetBrainsMono-Regular.ttf", "CascadiaMono.ttf", "CascadiaCode.ttf", "consola.ttf"];

    /// <summary>How far to the right the letters of slanted words lean, for each unit up: a little over nine degrees.</summary>
    private const float Slant = 0.17f;

    public InterfaceFonts() => Faces = [Built("Inter-Regular.ttf"), Built("Inter-SemiBold.ttf"), new FontFace(Icons.Font), Code(), Built("Inter-Regular.ttf", Slant)];

    internal FontFace[] Faces { get; }

    /// <summary>Strong words as a picture, for those that stand aslant over something, which the interface does not write.</summary>
    /// <param name="size">Of its letters, in pixels to the em.</param>
    public WordPicture PictureOf(string words, int size)
    {
        const int Channels = 4, Alpha = 3;
        var face = Faces[PanelUi.StrongFont];
        var scale = face.ScaleFor(size);
        var (width, high, feet) = ((int)MathF.Ceiling(face.Measure(scale, words)) + 2, (int)MathF.Ceiling(face.LineHeight(scale)), face.Ascent(scale));
        var pixels = new byte[width * high * Channels];
        pixels.AsSpan().Fill(byte.MaxValue);
        for (var at = Alpha; at < pixels.Length; at += Channels) pixels[at] = 0;
        var (across, before) = (1f, (ushort)0);
        foreach (var letter in words.EnumerateRunes())
        {
            var glyph = face.GlyphFor(letter.Value);
            if (before != 0) across += face.Kern(before, glyph) * scale;
            var drawn = face.Render(glyph, scale);
            var (left, top) = ((int)MathF.Round(across + drawn.Left), (int)MathF.Round(feet - drawn.Top));
            for (var y = 0; y < drawn.Height; y++)
                for (var x = 0; x < drawn.Width; x++)
                    if ((uint)(left + x) < (uint)width && (uint)(top + y) < (uint)high)
                    {
                        ref var covered = ref pixels[((top + y) * width + left + x) * Channels + Alpha];
                        covered = Math.Max(covered, drawn.Pixels[y * drawn.Width + x]);
                    }
            across += face.Advance(glyph) * scale;
            before = glyph;
        }
        return new(pixels, width, high, feet - face.Render(face.GlyphFor(LargeLetter), scale).Top / 2f);
    }

    private const char LargeLetter = 'H';

    private static FontFace Built(string file, float slant = 0)
    {
        using var stream = typeof(InterfaceFonts).Assembly.GetManifestResourceStream("Fluxion.Workbench." + file)!;
        var bytes = new byte[stream.Length];
        stream.ReadExactly(bytes);
        return new FontFace(bytes) { Slant = slant };
    }

    private static FontFace Code()
    {
        var folder = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
        return CodeFiles.Select(file => Path.Combine(folder, file)).FirstOrDefault(File.Exists) is { } path ? new FontFace(File.ReadAllBytes(path)) : Built("Inter-Regular.ttf");
    }

    public void Dispose()
    {
        foreach (var face in Faces) face.Dispose();
    }
}
