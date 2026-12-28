// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;

namespace Fluxion.Workbench.Tests;

/// <summary>What a shell without a window shows, to be looked at by its pixels.</summary>
internal sealed class Picture(Fluxion.Image.DecodedImage image)
{
    private const int Channels = 4;
    private const float Most = 255;

    /// <summary>Takes the last frame, and leaves it as a file for a person to see.</summary>
    /// <param name="name">What the file is called in the folder for what is thrown away.</param>
    public static Picture Of(Shell shell, string name)
    {
        var file = Path.Combine(Path.GetTempPath(), $"workbench-{name}.png");
        shell.SavePicture(file);
        return new(Fluxion.Image.Image.Decode(File.ReadAllBytes(file)));
    }

    public int Width => (int)image.Width;
    public int Height => (int)image.Height;

    /// <summary>The colour of a pixel, from 0 to 1.</summary>
    public Vector3 this[int x, int y]
    {
        get
        {
            var first = (y * Width + x) * Channels;
            return new Vector3(image.Pixels[first], image.Pixels[first + 1], image.Pixels[first + 2]) / Most;
        }
    }
}
