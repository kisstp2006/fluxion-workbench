// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.Workbench.Graphs;

/// <summary>A row of the search: something to take, or the name of the group that those after it are of.</summary>
internal readonly record struct FoundRow(GraphOffer? Offer, string? Group);

/// <summary>What the search shows for what was typed, the best first.</summary>
internal sealed class GraphFound
{
    private const int Exact = 1000, BeginsSo = 200, ByOtherName = -30, Newest = 8;

    public required IReadOnlyList<FoundRow> Rows { get; init; }
    /// <summary>How many offers are among the rows.</summary>
    public required int Count { get; init; }
    /// <summary>The first row that can be taken; -1 where none can.</summary>
    public int FirstOffer { get; private init; }

    /// <param name="typed">Nothing: those taken last, and the everyday ones by their groups.</param>
    /// <param name="meant">What the typed words themselves stand for, as a number: they come first.</param>
    public static GraphFound Of(string typed, IReadOnlyList<GraphOffer> offers, IReadOnlyList<GraphOffer> meant, IReadOnlyList<string> recent)
    {
        typed = typed.Trim();
        var rows = new List<FoundRow>();
        if (typed.Length == 0)
        {
            var last = recent.Select(id => offers.FirstOrDefault(offer => offer.Id == id)).OfType<GraphOffer>().ToArray();
            rows.AddRange(last.Select(static offer => new FoundRow(offer, null)));
            // Without a word only the everyday ones are shown; where few fit, all of them.
            const int Few = 12;
            var shown = offers.Count <= Few || !offers.Any(static offer => offer.IsEveryday) ? offers : offers.Where(static offer => offer.IsEveryday);
            foreach (var group in shown.Except(last).GroupBy(static offer => offer.Group))
            {
                if (group.Key is { } name) rows.Add(new(null, name));
                rows.AddRange(group.Select(static offer => new FoundRow(offer, null)));
            }
        }
        else
        {
            rows.AddRange(meant.Select(static offer => new FoundRow(offer, null)));
            var fitting = offers.Select((offer, index) => (Offer: offer, Score: ScoreOf(typed, offer, recent), Order: index)).Where(static each => each.Score > 0)
                .OrderByDescending(static each => each.Score).ThenBy(static each => each.Order);
            rows.AddRange(QuickMatch.WithoutStrewn(fitting, static each => each.Score).Select(static each => new FoundRow(each.Offer, null)));
        }
        return new() { Rows = rows, Count = rows.Count(static row => row.Offer is not null), FirstOffer = rows.FindIndex(static row => row.Offer is not null) };
    }

    private static int ScoreOf(string typed, GraphOffer offer, IReadOnlyList<string> recent)
    {
        var score = Named(typed, offer.Title);
        foreach (var other in offer.OtherNames)
            if (Named(typed, other) is > 0 and var its) score = Math.Max(score, Math.Max(1, its + ByOtherName));
        if (score > 0 && recent.IndexOf(offer.Id) is >= 0 and var place) score += Newest - place;
        return score;
    }

    private static int Named(string typed, string name)
    {
        var score = QuickMatch.Score(typed, name);
        if (score == 0) return 0;
        if (string.Equals(typed, name, StringComparison.CurrentCultureIgnoreCase)) return score + Exact;
        return name.StartsWith(typed, StringComparison.CurrentCultureIgnoreCase) ? score + BeginsSo : score;
    }
}

file static class Lists
{
    public static int IndexOf(this IReadOnlyList<string> list, string wanted)
    {
        for (var index = 0; index < list.Count; index++)
            if (list[index] == wanted) return index;
        return -1;
    }
}
