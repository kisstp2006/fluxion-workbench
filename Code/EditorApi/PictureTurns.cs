// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.Editor.Api;

/// <summary>Which of the views that one renderer draws may go on with its picture. A picture comes to rest only after many frames of the same
/// world, so that two that are drawn in turns would never: one gathers until it is at rest, and the others keep the picture they have.</summary>
public sealed class PictureTurns
{
    /// <summary>So many times another asks for each time that the one whose turn it is does not, before that one is taken for hidden. A frame
    /// may ask more than once.</summary>
    private const int AsksUntilGone = 8;
    /// <summary>How often one that waits shows what has changed in it, as while a thing is dragged in the other.</summary>
    public static readonly TimeSpan ChangesEvery = TimeSpan.FromMilliseconds(100);

    /// <summary>What was last drawn of a view, and when.</summary>
    private readonly Dictionary<object, (int Changes, TimeSpan At)> _drawn = [];
    private object? _turn;
    private int _asksWithout;

    /// <summary>Whether a view may be drawn now.</summary>
    /// <param name="changes">How many times what it shows has changed.</param>
    /// <param name="isWorkedIn">The person looks at it, and the others wait.</param>
    public bool MayDraw(object view, int changes, bool isWorkedIn, TimeSpan now)
    {
        if (_turn is null || _turn == view || isWorkedIn || ++_asksWithout > AsksUntilGone)
        {
            (_turn, _asksWithout) = (view, 0);
            return true;
        }
        // One that has no picture yet gets one at once.
        return !_drawn.TryGetValue(view, out var last) || last.Changes != changes && now - last.At >= ChangesEvery;
    }

    /// <summary>A view was drawn, and its picture may have come to rest.</summary>
    public void Drawn(object view, int changes, bool isAtRest, TimeSpan now)
    {
        _drawn[view] = (changes, now);
        if (isAtRest && _turn == view) _turn = null;
    }

    /// <summary>A view is gone.</summary>
    public void Leave(object view)
    {
        _drawn.Remove(view);
        if (_turn == view) _turn = null;
    }
}
