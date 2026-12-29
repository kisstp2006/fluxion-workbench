// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Graphics;
using Fluxion.Workbench;
using Fluxion.Workbench.Commands;
using Fluxion.Workbench.Graphs;
using Fluxion.Workbench.Interface;

namespace Fluxion.Editor.GraphPages;

/// <summary>The list of the nodes there are, to be dragged to the sheet: by their groups with those that have a star before them, or what was searched for.</summary>
public sealed class OfferList(Shell shell, GraphSights sights)
{
    private const int MostListed = 40;

    private string _typed = "";
    private IReadOnlyList<IGrouping<string, GraphOffer>>? _groups;

    /// <summary>What a right click on one gives; null for nothing.</summary>
    public Func<GraphOffer, IReadOnlyList<MenuItem>?>? MenuOf { get; init; }

    /// <summary>There may be others by now, or they are called otherwise.</summary>
    public void Forget() => _groups = null;

    /// <param name="canvas">Where one goes that is clicked twice.</param>
    /// <param name="offers">All there are. It is asked once, and again after <see cref="Forget"/>.</param>
    public void Draw(PanelUi ui, GraphCanvas canvas, Func<IEnumerable<GraphOffer>> offers)
    {
        using (ui.Inset(8, 4, 8, 4)) ui.Search("nodes.search", ref _typed, shell.Words["fluxion.graph.nodes.search"]);
        _groups ??= [.. offers().GroupBy(static offer => offer.Group ?? "")];
        using var scroll = ui.Scroll("nodes");
        if (_typed.Trim() is { Length: > 0 } typed)
        {
            var fitting = _groups.SelectMany(static group => group).Select(offer => (Offer: offer, Score: ScoreOf(typed, offer))).Where(static found => found.Score > 0).OrderByDescending(static found => found.Score);
            foreach (var (offer, _) in QuickMatch.WithoutStrewn(fitting, static found => found.Score).Take(MostListed)) Draw(ui, canvas, "found.", offer, typed);
            return;
        }
        GraphOffer[] stars = [.. sights.Favourites.Select(id => _groups.SelectMany(static group => group).FirstOrDefault(offer => offer.Id == id)).OfType<GraphOffer>()];
        if (stars.Length > 0 && ui.Fold("stars", shell.Words["fluxion.graph.nodes.stars"], opens: true))
            foreach (var star in stars) Draw(ui, canvas, "star.", star);
        foreach (var group in _groups)
            if (ui.Fold("nodes." + group.Key, group.Key))
                foreach (var offer in group) Draw(ui, canvas, "", offer);
    }

    private static int ScoreOf(string typed, GraphOffer offer)
    {
        var best = QuickMatch.Score(typed, offer.Title);
        foreach (var other in offer.OtherNames) best = Math.Max(best, QuickMatch.Score(typed, other) - 1);
        return best;
    }

    /// <summary>A node that is dragged to the sheet, or put in its middle by a double click.</summary>
    private void Draw(PanelUi ui, GraphCanvas canvas, string within, GraphOffer offer, string? typed = null)
    {
        var id = within + offer.Id;
        var hasStar = sights.Favourites.Contains(offer.Id);
        using (var row = ui.ListRow(id, padding: 14, gap: 8))
        {
            ui.Icon(offer.Icon, InkOf(ui, offer.Family));
            if (typed is null) ui.Fitting(offer.Title);
            else
            {
                ui.Matched(offer.Title, typed);
                ui.Spring();
            }
            if ((hasStar || row.IsPointedAt) && ui.Mark(id + ".star", Icons.Star, hasStar ? ui.Shades.AccentText : ui.Shades.Off, shell.Words[hasStar ? "fluxion.graph.nodes.star-off" : "fluxion.graph.nodes.star-on"])) sights.Turn(offer.Id);
            if (row.DoubleClicked) canvas.Take(offer, canvas.PlaceForNew);
        }
        if (offer.Help is { } help) ui.Tip(id, help);
        if (ui.RightClicked(id) && MenuOf?.Invoke(offer) is { } menu) ui.ShowMenu(menu);
        ui.Drags(id, () => offer, offer.Title, offer.Icon);
    }

    /// <summary>The colour of a family of nodes, for whoever names one beside the sheet.</summary>
    public static Color InkOf(PanelUi ui, string family)
    {
        ArgumentNullException.ThrowIfNull(ui);
        return ui.Shades.Theme.Of("graph.family." + family, ui.Shades.Quiet);
    }
}
