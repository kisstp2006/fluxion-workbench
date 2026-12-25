// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.Workbench;

/// <summary>Something that can be found and done by typing a part of its name.</summary>
/// <param name="Detail">What tells it from others of its name, as a file's folder.</param>
public sealed record QuickItem(string Title, Action Run, string? Detail = null, string? Icon = null, string? Keys = null);

/// <summary>How well a name fits what was typed: its letters in their order, better at the start of words and side by side.</summary>
public static class QuickMatch
{
    private const int LetterWorth = 1, SideBySide = 4, WordStart = 8, NameStart = 6, WholeWord = 20;

    /// <summary>The higher the better; 0 where it does not fit. Nothing typed fits all alike.</summary>
    public static int Score(string typed, string name)
    {
        if (typed.Length == 0) return 1;
        var (score, at, before) = (0, 0, -2);
        foreach (var letter in typed)
        {
            if (letter == ' ') continue;
            var found = BestAt(name, letter, at, before);
            if (found < 0) return 0;
            score += LetterWorth + (found == before + 1 ? SideBySide : 0) + (StartsWord(name, found) ? WordStart : 0) + (found == 0 ? NameStart : 0);
            (before, at) = (found, found + 1);
        }
        if (name.Contains(typed, StringComparison.CurrentCultureIgnoreCase)) score += WholeWord;
        return score;
    }

    /// <summary>Which letters of a name are those that were typed, in their order; none where it does not fit.</summary>
    public static IReadOnlyList<int> Places(string typed, string name)
    {
        if (name.IndexOf(typed, StringComparison.CurrentCultureIgnoreCase) is >= 0 and var whole) return [.. Enumerable.Range(whole, typed.Length)];
        var places = new List<int>(typed.Length);
        var (at, before) = (0, -2);
        foreach (var letter in typed)
        {
            if (letter == ' ') continue;
            var found = BestAt(name, letter, at, before);
            if (found < 0) return [];
            places.Add(found);
            (before, at) = (found, found + 1);
        }
        return places;
    }

    /// <summary>The next letter there is, but rather one that begins a word than one in the midst of another.</summary>
    private static int BestAt(string name, char letter, int from, int before)
    {
        var first = -1;
        for (var index = from; index < name.Length; index++)
        {
            if (char.ToUpperInvariant(name[index]) != char.ToUpperInvariant(letter)) continue;
            if (index == before + 1 || StartsWord(name, index)) return index;
            if (first < 0) first = index;
        }
        return first;
    }

    private static bool StartsWord(string name, int index) => index == 0 || !char.IsLetterOrDigit(name[index - 1]) || char.IsUpper(name[index]) && char.IsLower(name[index - 1]);
}
