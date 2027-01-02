// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.RendererCore.UI;
using Fluxion.Workbench.Interface;

namespace Fluxion.Workbench.Graphs;

/// <summary>What stands over the sheet as ordinary fields and lists: the field that is typed in, words about what the pointer is at, and the search.</summary>
public sealed partial class GraphCanvas
{
    private const string EditId = "edited", AskId = "asked";

    /// <summary>A field of a node, a node's title or that of a group, while it is typed in or chosen for.</summary>
    /// <param name="Input">Null for a title.</param>
    /// <param name="Part">Which of several numbers.</param>
    private sealed record Editing(string? Node, string? Input, string? Group = null, int Part = 0)
    {
        /// <summary>It was laid out before, and was begun.</summary>
        public bool IsBegun { get; set; }
        public bool WasIn { get; set; }

        public bool IsOf(string node, string input) => Node == node && Input == input;
        public bool IsTitleOf(string node) => Node == node && Input is null;
    }

    private Editing? _editing;
    private Box _editBox;

    /// <summary>A field was clicked: what is quick is done, and the rest is asked for.</summary>
    private void Edit(in Pointed on)
    {
        var (node, socket) = (on.Node!.Node.Key, on.Node.SocketAt(on.Row)!);
        switch (FieldAt(on))
        {
            case null or GraphWords or GraphNumber { Look.ReadOnly: true } or GraphNumbers { Look.ReadOnly: true }: break;
            case GraphTick tick: Do(new GraphChange.Give(node, socket.Name, tick with { Value = !tick.Value })); break;
            case GraphChosen: Host.Choose(node, socket.Name); break;
            default: Edit(node, socket.Name, PartOf(on.Node, on.Row, _pointer)); break;
        }
    }

    private void Edit(string node, string input, int part)
    {
        _editing = new(node, input, Part: part);
        shell.Redraw();
    }

    /// <summary>Has the title of a group or of a node typed.</summary>
    public void Rename(string key)
    {
        _editing = _sheet.Model.Groups.Any(group => group.Key == key) ? new(null, null, key) : new(key, null);
        shell.Redraw();
    }

    private void EndEditing()
    {
        if (_editing is null) return;
        _editing = null;
        Host.EndStep();
        shell.Redraw();
    }

    private void DrawOver(PanelUi ui)
    {
        var held = DrawHeldPlate(ui);
        DrawEdited(ui);
        DrawAsked(ui);
        if (_hand == Hand.None && _editing is null && _asked is null) DrawWords(ui, held);
    }

    private void DrawEdited(PanelUi ui)
    {
        if (_editing is not { } editing) return;
        if (PlaceOf(editing) is not { } place)
        {
            EndEditing();
            return;
        }
        const float LeastWidth = 64, LongWidth = 280, LongHeight = 96;
        var isLong = editing.Input is { } typed && _sheet.Find(editing.Node!)!.Node.Inputs.Any(each => each.Name == typed && each.Field is GraphText { IsLong: true });
        var height = isLong ? LongHeight : ui.Shades.FieldHeight;
        var width = MathF.Max(isLong ? LongWidth : LeastWidth, place.Width);
        // Fields end where the node does; what is too narrow to work in grows to the left.
        var (left, top) = (editing.Input is null ? place.X : place.X + place.Width - width, isLong ? place.Y : place.Y + (place.Height - height) / 2);
        _editBox = new() { X = _box.X + left, Y = _box.Y + top, Width = width, Height = height };
        using (ui.At(left, top))
        using (ui.Row(height, 0, 0, grow: false, width: width)) DrawEditor(ui, editing, width);
        if (ui.TabFrom(EditId) is not 0 and var way)
        {
            NextField(back: way < 0);
            return;
        }
        var isIn = ui.IsWorkedIn(EditId) || ui.IsPopupOpen;
        if (editing.WasIn && !isIn) EndEditing();
        editing.WasIn |= isIn;
        editing.IsBegun = true;
    }

    /// <summary>Where a field or a title is, on the sheet's part of the window.</summary>
    private Box? PlaceOf(Editing editing)
    {
        const float TitleAt = 6;
        if (editing.Group is { } key)
            return _sheet.Model.Groups.FirstOrDefault(each => each.Key == key) is { } group ? Seen(group.At, new(group.Size.X, 0)) is var top ? top with { Height = GroupTitle, Width = MathF.Min(top.Width, 260) } : null : null;
        if (_sheet.Find(editing.Node!) is not { } box) return null;
        if (box.Node.Card is { } card) return Seen(box.At + new Vector2(TitleAt, 0), new(box.Size.X - 2 * TitleAt, card.IsPill ? box.Size.Y : 2 * GraphLook.CardTitleAt));
        if (editing.Input is null) return Seen(box.At + new Vector2(TitleAt, 0), new(box.Size.X - 2 * TitleAt, GraphLook.Header));
        if (box.RowOf(editing.Input, false) is not (>= 0 and var row) || box.Rows[row].FieldWidth == 0) return null;
        var (field, parts) = (FieldOf(box, row), Math.Max(1, box.Rows[row].Words.Length));
        return Seen(field.At + new Vector2(field.Size.X / parts * editing.Part, 0), new(field.Size.X / parts, field.Size.Y));
    }

    private void DrawEditor(PanelUi ui, Editing editing, float width)
    {
        if (editing.Input is not { } input)
        {
            var group = _sheet.Model.Groups.FirstOrDefault(each => each.Key == editing.Group);
            var title = group?.Title ?? _sheet.Find(editing.Node!)!.Node.Title;
            if (ui.TextField(EditId, ref title, new() { Strong = true, Width = width }))
                Do(group is not null ? new GraphChange.SetGroup(group with { Title = title }) : new GraphChange.Name(editing.Node!, title));
            if (!editing.IsBegun) ui.TypeInto(EditId);
            return;
        }
        var box = _sheet.Find(editing.Node!)!;
        void Give(GraphField field, bool goesOn = false) => Do(new GraphChange.Give(editing.Node!, input, field), goesOn);
        switch (box.SocketAt(box.RowOf(input, false))!.Field)
        {
            case GraphNumber number:
                var value = number.Value;
                if (ui.Number(EditId, ref value, number.Look with { Width = width })) Give(number with { Value = value });
                if (!editing.IsBegun) ui.TypeInto(EditId);
                break;
            case GraphNumbers numbers:
                var one = numbers.Values[editing.Part];
                if (ui.Number(EditId, ref one, numbers.Look with { Width = width })) Give(numbers.With(editing.Part, one));
                if (!editing.IsBegun) ui.TypeInto(EditId);
                break;
            case GraphText text:
                var words = text.Value;
                if (ui.TextField(EditId, ref words, new() { Width = width, Lines = text.IsLong, Height = text.IsLong ? _editBox.Height : 0 })) Give(text with { Value = words });
                if (!editing.IsBegun) ui.TypeInto(EditId);
                break;
            case GraphColor color:
                if (!editing.IsBegun) ui.OpenColor(EditId, color.Value);
                var tint = color.Value;
                // While the picker is open all that is done in it is one step.
                if (ui.ColorField(EditId, ref tint, color.HasAlpha, words: "")) Give(color with { Value = tint }, goesOn: true);
                break;
            case GraphChoice { HasSearch: true } many:
                if (ChooseFound(ui, many, editing.IsBegun, width) is { } found) Give(many with { Value = found });
                break;
            case GraphChoice choice:
                var chosen = choice.Choices.ToList().FindIndex(each => each.Value == choice.Value);
                if (!editing.IsBegun)
                {
                    ui.TogglePopup(EditId);
                    ui.PutKeysAt(chosen);
                }
                if (ui.Choice(EditId, ref chosen, [.. choice.Choices.Select(static each => each.Title)], width: width)) Give(choice with { Value = choice.Choices[chosen].Value });
                break;
            default: EndEditing(); break;
        }
    }

    /// <summary>What was typed to find one of many choices, and those that it fits.</summary>
    private string _choiceTyped = "";
    private IReadOnlyList<(string Value, string Title)> _choicesFound = [];

    /// <summary>A list of choices with a field above it to find one in.</summary>
    /// <returns>The value of what was taken.</returns>
    private string? ChooseFound(PanelUi ui, GraphChoice choice, bool isBegun, float width)
    {
        const float ListWidth = 280, Edge = 6, Gap = 4;
        const int MostRows = 10;
        const string FieldId = "choice.words", ListId = "choice.found";
        ui.Chooser(EditId, choice.Choices.FirstOrDefault(each => each.Value == choice.Value).Title ?? choice.Value);
        if (!isBegun) ui.TogglePopup(EditId);
        if (ui.Popup(EditId, MathF.Max(width, ListWidth), (int)Edge) is not { } popup) return null;
        string? taken = null;
        var (inside, row) = (MathF.Max(width, ListWidth) - 2 * Edge, ui.Shades.RowHeight);
        using (popup)
        using (ui.Column(inside, (int)Gap))
        {
            if (!isBegun) (_choiceTyped, _choicesFound) = ("", choice.Choices);
            var isOther = ui.Search(FieldId, ref _choiceTyped, Say("choose"), inside);
            if (!isBegun) ui.TypeInto(FieldId);
            if (isOther) _choicesFound = _choiceTyped.Trim() is { Length: > 0 } typed ? [.. choice.Choices.Select(each => (each, Score: QuickMatch.Score(typed, each.Title))).Where(static found => found.Score > 0).OrderByDescending(static found => found.Score).Select(static found => found.each)] : choice.Choices;
            if (isOther || !isBegun) ui.PutKeysAt(isOther ? 0 : Math.Max(0, choice.Choices.ToList().FindIndex(each => each.Value == choice.Value)));
            var marked = ui.RowAtKeys(_choicesFound.Count, out var isTaken);
            if (isTaken && marked >= 0) taken = _choicesFound[marked].Value;
            if (marked >= 0 && marked != _markedBefore) ui.Reveal(ListId, marked);
            _markedBefore = marked;
            using (ui.Column(inside, height: Math.Clamp(_choicesFound.Count, 1, MostRows) * row))
                if (_choicesFound.Count == 0) using (ui.Row(row, padding: 8)) ui.Quiet(Say("none"));
                else
                    foreach (var index in ui.Rows(ListId, _choicesFound.Count))
                    {
                        using var part = ui.ListRow("choice." + index, index == marked);
                        ui.Matched(_choicesFound[index].Title, _choiceTyped);
                        if (part.Clicked) taken = _choicesFound[index].Value;
                    }
        }
        if (taken is not null) ui.ClosePopup();
        return taken;
    }

    /// <summary>Goes to the next field of the picked node, or the one before.</summary>
    public void NextField(bool back)
    {
        var node = _editing?.Node ?? (_picked.Count == 1 ? _picked.First() : null);
        if (node is null || _sheet.Find(node) is not { } box) return;
        (string Input, int Part)[] all = [.. Enumerable.Range(0, box.Rows.Length)
            .Where(row => box.Rows[row] is { Kind: RowKind.Input, FieldWidth: > 0 } && box.SocketAt(row) is { From: null, Field: GraphNumber or GraphNumbers or GraphText or GraphColor or GraphChoice })
            .SelectMany(row => Enumerable.Range(0, box.SocketAt(row)!.Field is GraphNumbers ? box.Rows[row].Words.Length : 1).Select(part => (box.SocketAt(row)!.Name, part)))];
        if (all.Length == 0) return;
        var now = _editing is { Input: { } input, Part: var at } ? Array.IndexOf(all, (input, at)) : back ? 0 : -1;
        var next = all[(now + (back ? all.Length - 1 : 1)) % all.Length];
        EndEditing();
        Edit(node, next.Input, next.Part);
    }

    // ---- Words about what the pointer is at

    /// <param name="held">How much room the plate of a node takes below it that is held.</param>
    private void DrawWords(PanelUi ui, float held)
    {
        const float LeastWidth = 200, MostWidth = 360;
        // A fault and a note are read while the node is pointed at or picked.
        var about = _pointed is { Node: { } pointed, Part: not GraphPart.Field } ? pointed : _picked.Count == 1 ? _sheet.Find(_picked.First()) : null;
        if (about is not null && (about.Node is { Fault: not null } or { Note: not null } or { IsUnknown: true } || about.Node.Signs.Any(static sign => sign.Words is not null)))
        {
            var place = Seen(about.At, about.Size);
            var width = Math.Clamp(place.Width, LeastWidth, MostWidth);
            var (at, isAbove) = PlaceOfWords(place, new(width, HighOf(ui, about.Node, width)), new(_box.Width, _box.Height), _live?.Held?.Node == about.Node.Key ? held : 0);
            using (ui.At(at.X, at.Y, above: isAbove))
            using (ui.Column(width, BetweenPlates))
            {
                if (about.Node.IsUnknown)
                    using (ui.Plate()) ui.Paragraph(Say("unknown"));
                foreach (var sign in about.Node.Signs)
                {
                    if (sign.Words is not { } words) continue;
                    var color = sign.Kind == GraphSignKind.Warning ? ui.Shades.Warning : ui.Shades.Fault;
                    using (ui.Plate())
                    {
                        ui.Icon(IconOf(sign.Kind), color);
                        ui.Paragraph(words, sign.Kind == GraphSignKind.Stop ? ui.Shades.Text : color);
                    }
                }
                if (about.Node.Fault is { } fault)
                    using (ui.Plate()) ui.Paragraph(fault, ui.Shades.Fault);
                if (about.Node.Note is { } note)
                    using (ui.Plate()) ui.Paragraph(note);
            }
        }
        var help = _pointed switch
        {
            { Part: GraphPart.Header, Node: { } node } => node.Node.Help,
            { Part: GraphPart.Socket or GraphPart.Node or GraphPart.Field, Node: { } node, Row: >= 0 and var row } when node.SocketAt(row) is { } socket => socket.Help,
            _ => null,
        };
        if (help is not null) ui.Tip(Sheet, help);
    }

    private const int BetweenPlates = 4;

    /// <summary>Where words about a node stand so that all of them can be read: as wide as it is and under it, or on it where there is no room below.</summary>
    /// <param name="held">What already stands below it.</param>
    /// <returns>Where they hang from, or what they stand on.</returns>
    internal static (Vector2 At, bool IsAbove) PlaceOfWords(Box node, Vector2 size, Vector2 room, float held)
    {
        const float Beside = 6;
        var (left, under, over) = (Math.Clamp(node.X, 0, MathF.Max(0, room.X - size.X)), node.Y + node.Height + Beside + held, node.Y - Beside);
        if (under + size.Y <= room.Y) return (new(left, under), false);
        return over >= size.Y ? (new(left, over), true) : (new(left, MathF.Max(0, room.Y - size.Y)), false);
    }

    /// <summary>How high the plates are that say something about a node.</summary>
    private float HighOf(PanelUi ui, GraphNode node, float width)
    {
        const float SignRoom = 24;
        var high = 0f;
        void Add(string? words, float beside = 0)
        {
            if (words is not null) high += ui.PlateHeight(words, width - beside) + BetweenPlates;
        }
        if (node.IsUnknown) Add(Say("unknown"));
        foreach (var sign in node.Signs) Add(sign.Words, SignRoom);
        Add(node.Fault);
        Add(node.Note);
        return high;
    }

    // ---- The search

    private sealed class Asked(Vector2 at, GraphEnd? wire, GraphEnd? onto, OfferSearch search, bool isForNodes)
    {
        public Vector2 At { get; } = at;
        public GraphEnd? Wire { get; } = wire;
        public GraphEnd? Onto { get; } = onto;
        public OfferSearch Search { get; set; } = search;
        /// <summary>What <see cref="IGraphHost.OfferedBy"/> was when they were asked for.</summary>
        public object? OfferedBy { get; set; }
        /// <summary>It looks for a node that is there already.</summary>
        public bool IsForNodes { get; } = isForNodes;
        public string Typed = "";
        /// <summary>Nothing is left out of what was found.</summary>
        public bool ShowsAll;
        public bool IsOpen;
        public GraphFound? Found;
    }

    private Asked? _asked;
    /// <summary>What was asked last: a host gives the same offers as long as nothing is changed.</summary>
    private OfferSearch? _search;
    private OfferSearch SearchIn(IReadOnlyList<GraphOffer> offers) => _search?.Offers == offers ? _search : _search = new(offers);

    /// <summary>Opens the search for a node at a place of the sheet.</summary>
    /// <param name="wire">The end that it is to be joined with; only what fits is offered then.</param>
    /// <param name="onto">An input that is to take what the new one gives.</param>
    public void Ask(Vector2 at, GraphEnd? wire = null, GraphEnd? onto = null)
    {
        _asked = new(at, wire, onto, SearchIn(Host.Offers(wire, onto)), false) { OfferedBy = Host.OfferedBy };
        shell.Redraw();
    }

    /// <summary>Opens the search for a node that is there, to go to it.</summary>
    public void AskWhere()
    {
        _asked = new(PlaceForNew, null, null,
            new([.. _sheet.Nodes.Where(static box => !box.Node.IsBend).Select(static box => new GraphOffer(box.Node.Key, box.Node.Title) { Icon = box.Node.Icon, Family = box.Node.Family, IsEveryday = true })]), true);
        shell.Redraw();
    }

    private void DrawAsked(PanelUi ui)
    {
        const float Width = 330, Gap = 4, Edge = 6, Beside = 8;
        const int MostRows = 12;
        const string FieldId = "asked.words", ListId = "asked.found";
        if (_asked is not { } asked) return;
        var row = ui.Shades.RowHeight;
        // As much room is kept for it as the longest list needs: it stays where it is while the list becomes shorter.
        var room = ui.WindowSize - new Vector2(_box.X, _box.Y) - new Vector2(Width, (MostRows + 2) * row + 2 * (Edge + Gap)) - new Vector2(Beside);
        var place = Vector2.Clamp(OnPart(asked.At), Vector2.Zero, Vector2.Max(room, Vector2.Zero));
        ui.Peg(AskId, place.X, place.Y);
        if (!asked.IsOpen) ui.TogglePopup(AskId);
        if (ui.Popup(AskId, Width, (int)Edge) is not { } popup)
        {
            _asked = null;
            return;
        }
        GraphOffer? taken = null;
        using (popup)
        using (ui.Column(Width - 2 * Edge, (int)Gap))
        {
            var isOther = ui.Search(FieldId, ref asked.Typed, Say(asked.IsForNodes ? "find" : "search"), Width - 2 * Edge);
            if (!asked.IsOpen) ui.TypeInto(FieldId);
            asked.ShowsAll &= !isOther;
            // The game's code may be read again while somebody types: what is new is found with the same words.
            if (!asked.IsForNodes && Host.OfferedBy is var by && !ReferenceEquals(by, asked.OfferedBy)) (asked.OfferedBy, asked.Search, asked.Found) = (by, SearchIn(Host.Offers(asked.Wire, asked.Onto)), null);
            if (isOther || asked.Found is null)
            {
                asked.Found = GraphFound.Of(asked.Typed, asked.Search, asked.IsForNodes ? [] : Host.OffersOf(asked.Typed, asked.Wire), Sight.Recent, asked.ShowsAll);
                ui.PutKeysAt(asked.Found.FirstOffer);
            }
            asked.IsOpen = true;
            var found = asked.Found;
            var marked = ui.RowAtKeys(found.Rows.Count, out var isTaken);
            if (isTaken && marked >= 0) taken = found.Rows[marked].Offer;
            if (marked >= 0 && marked != _markedBefore) ui.Reveal(ListId, marked);
            _markedBefore = marked;
            using (ui.Column(Width - 2 * Edge, height: Math.Clamp(found.Rows.Count, 1, MostRows) * row))
                if (found.Rows.Count == 0) using (ui.Row(row, padding: 8)) ui.Quiet(Say("none"));
                else
                    foreach (var index in ui.Rows(ListId, found.Rows.Count))
                        if (DrawFound(ui, found.Rows[index], asked.Typed, index == marked, index)) taken = found.Rows[index].Offer;
            using (ui.Row(row, padding: 8))
                if (found.Count < found.All)
                {
                    ui.Text(Say("found.best"), ui.Shades.Quiet, size: ui.Shades.SmallTextSize);
                    if (ui.WordLink("asked.all", Say("found.all", ("count", found.All)))) (asked.ShowsAll, asked.Found) = (true, null);
                }
                else ui.Text(Say(asked.Wire is null ? "found" : "found-fitting", ("count", found.Count)), ui.Shades.Off, size: ui.Shades.SmallTextSize);
        }
        if (taken is null) return;
        ui.ClosePopup();
        _asked = null;
        if (asked.IsForNodes) Show(taken.Id);
        else Take(taken, asked.At, asked.Wire, asked.Onto);
    }
    private int _markedBefore = -1;
    /// <summary>A family's colour is one for light words to stand on: as a mark on a dark ground it is so much lighter.</summary>
    private const float IconLight = 0.4f;

    private bool DrawFound(PanelUi ui, FoundRow row, string typed, bool isMarked, int index)
    {
        if (row.Offer is not { } offer)
        {
            using (ui.Row(ui.Shades.RowHeight, padding: 8)) ui.Text(row.Group ?? Say("found.lacking"), ui.Shades.Off, size: ui.Shades.SmallTextSize);
            return false;
        }
        var id = "found." + index;
        using var part = ui.ListRow(id, isMarked);
        var isThere = offer.Lacks is null;
        if (offer.Icon is { } icon) ui.Icon(IconNames.Letter(icon), isThere ? Color.Mix(_look.OfFamily(offer.Family), ui.Shades.Text, IconLight) : ui.Shades.Off);
        ui.Matched(offer.Title, typed, onlyMeant: true, isThere ? null : ui.Shades.Quiet);
        ui.Spring();
        if ((offer.Lacks ?? offer.Note ?? (typed.Length > 0 ? offer.Group : null)) is { } where) ui.Text(where, ui.Shades.Off, size: ui.Shades.SmallTextSize);
        if (TipOf(offer) is { } tip) ui.Tip(id, tip);
        return part.Clicked;
    }

    /// <summary>What is said of an offer that is pointed at: what it lacks, and what it is for.</summary>
    public string? TipOf(GraphOffer offer) => offer.Lacks is not { } lacks ? offer.Help : Say("lacks", ("what", lacks)) + (offer.Help is { } help ? "\n" + help : "");

    /// <summary>Puts what was offered on the sheet, as what was found or what was dropped there.</summary>
    public void Take(GraphOffer offer, Vector2 at, GraphEnd? wire = null, GraphEnd? onto = null)
    {
        Sight.Took(offer.Id);
        // What goes on from an output stands to its right, what comes to an input to its left, and what is put into a wire on it.
        if (onto is not null) at -= new Vector2(GraphLook.LeastWidth, GraphLook.Header) / 2;
        else if (wire is { IsOutput: false }) at -= new Vector2(GraphLook.LeastWidth, 0);
        Do(new GraphChange.Add(offer, GraphArrange.OnGrid(at), wire, onto));
    }
}
