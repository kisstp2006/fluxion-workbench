// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Platform;

namespace Fluxion.Workbench.Interface;

/// <summary>Where the keys lead in a list or in tiles, the same in every panel.</summary>
public static class ListWalk
{
    /// <summary>The place a key goes to; null for a key that goes nowhere here.</summary>
    /// <param name="at">Where the way begins; below zero where nothing is picked, so that the first is.</param>
    /// <param name="across">How many tiles stand beside each other; one in a list, where left and right mean nothing.</param>
    /// <param name="first">The first place that can be gone to.</param>
    public static int? To(Key key, int at, int count, int across = 1, int first = 0)
    {
        var last = count - 1;
        if (last < first) return null;
        int? to = key switch
        {
            Key.Home => first,
            Key.End => last,
            Key.Up => at - across,
            Key.Down => at + across,
            Key.Left when across > 1 => at - 1,
            Key.Right when across > 1 => at + 1,
            _ => null,
        };
        if (to is not { } next) return null;
        if (at < first) return key == Key.End ? last : first;
        // Up from the first line stays, and down from the line before a short last one goes to its end.
        if (key == Key.Up && next < first) return at;
        if (key == Key.Down && next > last) return (at - first) / across == (last - first) / across ? at : last;
        return Math.Clamp(next, first, last);
    }
}
