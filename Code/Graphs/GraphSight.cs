// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using System.Text.Json;

namespace Fluxion.Workbench.Graphs;

/// <summary>What of a graph is in sight, and how. It is the user's own and stands in no graph.</summary>
public sealed class GraphSight
{
    /// <summary>How near the sheet can be looked at. From a third to its own size these are twelfths, so that its letters, which are 12 high, are of
    /// whole pixels.</summary>
    private static readonly float[] Stops = [0.10f, 0.15f, 0.25f, 4 / 12f, 5 / 12f, 6 / 12f, 7 / 12f, 8 / 12f, 9 / 12f, 10 / 12f, 11 / 12f, 1, 14 / 12f, 16 / 12f, 1.5f, 1.75f, 2, 2.5f];
    private const int MostRecent = 8;

    private const float Alike = 0.001f;
    /// <summary>From here on the words on a sheet are read, and a stop has them in whole pixels.</summary>
    private const float ReadFrom = 5 / 12f;

    /// <summary>The place of the sheet in the upper left of its part of the window.</summary>
    public Vector2 At { get; set; }
    public float Zoom { get; private set; } = 1;
    public bool HasMap { get; set; } = true;
    /// <summary>It was shown before; else all of the graph is brought in sight.</summary>
    public bool IsKnown { get; set; }
    /// <summary>The nodes that show their seldom inputs.</summary>
    public HashSet<string> Opened { get; } = [];
    /// <summary>The sockets whose last value stays in sight while the graph runs.</summary>
    public HashSet<GraphEnd> Kept { get; } = [];
    /// <summary>What was put on a sheet last, by the ids of the offers, the newest first.</summary>
    public List<string> Recent { get; } = [];

    /// <summary>The next stop nearer or farther, with one place of the window kept over what it is over.</summary>
    /// <param name="about">In units of the window, from the sheet's upper left.</param>
    public bool Step(int by, Vector2 about)
    {
        // What was framed may stand between two of them.
        var from = by > 0 ? Array.FindLastIndex(Stops, stop => stop <= Zoom + Alike) : Array.FindIndex(Stops, stop => stop >= Zoom - Alike);
        return ZoomTo(Stops[Math.Clamp(from + by, 0, Stops.Length - 1)], about);
    }

    private bool ZoomTo(float zoom, Vector2 about)
    {
        if (zoom == Zoom) return false;
        (At, Zoom) = (At + about / Zoom - about / zoom, zoom);
        return true;
    }

    /// <summary>Brings a part of the sheet in sight, as near as it can be seen whole, but no nearer than its own size.</summary>
    /// <param name="size">The window's part, in its units.</param>
    public void Frame(Vector2 least, Vector2 most, Vector2 size)
    {
        const float Beside = 28;
        var room = Vector2.Max(size - new Vector2(2 * Beside), Vector2.One);
        var wanted = Vector2.Max(most - least, Vector2.One);
        var fits = MathF.Min(1, MathF.Min(room.X / wanted.X, room.Y / wanted.Y));
        Zoom = fits < ReadFrom ? MathF.Max(fits, Stops[0]) : Stops.Last(stop => stop <= fits + Alike);
        At = (least + most) / 2 - size / 2 / Zoom;
    }

    internal void Took(string offer)
    {
        Recent.Remove(offer);
        Recent.Insert(0, offer);
        if (Recent.Count > MostRecent) Recent.RemoveAt(MostRecent);
    }

    // ---- As a text, to be kept

    private sealed record Written(float X, float Y, float Zoom, bool Map, string[] Opened, string[] Recent, GraphEnd[]? Kept);

    public override string ToString() => JsonSerializer.Serialize(new Written(At.X, At.Y, Zoom, HasMap, [.. Opened], [.. Recent], Kept.Count > 0 ? [.. Kept] : null));

    /// <summary>One that was kept; a new one where the text is none.</summary>
    public static GraphSight Of(string? text)
    {
        var sight = new GraphSight();
        if (text is null) return sight;
        Written? kept;
        try { kept = JsonSerializer.Deserialize<Written>(text); }
        catch (JsonException) { return sight; }
        if (kept is not { Zoom: > 0 }) return sight;
        (sight.At, sight.Zoom, sight.HasMap, sight.IsKnown) = (new(kept.X, kept.Y), Math.Clamp(kept.Zoom, Stops[0], Stops[^1]), kept.Map, true);
        sight.Opened.UnionWith(kept.Opened ?? []);
        sight.Recent.AddRange(kept.Recent ?? []);
        sight.Kept.UnionWith(kept.Kept ?? []);
        return sight;
    }
}
