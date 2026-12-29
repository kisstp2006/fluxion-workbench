// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.Editor.Api;

/// <summary>How much two names look like each other, to offer a person what they may have meant.</summary>
public static class AlikeNames
{
    /// <summary>One for the same name, in small letters or large, and nothing for one that shares no letter in its place.</summary>
    public static double Of(string one, string other)
    {
        ArgumentNullException.ThrowIfNull(one);
        ArgumentNullException.ThrowIfNull(other);
        var longest = Math.Max(one.Length, other.Length);
        return longest == 0 ? 0 : 1 - (double)StepsBetween(one.ToLowerInvariant(), other.ToLowerInvariant()) / longest;
    }

    /// <summary>How many letters have to be put in, taken out or changed to make one word of the other.</summary>
    private static int StepsBetween(string one, string other)
    {
        var before = Enumerable.Range(0, other.Length + 1).ToArray();
        for (var row = 1; row <= one.Length; row++)
        {
            var now = new int[other.Length + 1];
            now[0] = row;
            for (var column = 1; column <= other.Length; column++)
                now[column] = Math.Min(Math.Min(now[column - 1], before[column]) + 1, before[column - 1] + (one[row - 1] == other[column - 1] ? 0 : 1));
            before = now;
        }
        return before[^1];
    }
}
