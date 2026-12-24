// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Core.Graphics;

namespace Fluxion.Workbench.Interface;

/// <summary>The colours of what glows, by how hot it is: a candle at 1 900 K, a bulb at 2 700 K, the day at 6 500 K.</summary>
public static class LightColors
{
    public const double Coldest = 1700, Hottest = 12_000;
    /// <summary>What a temperature is given in, and by how much a channel may be off to still be taken for it.</summary>
    private const double Step = 10;
    private const float Near = 0.006f;

    /// <summary>The colour at so many kelvin, as bright as a colour can be.</summary>
    public static Color OfKelvin(double kelvin)
    {
        // Where the glow lies among all colours (CIE 1931 x and y), after the cubic fit of Kang and others, 2002.
        var t = 1000 / Math.Clamp(kelvin, Coldest, 25_000);
        var x = kelvin <= 4000 ? Cubic(t, -0.2661239, -0.2343589, 0.8776956, 0.179910) : Cubic(t, -3.0258469, 2.1070379, 0.2226347, 0.240390);
        var y = kelvin <= 2222 ? Cubic(x, -1.1063814, -1.34811020, 2.18555832, -0.20219683)
            : kelvin <= 4000 ? Cubic(x, -0.9549476, -1.37418593, 2.09137015, -0.16748867) : Cubic(x, 3.0817580, -5.87338670, 3.75112997, -0.37001483);
        // From there to the red, green and blue of a screen (sRGB).
        var (across, beyond) = (x / y, (1 - x - y) / y);
        var light = Vector3.Max(Vector3.Zero, new((float)(3.2406 * across - 1.5372 - 0.4986 * beyond), (float)(-0.9689 * across + 1.8758 + 0.0415 * beyond), (float)(0.0557 * across - 0.2040 + 1.0570 * beyond)));
        light /= Math.Max(light.X, Math.Max(light.Y, light.Z));
        return Color.FromLinear(light.X, light.Y, light.Z);

        static double Cubic(double at, double third, double second, double first, double nought) => ((third * at + second) * at + first) * at + nought;
    }

    /// <summary>How hot what glows in a colour is; null for a colour that nothing glows in.</summary>
    public static double? KelvinOf(Color color)
    {
        if (color.R <= 0) return null;
        // The hotter, the more blue there is to the red.
        var (cold, hot, wanted) = (Coldest, Hottest, color.B / color.R);
        while (hot - cold > 1)
        {
            var middle = (cold + hot) / 2;
            var glow = OfKelvin(middle);
            if (glow.B / glow.R < wanted) cold = middle;
            else hot = middle;
        }
        var kelvin = Math.Round(cold / Step) * Step;
        var found = OfKelvin(kelvin);
        return Math.Abs(found.R - color.R) < Near && Math.Abs(found.G - color.G) < Near && Math.Abs(found.B - color.B) < Near ? kelvin : null;
    }
}
