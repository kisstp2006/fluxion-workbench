// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.Workbench.Look;

/// <summary>A colour as the eye orders it: how light it is, how strong, and its hue in degrees.</summary>
public readonly record struct OkLab(float Lightness, float Chroma, float Hue)
{
    private const float DegreesToRadians = MathF.PI / 180;

    /// <summary>Björn Ottosson's OKLab, from linear light to cone responses, their cube roots, and from those.</summary>
    public static OkLab Of(Color color)
    {
        var light = color.LinearRgb;
        var longCone = MathF.Cbrt(0.4122214708f * light.X + 0.5363325363f * light.Y + 0.0514459929f * light.Z);
        var mediumCone = MathF.Cbrt(0.2119034982f * light.X + 0.6806995451f * light.Y + 0.1073969566f * light.Z);
        var shortCone = MathF.Cbrt(0.0883024619f * light.X + 0.2817188376f * light.Y + 0.6299787005f * light.Z);
        var greenRed = 1.9779984951f * longCone - 2.4285922050f * mediumCone + 0.4505937099f * shortCone;
        var blueYellow = 0.0259040371f * longCone + 0.7827717662f * mediumCone - 0.8086757660f * shortCone;
        return new(0.2104542553f * longCone + 0.7936177850f * mediumCone - 0.0040720468f * shortCone,
            MathF.Sqrt(greenRed * greenRed + blueYellow * blueYellow), MathF.Atan2(blueYellow, greenRed) / DegreesToRadians);
    }

    public Color ToColor() => Color.Oklch(Lightness, Chroma, Hue);

    /// <summary>How different two colours look; under 0.1 they are easily mixed up.</summary>
    public static float Distance(Color one, Color other)
    {
        var (a, b) = (Of(one), Of(other));
        var (lightness, turned) = (a.Lightness - b.Lightness, (a.Hue - b.Hue) * DegreesToRadians);
        return MathF.Sqrt(lightness * lightness + a.Chroma * a.Chroma + b.Chroma * b.Chroma - 2 * a.Chroma * b.Chroma * MathF.Cos(turned));
    }

    /// <summary>How well one colour is read on another, from 1 to 21, as WCAG counts it: words want 4.5, marks 3.</summary>
    public static float Contrast(Color one, Color other)
    {
        const float Glare = 0.05f;
        var (a, b) = (Color.Luminance(one.LinearRgb) + Glare, Color.Luminance(other.LinearRgb) + Glare);
        return MathF.Max(a, b) / MathF.Min(a, b);
    }
}
