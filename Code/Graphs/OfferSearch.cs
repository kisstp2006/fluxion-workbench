// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.CompilerServices;

namespace Fluxion.Workbench.Graphs;

/// <summary>An offer that was found.</summary>
/// <param name="IsCalledSo">Its name has what was typed, or its group: not its help alone.</param>
public readonly record struct FoundOffer(GraphOffer Offer, bool IsCalledSo);

/// <summary>
/// Finds offers by what is typed: words in any order, whatever their capitals and accents. The beginning of a word goes before the inside of one, each in a title before what an offer is also
/// called; its group comes after both, and its help last. Letters far apart count only where they begin words, as "tta" does those of "Turn to angles", and only where nothing else is found.
/// </summary>
/// <remarks>All that offers are found by lies in one text, made once, so that a key that is typed goes through thousands in a small part of a frame: at the first key too, so that what goes
/// through the letters is not left to be compiled better later.</remarks>
public sealed class OfferSearch
{
    /// <summary>How well what was typed fits. What is better goes before all that is worse, whatever else is said for that.</summary>
    private enum Fit { None, NameLetters, TitleLetters, InHelp, InGroup, WithinName, WithinTitle, StartsName, WordOfName, StartsTitle, WordOfTitle, BeginsTitle, IsTitle }

    private const int FitWorth = 200, Everyday = 40, Newest = 16, ForOthers = -60, Lacking = -10_000;
    /// <summary>One letter is inside of nearly everything, two are in the help of nearly everything, and one is no beginnings of words.</summary>
    private const int LeastInside = 2, LeastInHelp = 3, LeastLetters = 2;
    /// <summary>Stands behind each name, and is in nothing that is typed.</summary>
    private const char End = '\n';

    /// <summary>Where the texts of an offer begin, one behind the other, and where the last ends.</summary>
    private readonly record struct Texts(int Title, int OtherTitle, int Names, int Group, int Help, int End, int Worth);

    /// <summary>All texts as they are written, and as they are compared.</summary>
    private readonly char[] _written, _plain;
    private readonly Texts[] _texts;

    public OfferSearch(IReadOnlyList<GraphOffer> offers)
    {
        ArgumentNullException.ThrowIfNull(offers);
        Offers = offers;
        _texts = new Texts[offers.Count];
        var length = 0;
        foreach (var offer in offers)
        {
            length += LengthOf(offer.Title) + LengthOf(offer.OtherTitle) + LengthOf(offer.Group) + LengthOf(offer.OtherGroup) + LengthOf(offer.Help);
            foreach (var name in offer.OtherNames) length += LengthOf(name);
        }
        (_written, _plain) = (new char[length], new char[length]);
        var at = 0;
        for (var index = 0; index < _texts.Length; index++)
        {
            var offer = offers[index];
            var (title, otherTitle, names) = (at, Put(offer.Title), Put(offer.OtherTitle));
            foreach (var name in offer.OtherNames) Put(name);
            var group = at;
            Put(offer.Group);
            _texts[index] = new(title, otherTitle, names, group, Put(offer.OtherGroup), Put(offer.Help), (offer.IsEveryday ? Everyday : 0) + (offer.IsForOthers ? ForOthers : 0) + (offer.Lacks is null ? 0 : Lacking));
        }
        PlainLetters.Write(_written, _plain);

        static int LengthOf(string? text) => (text?.Length ?? 0) + 1;
        int Put(string? text)
        {
            text.AsSpan().CopyTo(_written.AsSpan(at));
            at += LengthOf(text);
            _written[at - 1] = End;
            return at;
        }
    }

    public IReadOnlyList<GraphOffer> Offers { get; }

    /// <summary>The best first; those that fit alike in the order they were offered.</summary>
    /// <param name="recent">The ids of those that were taken last, the last one first.</param>
    public IReadOnlyList<FoundOffer> Find(string typed, IReadOnlyList<string>? recent = null)
    {
        var whole = PlainLetters.Of(typed.Trim());
        var words = whole.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0) return [];
        // The worst of its words tells how well an offer fits.
        var fits = new Fit[_texts.Length];
        Array.Fill(fits, Fit.IsTitle);
        foreach (var word in words) FitWord(word, fits);
        for (var index = 0; index < fits.Length; index++)
        {
            if (fits[index] < Fit.StartsTitle) continue;
            var texts = _texts[index];
            foreach (var title in (ReadOnlySpan<int>)[texts.Title, texts.OtherTitle])
            {
                if (fits[index] == Fit.IsTitle || !_plain.AsSpan(title, texts.Names - title).StartsWith(whole)) continue;
                fits[index] = _plain[title + whole.Length] == End ? Fit.IsTitle : Fit.BeginsTitle;
            }
        }
        if (!fits.AsSpan().ContainsAnyExcept(Fit.None) && string.Concat(words) is { Length: >= LeastLetters } letters) FitLetters(letters, fits);
        return Ranked(fits, recent);
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private void FitWord(string word, Fit[] fits)
    {
        var best = new Fit[fits.Length];
        var offer = 0;
        for (var (at, next) = (0, 0); (next = _plain.AsSpan(at).IndexOf(word)) >= 0;)
        {
            at += next;
            while (_texts[offer].End <= at) offer++;
            var texts = _texts[offer];
            // It fits no better than by the words before this one.
            if (best[offer] >= fits[offer])
            {
                at = texts.End;
                continue;
            }
            var starts = PlainLetters.StartsWord(_written, at);
            var inside = word.Length >= LeastInside;
            var isWord = starts && (!char.IsLetterOrDigit(_plain[at + word.Length]) || PlainLetters.StartsWord(_written, at + word.Length));
            // In a group and in what is said of an offer the inside of a word tells nothing at all.
            var (fit, most, end) =
                at < texts.Names ? (isWord ? Fit.WordOfTitle : starts ? Fit.StartsTitle : inside ? Fit.WithinTitle : Fit.None, Fit.WordOfTitle, texts.Names)
                : at < texts.Group ? (isWord ? Fit.WordOfName : starts ? Fit.StartsName : inside ? Fit.WithinName : Fit.None, Fit.WordOfName, texts.Group)
                : at < texts.Help ? (starts ? Fit.InGroup : Fit.None, Fit.InGroup, texts.Help)
                : (starts && word.Length >= LeastInHelp ? Fit.InHelp : Fit.None, word.Length >= LeastInHelp ? Fit.InHelp : Fit.None, texts.End);
            if (fit > best[offer]) best[offer] = fit;
            // On to where something better can be.
            at = best[offer] >= most ? end : at + 1;
        }
        for (var index = 0; index < fits.Length; index++)
            if (best[index] < fits[index]) fits[index] = best[index];
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private FoundOffer[] Ranked(Fit[] fits, IReadOnlyList<string>? recent)
    {
        var places = new Dictionary<string, int>();
        for (var place = 0; place < Math.Min(recent?.Count ?? 0, Newest); place++) places.TryAdd(recent![place], Newest - place);
        // A score and a place in one number are the quickest to put in order.
        const int PlaceBits = 32;
        var (found, count) = (new long[fits.Length], 0);
        for (var index = 0; index < fits.Length; index++)
        {
            if (fits[index] == Fit.None) continue;
            var score = (int)fits[index] * FitWorth + _texts[index].Worth + (places.Count > 0 ? places.GetValueOrDefault(Offers[index].Id) : 0);
            found[count++] = (long)-score << PlaceBits | (uint)index;
        }
        Array.Sort(found, 0, count);
        var ranked = new FoundOffer[count];
        for (var index = 0; index < count; index++)
        {
            var offer = (int)(uint)found[index];
            ranked[index] = new(Offers[offer], fits[offer] != Fit.InHelp);
        }
        return ranked;
    }

    /// <summary>Finds the names whose words begin with the typed letters, one or several of each word, in their order.</summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private void FitLetters(string typed, Fit[] fits)
    {
        var offer = 0;
        for (var (at, next) = (0, 0); (next = _plain.AsSpan(at).IndexOf(typed[0])) >= 0;)
        {
            at += next;
            while (_texts[offer].End <= at) offer++;
            var texts = _texts[offer];
            if (at >= texts.Group) at = texts.End;
            else if (!BeginWords(typed, at)) at++;
            else (fits[offer], at) = (at < texts.Names ? Fit.TitleLetters : Fit.NameLetters, texts.End);
        }
    }

    /// <summary>Whether the words of a name that begin there and behind that begin with those letters.</summary>
    private bool BeginWords(string typed, int at)
    {
        if (!PlainLetters.StartsWord(_written, at)) return false;
        foreach (var letter in typed.AsSpan(1))
        {
            // The next letter of the same word, or else the first of one behind it.
            if (_plain[++at] == letter) continue;
            while (_plain[at] != letter || !PlainLetters.StartsWord(_written, at))
                if (_plain[at++] == End) return false;
        }
        return true;
    }
}
