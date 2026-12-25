// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.Workbench.Interface;

/// <summary>Leads to what begins with the letters that are typed, the same in every list: a few of them quickly after each other look for a longer
/// beginning, and the same one again goes to the next with it. Each list keeps one.</summary>
/// <param name="time">Null for the computer's clock.</param>
public sealed class LetterWalk(TimeProvider? time = null)
{
    /// <summary>What is typed after this long begins anew.</summary>
    public static readonly TimeSpan Forgets = TimeSpan.FromSeconds(1);

    private readonly TimeProvider _time = time ?? TimeProvider.System;
    private string _typed = "";
    private long _typedAt;

    /// <summary>The place that a letter leads to; null where nothing begins so.</summary>
    /// <param name="at">Where the way begins; below <paramref name="first"/> where nothing is picked.</param>
    /// <param name="first">The first place that can be gone to.</param>
    public int? To(string letter, int at, int count, Func<int, string> nameOf, int first = 0)
    {
        var goesOn = _typed.Length > 0 && _time.GetElapsedTime(_typedAt) < Forgets;
        // No name begins with a space, but one may have some within.
        if (!goesOn && string.IsNullOrWhiteSpace(letter)) return null;
        (_typed, _typedAt) = (goesOn ? _typed + letter : letter, _time.GetTimestamp());
        var places = count - first;
        if (places <= 0) return null;
        var isSameAgain = _typed.Replace(letter, "", StringComparison.CurrentCultureIgnoreCase).Length == 0;
        // A longer beginning may fit what is picked already.
        var (sought, from) = isSameAgain ? (letter, Math.Max(at, first - 1) + 1) : (_typed, Math.Max(at, first));
        for (var step = 0; step < places; step++)
        {
            var place = first + (from - first + step) % places;
            if (nameOf(place).StartsWith(sought, StringComparison.CurrentCultureIgnoreCase)) return place;
        }
        return null;
    }
}
