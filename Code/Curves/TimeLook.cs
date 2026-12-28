// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Workbench.Interface;

namespace Fluxion.Workbench.Curves;

/// <summary>A theme's colours for a line of time and for curves. What is played on a track has the colour of the track's kind, which is a row of the theme's file, so that a kind that a plugin brings
/// can have its own.</summary>
public sealed class TimeLook(Shades shades)
{
    /// <summary>What a colour of the theme is named by, with a kind behind it.</summary>
    public const string Kinds = "timeline.";
    /// <summary>How large the mark of a key is from corner to corner, in units.</summary>
    public const float Key = 12;
    /// <summary>How wide the line between two keys is.</summary>
    public const float Link = 2;
    private const string Other = Kinds + "other";

    private readonly Dictionary<string, Color> _kinds = [];

    /// <summary>What it is made of. Another theme or another room between rows has other ones.</summary>
    public Shades Shades => shades;
    /// <summary>What keys and blocks lie on.</summary>
    public Color Ground { get; } = shades.Theme["timeline.ground"];
    /// <summary>The line under a row.</summary>
    public Color Line { get; } = shades.Theme["timeline.line"];
    /// <summary>The upright line at a second.</summary>
    public Color Second { get; } = shades.Theme["timeline.second"];
    /// <summary>What joins two keys.</summary>
    public Color Joins { get; } = shades.Theme["timeline.link"];
    public Color Usual => shades.Text;
    public Color Picked => shades.Accent;
    /// <summary>The time that is shown.</summary>
    public Color Now => shades.Accent;
    /// <summary>The words on a block.</summary>
    public Color OnBlock { get; } = shades.Theme["timeline.block.text"];
    /// <summary>How loud a sound is, on its block.</summary>
    public Color Wave { get; } = shades.Theme["timeline.wave"];

    /// <summary>The colour of what a kind of track plays, as "clip".</summary>
    /// <param name="isNext">A little lighter, for every second one of those that touch.</param>
    public Color OfKind(string kind, bool isNext = false)
    {
        const float Lighter = 0.12f;
        if (!_kinds.TryGetValue(kind, out var color)) _kinds[kind] = color = shades.Theme.Of(Kinds + kind, shades.Theme[Other]);
        return isNext ? Color.Mix(color, Color.White, Lighter) : color;
    }
}
