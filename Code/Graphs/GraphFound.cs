// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.Workbench.Graphs;

/// <summary>A row of the search: something to take, or the name of the group that those after it are of. With neither, what comes after it must be turned on first.</summary>
internal readonly record struct FoundRow(GraphOffer? Offer, string? Group);

/// <summary>What the search shows for what was typed, the best first.</summary>
internal sealed class GraphFound
{
    public required IReadOnlyList<FoundRow> Rows { get; init; }
    /// <summary>How many offers are among the rows.</summary>
    public required int Count { get; init; }
    /// <summary>How many there are with those that fit less well, or are not for every day: more than <see cref="Count"/> where some are not shown.</summary>
    public required int All { get; init; }
    /// <summary>The first row that can be taken; -1 where none can.</summary>
    public int FirstOffer { get; private init; }

    public static GraphFound Of(string typed, IReadOnlyList<GraphOffer> offers, IReadOnlyList<GraphOffer> meant, IReadOnlyList<string> recent, bool showsAll = false) =>
        Of(typed, new OfferSearch(offers), meant, recent, showsAll);

    /// <param name="typed">Nothing: those taken last, and the everyday ones by their groups.</param>
    /// <param name="meant">What the typed words themselves stand for, as a number: they come first.</param>
    /// <param name="showsAll">Nothing is left out.</param>
    public static GraphFound Of(string typed, OfferSearch search, IReadOnlyList<GraphOffer> meant, IReadOnlyList<string> recent, bool showsAll = false)
    {
        var offers = search.Offers;
        var all = offers.Count;
        typed = typed.Trim();
        var rows = new List<FoundRow>();
        if (typed.Length == 0)
        {
            // What is not there yet is found by its name alone.
            offers = [.. offers.Where(static offer => offer.Lacks is null)];
            all = offers.Count;
            var last = recent.Select(id => offers.FirstOrDefault(offer => offer.Id == id)).OfType<GraphOffer>().ToArray();
            rows.AddRange(last.Select(static offer => new FoundRow(offer, null)));
            // Without a word only the everyday ones are shown; where few fit, all of them.
            const int Few = 12;
            var shown = showsAll || offers.Count <= Few || !offers.Any(static offer => offer.IsEveryday) ? offers : offers.Where(static offer => offer.IsEveryday);
            foreach (var group in shown.Except(last).GroupBy(static offer => offer.Group))
            {
                if (group.Key is { } name) rows.Add(new(null, name));
                rows.AddRange(group.Select(static offer => new FoundRow(offer, null)));
            }
        }
        else
        {
            rows.AddRange(meant.Select(static offer => new FoundRow(offer, null)));
            var fitting = search.Find(typed, recent);
            all = meant.Count + fitting.Count;
            // Where some are called so, those that only their help speaks of wait until they are asked for.
            showsAll |= !fitting.Any(static each => each.IsCalledSo);
            var isThere = true;
            foreach (var (offer, isCalledSo) in fitting)
            {
                if (!showsAll && !isCalledSo) continue;
                if (isThere && offer.Lacks is not null) rows.Add(new(null, null));
                isThere = offer.Lacks is null;
                rows.Add(new(offer, null));
            }
        }
        return new() { Rows = rows, Count = rows.Count(static row => row.Offer is not null), All = all, FirstOffer = rows.FindIndex(static row => row.Offer is not null) };
    }
}
