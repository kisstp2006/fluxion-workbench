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
    private const int RowPadding = 14;

    private string _typed = "";
    private IReadOnlyList<IGrouping<string, GraphOffer>>? _groups;
    private OfferSearch? _search;
    /// <summary>What was found, and what was typed for that.</summary>
    private (string Typed, IReadOnlyList<FoundOffer> Offers)? _found;

    /// <summary>What a right click on one gives; null for nothing.</summary>
    public Func<GraphOffer, IReadOnlyList<MenuItem>?>? MenuOf { get; init; }

    /// <summary>There may be others by now, or they are called otherwise.</summary>
    public void Forget() => (_groups, _search, _found) = (null, null, null);

    /// <param name="canvas">Where one goes that is clicked twice.</param>
    /// <param name="offers">All there are. It is asked once, and again after <see cref="Forget"/>.</param>
    public void Draw(PanelUi ui, GraphCanvas canvas, Func<IEnumerable<GraphOffer>> offers)
    {
        using (ui.Inset(8, 4, 8, 4)) ui.Search("nodes.search", ref _typed, shell.Words["fluxion.graph.nodes.search"]);
        if (_groups is null)
        {
            var all = offers().ToArray();
            // What is not there yet is found by its name alone.
            (_groups, _search) = ([.. all.Where(static offer => offer.Lacks is null).GroupBy(static offer => offer.Group ?? "")], new(all));
        }
        if (_typed.Trim() is { Length: > 0 } typed)
        {
            if (_found?.Typed != typed) _found = (typed, _search!.Find(typed));
            var found = _found!.Value.Offers;
            if (found.Count == 0) using (ui.Row(ui.Shades.RowHeight, padding: RowPadding)) ui.Quiet(shell.Words["fluxion.graph.none"]);
            foreach (var index in ui.Rows("nodes.found", found.Count)) Draw(ui, canvas, "found.", found[index].Offer, typed);
            return;
        }
        using var scroll = ui.Scroll("nodes");
        GraphOffer[] stars = [.. sights.Favourites.Select(id => _groups.SelectMany(static group => group).FirstOrDefault(offer => offer.Id == id)).OfType<GraphOffer>()];
        if (stars.Length > 0 && ui.Fold("stars", shell.Words["fluxion.graph.nodes.stars"], opens: true))
            foreach (var star in stars) Draw(ui, canvas, "star.", star);
        foreach (var group in _groups)
            if (ui.Fold("nodes." + group.Key, group.Key))
                foreach (var offer in group) Draw(ui, canvas, "", offer);
    }

    /// <summary>A node that is dragged to the sheet, or put in its middle by a double click.</summary>
    private void Draw(PanelUi ui, GraphCanvas canvas, string within, GraphOffer offer, string? typed = null)
    {
        var id = within + offer.Id;
        var hasStar = sights.Favourites.Contains(offer.Id);
        using (var row = ui.ListRow(id, padding: RowPadding, gap: 8))
        {
            var isThere = offer.Lacks is null;
            ui.Icon(offer.Icon, isThere ? InkOf(ui, offer.Family) : ui.Shades.Off);
            if (typed is null) ui.Fitting(offer.Title);
            else
            {
                ui.Matched(offer.Title, typed, onlyMeant: true, isThere ? null : ui.Shades.Quiet);
                ui.Spring();
            }
            if ((offer.Lacks ?? offer.Note) is { } where) ui.Text(where, ui.Shades.Off, size: ui.Shades.SmallTextSize);
            if ((hasStar || row.IsPointedAt) && ui.Mark(id + ".star", Icons.Star, hasStar ? ui.Shades.AccentText : ui.Shades.Off, shell.Words[hasStar ? "fluxion.graph.nodes.star-off" : "fluxion.graph.nodes.star-on"])) sights.Turn(offer.Id);
            if (row.DoubleClicked) canvas.Take(offer, canvas.PlaceForNew);
        }
        if (canvas.TipOf(offer) is { } tip) ui.Tip(id, tip);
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
