// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Plugins.Kernel;
using Fluxion.RendererCore.UI;
using Fluxion.Workbench.Interface;

namespace Fluxion.Workbench.Curves;

/// <summary>On a class that is an <see cref="ILane"/>: what is seen on the tracks of a kind in a line of time. Any plugin can bring one for a kind of its own, or add to what another shows, as how loud a
/// sound is. The row's title and icon are those of the kind, where it is not known to the line of time itself.
/// <code>[Lane("waves", Kinds = "sound")] public sealed class WaveLane(Waves waves) : ILane { … }</code></summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class LaneAttribute(string id) : RowAttribute(id)
{
    /// <summary>The kinds of tracks as files name them, with a space between each.</summary>
    public string Kinds { get; set; } = "";
}

/// <summary>A stretch of a track in which something is played.</summary>
/// <param name="Kind">That of its track.</param>
/// <param name="From">Seconds on the line of time.</param>
/// <param name="To">Where it ends there; not a number where only what it plays says how long it is, and nobody knew that.</param>
public sealed record LaneBlock(string Kind, double From, double To)
{
    /// <summary>The file it plays, <c>uid://…</c>; empty for none.</summary>
    public string Asset { get; init; } = "";
    /// <summary>What of the file is played, as a clip of a library.</summary>
    public string Name { get; init; } = "";
    /// <summary>How far into what it plays it begins, in seconds of that.</summary>
    public double Start { get; init; }
    public double Speed { get; init; } = 1;
    /// <summary>What it plays begins anew at its end.</summary>
    public bool Loops { get; init; }
    /// <summary>The thing of the scene in front that it is played on or at; null where it is of none, or that is not there.</summary>
    public Guid? Thing { get; init; }
    public bool IsPicked { get; init; }
    /// <summary>All that its file says of it, for what a kind has beside this.</summary>
    public Func<string>? Json { get; init; }
}

/// <summary>Where a block is drawn.</summary>
/// <param name="Box">The whole block in its part of the window, however much of it is out of sight.</param>
/// <param name="Seen">What of that is in sight.</param>
/// <param name="Time">Which time is where: <c>Time.At(x)</c>.</param>
public readonly record struct LanePart(OwnPass Pass, LaneBlock Block, Box Box, Box Seen, AxisSight Time, TimeLook Look)
{
    /// <summary>How far into what the block plays a place across the window is, in seconds of that; it goes on over the end where the block is longer.</summary>
    public double PlayedAt(float across) => Block.Start + (Time.At(across) - Block.From) * Block.Speed;
}

/// <summary>What is seen on the blocks of a kind of tracks. The line of time draws the block itself, with its edges and its words. It is asked in each frame in which that is drawn, so whatever takes longer is
/// made ready beside the window, which is told by <see cref="Shell.Redraw"/> once it is there.</summary>
public interface ILane
{
    /// <summary>How long what a block plays lasts from its very beginning to its end, at its own speed, in seconds; null where that is not known, or not yet.</summary>
    double? SecondsOf(LaneBlock block) => null;

    /// <summary>What stands on a block; empty for nothing, and null for what the line of time puts there by itself.</summary>
    string? WordsOf(LaneBlock block) => null;

    /// <summary>An icon that stands before the words of a block; null for none.</summary>
    string? IconOf(LaneBlock block) => null;

    /// <summary>Draws on a block, over its ground and under its words.</summary>
    void Draw(in LanePart part) { }
}
