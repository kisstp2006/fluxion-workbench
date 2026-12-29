// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.Workbench;

/// <summary>Something that can be found and done by typing a part of its name.</summary>
/// <param name="Detail">What tells it from others of its name, as a file's folder.</param>
public sealed record QuickItem(string Title, Action Run, string? Detail = null, string? Icon = null, string? Keys = null);

/// <summary>How well a name fits what was typed: its letters in their order, better at the start of words and side by side.</summary>
public static class QuickMatch
{
    private const int LetterWorth = 1, SideBySide = 4, WordStart = 8, NameStart = 6, WholeWord = 20;
    /// <summary>What is typed stands in the name, or begins its words, as "sa" does "Save as". Other letters may be anywhere, which helps
    /// only where nothing fits better.</summary>
    private const int Meant = 20_000, LeastMeant = Meant / 2;

    /// <summary>The names that fit, the best first. Those with the letters strewn about are left out where others fit better.</summary>
    public static IEnumerable<T> Best<T>(IEnumerable<T> all, string typed, Func<T, string> nameOf)
    {
        var plain = PlainLetters.Of(typed);
        return WithoutStrewn(all.Select(each => (Item: each, Score: Score(plain, nameOf(each)))).Where(static each => each.Score > 0).OrderByDescending(static each => each.Score), static each => each.Score).Select(static each => each.Item);
    }

    /// <summary>Of what was found, the best first, those that fit as well as the best does.</summary>
    /// <param name="scoreOf">A <see cref="Score"/>, to which something may have been added.</param>
    public static IEnumerable<T> WithoutStrewn<T>(IEnumerable<T> found, Func<T, int> scoreOf)
    {
        var hasMeant = false;
        foreach (var each in found)
        {
            var isMeant = scoreOf(each) >= LeastMeant;
            hasMeant |= isMeant;
            if (hasMeant && !isMeant) yield break;
            yield return each;
        }
    }

    /// <summary>The higher the better; 0 where it does not fit. Nothing typed fits all alike. Capitals and accents make no difference.</summary>
    public static int Score(string typed, string name)
    {
        typed = PlainLetters.Of(typed);
        if (typed.Length == 0) return 1;
        // Words can be typed in any order.
        if (WordsIn(typed, name) is { } words) return Meant + WholeWord + words.Sum(word => LetterWorth * word.Length + (PlainLetters.StartsWord(name, word.At) ? WordStart : 0) + (word.At == 0 ? NameStart : 0));
        var (score, at, before, isMeant) = (0, 0, -2, true);
        foreach (var letter in typed)
        {
            if (letter == ' ') continue;
            var found = BestAt(name, letter, at, before);
            if (found < 0) return 0;
            var startsWord = PlainLetters.StartsWord(name, found);
            isMeant &= found == before + 1 || startsWord;
            score += LetterWorth + (found == before + 1 ? SideBySide : 0) + (startsWord ? WordStart : 0) + (found == 0 ? NameStart : 0);
            (before, at) = (found, found + 1);
        }
        var isThere = PlainLetters.PlaceOf(name, typed) >= 0;
        return isMeant || isThere ? score + Meant + (isThere ? WholeWord : 0) : score;
    }

    /// <summary>Where each of several typed words stands in the name; null where one does not, and for one word.</summary>
    private static (int At, int Length)[]? WordsIn(string typed, string name)
    {
        if (!typed.Contains(' ') || PlainLetters.PlaceOf(name, typed) >= 0) return null;
        var places = PlacesOf(typed, name);
        return places.All(static place => place.At >= 0) ? places : null;
    }

    private static (int At, int Length)[] PlacesOf(string typed, string name) =>
        [.. typed.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(word => (PlainLetters.PlaceOf(name, word), word.Length))];

    /// <summary>Which letters of a name are those that were typed, in their order; none where it does not fit.</summary>
    /// <param name="onlyMeant">The name may have been found by something else than itself: only words that stand in it and letters that begin its words are marked.</param>
    public static IReadOnlyList<int> Places(string typed, string name, bool onlyMeant = false)
    {
        typed = PlainLetters.Of(typed);
        if (PlainLetters.PlaceOf(name, typed) is >= 0 and var whole) return [.. Enumerable.Range(whole, typed.Length)];
        if (WordsIn(typed, name) is { } words) return Marked(words);
        if (onlyMeant && PlacesOf(typed, name).Where(static place => place.At >= 0).ToArray() is { Length: > 0 } some) return Marked(some);
        var places = new List<int>(typed.Length);
        var (at, before) = (0, -2);
        foreach (var letter in typed)
        {
            if (letter == ' ') continue;
            var found = BestAt(name, letter, at, before);
            if (found < 0 || onlyMeant && found != before + 1 && !PlainLetters.StartsWord(name, found)) return [];
            places.Add(found);
            (before, at) = (found, found + 1);
        }
        return places;

        static int[] Marked((int At, int Length)[] words) => [.. words.SelectMany(static word => Enumerable.Range(word.At, word.Length)).Distinct().Order()];
    }

    /// <summary>The next letter there is, but rather one that begins a word than one in the midst of another.</summary>
    private static int BestAt(string name, char letter, int from, int before)
    {
        var first = -1;
        for (var index = from; index < name.Length; index++)
        {
            if (PlainLetters.Of(name[index]) != letter) continue;
            if (index == before + 1 || PlainLetters.StartsWord(name, index)) return index;
            if (first < 0) first = index;
        }
        return first;
    }
}
