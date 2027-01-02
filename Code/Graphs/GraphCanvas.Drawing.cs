// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Core.Graphics;
using Fluxion.RendererCore.UI;
using Fluxion.Workbench.Interface;

namespace Fluxion.Workbench.Graphs;

public sealed partial class GraphCanvas
{
    private const float WireWidth = 2, LitWire = 3, Dash = 5;
    private const float GroupTint = 0.18f, GroupEdge = 0.45f, DimmedSocket = 0.25f;

    /// <summary>Draws the sheet over all of the open part.</summary>
    public void Draw(PanelUi ui)
    {
        _lastUi = ui;
        if (_look?.Theme != ui.Shades.Theme) (_look, _wiresAreOld) = (new(ui.Shades.Theme), true);
        Follow(ui);
        FollowLive();
        FollowWalk();
        if (_shownFirst is { } first) Show(first);
        using (ui.Own(Sheet, this))
        {
            if (ui.BoxOf(Sheet) is { } box) TakeRoom(box, ui);
            // Where the pointer goes on to another panel, only that hears of it.
            if (_press is null && _pointed != default && !ui.IsPointedAt(Sheet)) PointAt(default);
            GoOnAtEdge(ui);
            if ((_live is not null || _walk is not null) && _box.Width > 0)
                using (ui.At(0, 0))
                using (ui.Own(LiveSheet, _liveDrawing!, _box.Width, _box.Height)) { }
            DrawOver(ui);
        }
        ui.PointerShape ??= ShapeOfPointer();
    }

    private void TakeRoom(Box box, PanelUi ui)
    {
        var isFirst = _box.Width == 0;
        _box = box;
        if (isFirst && !Sight.IsKnown) _wantsFrame ??= _sheet.Bounds();
        if (_wantsFrame is not { } wanted) return;
        _wantsFrame = null;
        Sight.IsKnown = true;
        Sight.Frame(wanted.Least, wanted.Most, Size);
        ui.Again();
    }

    void IOwnDrawing.Draw(OwnPass pass)
    {
        pass.Fill(new Box { Width = pass.Size.X, Height = pass.Size.Y }, _look.Ground);
        DrawGrid(pass);
        foreach (var group in _sheet.Model.Groups) DrawGroup(pass, group);
        TellWires();
        if (_wires.Count > 0) pass.Shade(_wires);
        DrawArrows(pass);
        // Which of them are lit is said without all this drawn anew.
        if (_live is not null) pass.Shade(_litWires);
        var (least, most) = (Sight.At - new Vector2(GraphLook.Socket), SeenEnd + new Vector2(GraphLook.Socket));
        // The picked ones lie over the others.
        foreach (var box in _sheet.Nodes)
            if (!_picked.Contains(box.Node.Key) && box.Meets(least, most)) DrawNode(pass, box, false);
        if (_picked.Count > 0)
            foreach (var box in _sheet.Nodes)
                if (_picked.Contains(box.Node.Key) && box.Meets(least, most)) DrawNode(pass, box, true);
        DrawHand(pass);
        // While something lights up over the nodes, the map lies over that.
        if (_live is null) DrawMap(pass);
    }

    /// <summary>A box of the sheet as it is on its part of the window.</summary>
    private Box Seen(Vector2 at, Vector2 size)
    {
        var place = OnPart(at);
        return new() { X = place.X, Y = place.Y, Width = size.X * Sight.Zoom, Height = size.Y * Sight.Zoom };
    }

    private void DrawGrid(OwnPass pass)
    {
        const float FadesFrom = 0.5f, GoneAt = 0.33f;
        var fine = Math.Clamp((Sight.Zoom - GoneAt) / (FadesFrom - GoneAt), 0, 1);
        if (fine > 0) Lines(GraphLook.GridStep, _look.Line.WithAlpha(_look.Line.A * fine), isFine: true);
        Lines(GraphLook.GridStep * GraphLook.StrongStep, _look.StrongLine, isFine: false);

        void Lines(float step, Color color, bool isFine)
        {
            var thin = 1 / pass.Scale;
            for (var line = (int)MathF.Ceiling(Sight.At.X / step); line * step <= SeenEnd.X; line++)
                if (!isFine || line % (int)GraphLook.StrongStep != 0) pass.Fill(new Box { X = Whole((line * step - Sight.At.X) * Sight.Zoom), Width = thin, Height = pass.Size.Y }, color);
            for (var line = (int)MathF.Ceiling(Sight.At.Y / step); line * step <= SeenEnd.Y; line++)
                if (!isFine || line % (int)GraphLook.StrongStep != 0) pass.Fill(new Box { Y = Whole((line * step - Sight.At.Y) * Sight.Zoom), Width = pass.Size.X, Height = thin }, color);
        }
        // A line between two pixels would be two of half its strength.
        float Whole(float place) => MathF.Round(place * pass.Scale) / pass.Scale;
    }

    private void DrawGroup(OwnPass pass, GraphGroup group)
    {
        const float TitleSize = 13, TitleInset = 10;
        var (at, size) = (group.At, group.Size);
        if (_groupsFrom.TryGetValue(group.Key, out var from)) at = from + _moved;
        if (_hand == Hand.GroupSize && _sizedGroup is { } sized && sized.Key == group.Key) size = sized.Size;
        if (at.X > SeenEnd.X || at.Y > SeenEnd.Y || at.X + size.X < Sight.At.X || at.Y + size.Y < Sight.At.Y) return;
        var tint = group.Tint ?? _look.Group;
        var (box, isPicked) = (Seen(at, size), _pickedGroups.Contains(group.Key));
        pass.Fill(box, tint.WithAlpha(GroupTint), GraphLook.Round * Sight.Zoom);
        pass.Edge(box, isPicked ? _look.Theme.Accent : tint.WithAlpha(GroupEdge), isPicked ? 2 : 1, GraphLook.Round * Sight.Zoom);
        // Its title is readable from far away too.
        var letters = TitleSize * MathF.Min(1, Sight.Zoom) is < 11 ? 11 : TitleSize * Sight.Zoom;
        if (box.Width > 3 * letters) pass.Say(pass.Fitting(group.Title, box.Width - 2 * TitleInset, letters, strong: true), box.X + TitleInset, box.Y + letters, Color.Mix(tint, _lastUi!.Shades.Text, 0.55f), letters, strong: true);
        if (_pointed.Group != group.Key && !isPicked) return;
        for (var line = 1; line <= 2; line++)
            pass.Fill(new Box { X = box.X + box.Width - 4 - 4 * line, Y = box.Y + box.Height - 5 - 4 * (2 - line), Width = 4 * line, Height = 1 }, tint);
    }

    // ---- Wires

    /// <summary>Tells the graphics card which wires there are, where any of them is another than before.</summary>
    private void TellWires()
    {
        foreach (var wires in (GraphWires[])[_wires, _inHand, _litWires, _walked]) (wires.At, wires.Zoom) = (Sight.At, Sight.Zoom);
        foreach (var heads in (GraphArrowHeads[])[_heads, _handHeads, _walkedHeads]) (heads.At, heads.Zoom) = (Sight.At, Sight.Zoom);
        if (!_wiresAreOld) return;
        _wiresAreOld = false;
        _wires.Clear();
        _heads.Clear();
        foreach (var each in _sheet.Wires)
        {
            if (_hand == Hand.Wire && _wire.Taken.Contains(each.Wire)) continue;
            var isLit = each.Wire == PickedWire || each.Wire == _pointed.Wire || each.Wire == _between?.Wire || _picked.Contains(each.Wire.From.Node) && _picked.Contains(each.Wire.To.Node);
            var isCut = _hand == Hand.CutLine && each.Curve.Crosses(_handFrom, _pointer);
            if (each.IsArrow)
            {
                TellArrow(each, isLit, isCut);
                continue;
            }
            // A wire goes over from the colour of what it is taken from to that of what it comes to.
            var (from, to) = (_look.OfType(each.From.SocketAt(each.FromRow)!.Type), _look.OfType(each.To.SocketAt(each.ToRow)!.Type));
            if (each.Wire == PickedWire) from = to = _look.Theme.Accent;
            if (each.Wire.IsWrong || isCut) from = to = _look.Theme[Look.Ink.Fault];
            _wires.Add(each.Curve, from, to, isLit ? LitWire : WireWidth, each.Wire.IsWrong || isCut ? Dash : 0);
        }
    }

    // ---- Nodes

    private void DrawNode(OwnPass pass, NodeBox box, bool isPicked)
    {
        var (node, zoom) = (box.Node, Sight.Zoom);
        var family = _look.OfFamily(node.IsUnknown ? GraphLook.OtherFamily : node.Family);
        var whole = Seen(box.At, box.Size);
        var round = GraphLook.Round * zoom;
        if (node.IsBend)
        {
            var color = _look.OfType(node.Outputs[0].Type);
            pass.Fill(whole, color, whole.Width / 2);
            if (isPicked || _pointed.Node == box) pass.Edge(whole, isPicked ? _look.Theme.Accent : _look.OnHeader, 2, whole.Width / 2);
            return;
        }
        if (zoom < NamesFrom)
        {
            // From far away a node is a card in its colour, with its title while that can be read.
            pass.Fill(whole, Color.Mix(_look.Node, family, 0.6f), round);
            if (zoom >= TitlesFrom)
            {
                const float SmallTitle = 9;
                pass.Say(pass.Fitting(node.Title, whole.Width - 6, SmallTitle, strong: true), whole.X + 3, whole.Y + MathF.Min(whole.Height / 2, SmallTitle), _look.OnHeader, SmallTitle, strong: true);
            }
            DrawEdge(pass, box, whole, round, isPicked);
            DrawStop(pass, box, whole);
            return;
        }
        if (box.IsCard)
        {
            DrawCard(pass, box, whole, isPicked);
            return;
        }
        pass.Fill(whole, _look.Node, round);
        var header = whole with { Height = GraphLook.Header * zoom };
        pass.Fill(header, family, new Corners { TopLeft = round, TopRight = round });
        DrawEdge(pass, box, whole, round, isPicked);
        DrawHeader(pass, box, header);
        DrawStop(pass, box, whole);
        if (node.HasPicture) DrawPicture(pass, box, whole);
        var hasFields = zoom >= FieldsFrom;
        for (var row = 0; row < box.Rows.Length; row++) DrawRow(pass, box, row, hasFields);
    }

    private void DrawEdge(OwnPass pass, NodeBox box, Box whole, float round, bool isPicked)
    {
        var isWrong = box.IsWrong;
        var color = isPicked ? _look.Theme.Accent : isWrong ? _look.Theme[Look.Ink.Fault] : _wire.Node == box ? _look.OnHeader : _look.NodeEdge;
        pass.Edge(whole, color, isPicked || isWrong ? 2 : 1, round);
    }

    private void DrawHeader(OwnPass pass, NodeBox box, Box header)
    {
        const float IconAt = 16, TitleAt = 30, MarkStep = 20, MarkAt = 14, NoteSize = 14, SignRound = 3, SmallInk = 0.72f;
        var (node, zoom, middle) = (box.Node, Sight.Zoom, header.Y + header.Height / 2);
        for (var index = 0; index < box.Signs.Length; index++)
        {
            var place = Seen(box.At + new Vector2(index * GraphLook.SignStep + GraphLook.SignInset, GraphLook.SignInset), new(GraphLook.SignStep, GraphLook.Header - 2 * GraphLook.SignInset));
            if (_pointed.Part == GraphPart.Sign && _pointed.Node == box && _pointed.Sign == box.Signs[index].Kind) pass.Fill(place, _look.OnHeader.WithAlpha(PointedSign), SignRound * zoom);
            pass.Icon(IconOf(box.Signs[index].Kind), new(place.X + place.Width / 2, middle), _look.OnHeader, NoteSize * zoom);
        }
        var signs = box.Signs.Length * GraphLook.SignStep;
        if (node.Icon is { } icon) pass.Icon(icon, new(header.X + (signs + IconAt) * zoom, middle), _look.OnHeader, GraphLook.IconSize * zoom);
        if (_editing?.IsTitleOf(node.Key) != true)
        {
            var title = header.X + (signs + (node.Icon is null ? GraphLook.WordsInset : TitleAt)) * zoom;
            pass.Say(box.Title, title, middle, _look.OnHeader, GraphLook.TextSize * zoom, strong: true);
            if (box.SmallTitle.Length > 0) pass.Say(box.SmallTitle, title + (box.TitleWidth + GraphLook.BeforeSmall) * zoom, middle, _look.OnHeader.WithAlpha(SmallInk), GraphLook.SmallTextSize * zoom);
        }
        var mark = header.X + header.Width - MarkAt * zoom;
        void Mark(bool isThere, string sign, Color color)
        {
            if (!isThere) return;
            pass.Icon(sign, new(mark, middle), color, NoteSize * zoom);
            mark -= MarkStep * zoom;
        }
        Mark(node.Fault is not null, Icons.WarningTriangle, _look.OnHeader);
        Mark(node.IsWatched, Icons.Eye, _look.OnHeader);
        Mark(node.Note is not null, Icons.Message, _look.OnHeader);
    }

    private const float PointedSign = 0.25f;

    private static string IconOf(GraphSignKind sign) => sign switch { GraphSignKind.Fault => Icons.CrossCircle, GraphSignKind.Warning => Icons.WarningTriangle, _ => Icons.Record };

    /// <summary>A stop: a filled dot with a ring on the left end of the title, hollow while it is off. Where one can be set it is seen faintly when the pointer is there.</summary>
    private void DrawStop(OwnPass pass, NodeBox box, Box whole)
    {
        const float Ring = 1.5f, LeastSeen = 0.6f, Hollow = 2, Faint = 0.55f;
        var isPointed = _pointed is { Part: GraphPart.Sign, Sign: GraphSignKind.Stop } && _pointed.Node == box;
        if (box.Stop is null && !isPointed) return;
        var zoom = MathF.Max(Sight.Zoom, LeastSeen);
        var size = GraphLook.StopSize * zoom;
        var place = new Box { X = whole.X - size / 2, Y = whole.Y + MathF.Min(whole.Height, GraphLook.Header * Sight.Zoom) / 2 - size / 2, Width = size, Height = size };
        pass.Fill(place, _look.OnHeader, size / 2);
        Inside(Ring * zoom, box.Stop is null ? Color.Mix(_look.Node, _look.Stop, Faint) : _look.Stop);
        if (box.Stop is { IsOff: true }) Inside((Ring + Hollow) * zoom, _look.Node);

        void Inside(float by, Color color) => pass.Fill(new Box { X = place.X + by, Y = place.Y + by, Width = size - 2 * by, Height = size - 2 * by }, color, size / 2 - by);
    }

    /// <summary>The sign of a node at a place, or for one without a stop where that would be.</summary>
    private GraphSignKind? SignAt(NodeBox box, Vector2 place)
    {
        if (place.Y > box.At.Y + GraphLook.Header) return null;
        if (MathF.Abs(place.X - box.At.X) <= GraphLook.StopReach) return box.Stop is not null || Host.TakesStops && !box.Node.IsUnknown ? GraphSignKind.Stop : null;
        var index = (int)MathF.Floor((place.X - box.At.X - GraphLook.SignInset) / GraphLook.SignStep);
        return index >= 0 && index < box.Signs.Length ? box.Signs[index].Kind : null;
    }

    private void DrawPicture(OwnPass pass, NodeBox box, Box whole)
    {
        const float PictureRound = 3;
        var zoom = Sight.Zoom;
        var place = Seen(box.At + new Vector2(GraphLook.PictureInset, GraphLook.Header + GraphLook.PictureInset), new(box.Size.X - 2 * GraphLook.PictureInset, GraphLook.PictureHeight));
        var picture = Host.PictureOf(box.Node.Key, out var part);
        if (picture.IsNone)
        {
            pass.Fill(place, _look.Ground, PictureRound * zoom);
            return;
        }
        // It fills its place, whose shape is another for each width of a node: what is too much is left out on both sides.
        var (across, down) = _lastUi!.Pictures.SizeOf(picture);
        var (own, wanted) = (part.Width * across / (part.Height * down), place.Width / place.Height);
        if (own > wanted) (part.X, part.Width) = (part.X + part.Width * (1 - wanted / own) / 2, part.Width * wanted / own);
        else (part.Y, part.Height) = (part.Y + part.Height * (1 - own / wanted) / 2, part.Height * own / wanted);
        pass.Picture(picture, place, part, PictureRound * zoom);
    }

    private void DrawRow(OwnPass pass, NodeBox box, int row, bool hasFields)
    {
        var (each, zoom, shades) = (box.Rows[row], Sight.Zoom, _lastUi!.Shades);
        var (middle, letters) = (OnPart(new(0, box.MiddleOf(row))).Y, GraphLook.TextSize * zoom);
        var (left, right) = (OnPart(box.At).X, OnPart(box.End).X);
        if (each.Kind == RowKind.More)
        {
            var isLit = _pointed.Part == GraphPart.More && _pointed.Node == box;
            var words = each.Index > 0 ? Say("more", ("count", each.Index)) : Say("less");
            pass.Say(words, left + GraphLook.WordsInset * zoom, middle, isLit ? shades.Text : shades.Quiet, letters);
            return;
        }
        var socket = box.SocketAt(row)!;
        var dims = box.Fits is { } fits && fits[row] == GraphFit.No;
        if (each.Kind == RowKind.Output) pass.Say(each.Title, right - GraphLook.WordsInset * zoom - pass.WidthOf(each.Title, letters), middle, dims ? shades.Off : shades.Text, letters);
        else pass.Say(each.Title, left + GraphLook.WordsInset * zoom, middle, dims ? shades.Off : each.IsJoined || each.FieldWidth > 0 ? shades.Text : shades.Quiet, letters);
        if (hasFields && each.FieldWidth > 0 && !(_editing?.IsOf(box.Node.Key, socket.Name) ?? false)) DrawField(pass, box, row, socket);
        if (!socket.HasNoSocket) DrawSocket(pass, box, row, socket, each.IsJoined, dims);
    }

    private void DrawSocket(OwnPass pass, NodeBox box, int row, GraphSocket socket, bool isJoined, bool dims)
    {
        const float RingWidth = 2.5f, Grown = 1.25f;
        var isLit = _pointed.Part == GraphPart.Socket && _pointed.Node == box && _pointed.Row == row || _wire.Node == box && _wire.Row == row || box.Fits?[row] == GraphFit.Yes;
        var size = GraphLook.Socket * (isLit ? Grown : 1);
        var place = Seen(box.SocketOf(row) - new Vector2(size / 2), new(size));
        var color = _look.OfType(socket.Type);
        if (dims) color = Color.Mix(_look.Node, color, DimmedSocket);
        var shape = _look.ShapeOf(socket.Type);
        var scale = Sight.Zoom * (isLit ? Grown : 1);
        shape = new() { TopLeft = shape.TopLeft * scale, TopRight = shape.TopRight * scale, BottomRight = shape.BottomRight * scale, BottomLeft = shape.BottomLeft * scale };
        pass.Fill(place, color, shape);
        // What runs goes out of its node here whether something comes after it or not.
        if (isJoined || socket.IsFlow && box.Rows[row].Kind == RowKind.Output) return;
        var ring = RingWidth * Sight.Zoom;
        var inside = new Box { X = place.X + ring, Y = place.Y + ring, Width = place.Width - 2 * ring, Height = place.Height - 2 * ring };
        pass.Fill(inside, _look.Node, new Corners { TopLeft = Inner(shape.TopLeft), TopRight = Inner(shape.TopRight), BottomRight = Inner(shape.BottomRight), BottomLeft = Inner(shape.BottomLeft) });
        float Inner(float round) => MathF.Max(0, round - ring);
    }

    private void DrawField(OwnPass pass, NodeBox box, int row, GraphSocket socket)
    {
        const float WordsInset = 7, IconAt = 11, IconSize = 12, SwatchInset = 4, SwatchRound = 2;
        var (zoom, shades, words) = (Sight.Zoom, _lastUi!.Shades, box.Rows[row].Words);
        var field = FieldOf(box, row);
        var place = Seen(field.At, field.Size);
        var (middle, letters, round) = (place.Y + place.Height / 2, GraphLook.TextSize * zoom, GraphLook.FieldRound * zoom);
        var isLit = _pointed.Part == GraphPart.Field && _pointed.Node == box && _pointed.Row == row;
        var ground = isLit ? Color.Mix(shades.Well, shades.Hover, 0.45f) : shades.Well;
        if (socket.From is not null)
        {
            // It is taken from a value of the whole graph.
            pass.Fill(place, _look.Pill, round);
            pass.Icon(Icons.Sliders, new(place.X + IconAt * zoom, middle), _look.OnHeader, IconSize * zoom);
            pass.Say(words[0], place.X + (IconAt + IconSize) * zoom, middle, _look.OnHeader, letters);
            return;
        }
        switch (socket.Field)
        {
            case GraphNumbers:
                var wide = (place.Width + 2 * zoom) / words.Length;
                for (var part = 0; part < words.Length; part++)
                {
                    var one = place with { X = place.X + part * wide, Width = wide - 2 * zoom };
                    pass.Fill(one, isLit && part == PartOf(box, row, _pointer) ? ground : shades.Well, round);
                    pass.Say(words[part], one.X + (one.Width - pass.WidthOf(words[part], letters)) / 2, middle, shades.Text, letters);
                }
                return;
            case GraphColor color:
                pass.Fill(place, ground, round);
                pass.Fill(new Box { X = place.X + SwatchInset * zoom, Y = place.Y + SwatchInset * zoom, Width = place.Width - 2 * SwatchInset * zoom, Height = place.Height - 2 * SwatchInset * zoom }, color.Value.WithAlpha(1), SwatchRound * zoom);
                return;
            case GraphTick tick:
                pass.Fill(place, tick.Value ? shades.Accent : ground, round);
                if (tick.Value) pass.Icon(Icons.Check, new(place.X + place.Width / 2, middle), shades.OnAccent, IconSize * zoom);
                return;
            case GraphWords:
                pass.Say(words[0], place.X + place.Width - pass.WidthOf(words[0], letters), middle, shades.Quiet, letters);
                return;
        }
        pass.Fill(place, ground, round);
        var icon = (socket.Field as GraphChosen)?.Icon;
        if (icon is not null) pass.Icon(icon, new(place.X + IconAt * zoom, middle), shades.Quiet, IconSize * zoom);
        var ink = socket.Field is GraphChosen { IsMissing: true } ? shades.Fault : shades.Text;
        // Numbers stand at the right, under each other's last places, and words begin at the left.
        var start = socket.Field is GraphNumber ? place.X + place.Width - WordsInset * zoom - pass.WidthOf(words[0], letters) : place.X + (icon is null ? WordsInset : IconAt + IconSize - 3) * zoom;
        pass.Say(words[0], start, middle, ink, letters);
        if (socket.Field is GraphChoice) pass.Icon(Icons.ChevronDown, new(place.X + place.Width - IconAt * zoom, middle), shades.Off, IconSize * zoom);
    }

    // ---- What is in the hand, and the map

    private void DrawHand(OwnPass pass)
    {
        var accent = _look.Theme.Accent;
        switch (_hand)
        {
            case Hand.Wire when _wire.IsArrow: DrawArrowInHand(pass); break;
            case Hand.Wire:
                _inHand.Clear();
                foreach (var end in _wire.Fixed)
                    if (_sheet.Find(end.Node) is { } box && box.RowOf(end.Socket, end.IsOutput) is >= 0 and var row)
                    {
                        var (own, other) = (box.SocketOf(row), _wire.Node is { } target ? target.SocketOf(_wire.Row) : _pointer);
                        var color = _look.OfType(box.SocketAt(row)!.Type);
                        _inHand.Add(end.IsOutput ? new(own, other) : new(other, own), color, color, LitWire);
                    }
                pass.Shade(_inHand);
                break;
            case Hand.Box:
                var (least, most) = (Vector2.Min(_handFrom, _pointer), Vector2.Max(_handFrom, _pointer));
                var area = Seen(least, most - least);
                pass.Fill(area, accent.WithAlpha(0.12f));
                pass.Edge(area, accent);
                break;
            case Hand.CutLine:
                _inHand.Clear();
                var fault = _look.Theme[Look.Ink.Fault];
                _inHand.Add(new(_handFrom, _pointer), fault, fault, WireWidth, Dash);
                pass.Shade(_inHand);
                break;
            case Hand.Nodes:
                var thin = 1 / pass.Scale;
                if (_guides.X is { } across) pass.Fill(new Box { X = (across - Sight.At.X) * Sight.Zoom, Width = thin, Height = pass.Size.Y }, accent.WithAlpha(0.7f));
                if (_guides.Y is { } down) pass.Fill(new Box { Y = (down - Sight.At.Y) * Sight.Zoom, Width = pass.Size.X, Height = thin }, accent.WithAlpha(0.7f));
                break;
        }
    }

    private const float MapWidth = 168, MapHeight = 92, MapMargin = 12, MapInset = 6;

    private bool HasMap => Sight.HasMap && _box.Width > 3 * MapWidth && _box.Height > 3 * MapHeight && _sheet.Nodes.Count > 0 && !IsAllSeen;
    private bool IsAllSeen => _sheet.Bounds() is var (least, most) && least.X >= Sight.At.X && least.Y >= Sight.At.Y && most.X <= SeenEnd.X && most.Y <= SeenEnd.Y;
    private Vector2 MapAt => Size - new Vector2(MapWidth + MapMargin, MapHeight + MapMargin);

    /// <param name="place">On its part of the window.</param>
    private bool IsOnMap(Vector2 place) => HasMap && place.X >= MapAt.X && place.Y >= MapAt.Y && place.X <= MapAt.X + MapWidth && place.Y <= MapAt.Y + MapHeight;

    /// <summary>How the sheet is drawn on the map: what is in its middle, and how much smaller it is.</summary>
    private (Vector2 Middle, float Share) OnMap()
    {
        var (least, most) = _sheet.Bounds();
        // What is in sight is on it too, so that one who went too far finds back.
        (least, most) = (Vector2.Min(least, Sight.At), Vector2.Max(most, SeenEnd));
        var size = most - least;
        return ((least + most) / 2, MathF.Min((MapWidth - 2 * MapInset) / size.X, (MapHeight - 2 * MapInset) / size.Y));
    }

    private void DrawMap(OwnPass pass)
    {
        if (!HasMap) return;
        const float LeastCard = 2;
        var shades = _lastUi!.Shades;
        var whole = new Box { X = MapAt.X, Y = MapAt.Y, Width = MapWidth, Height = MapHeight };
        pass.Fill(whole, shades.Plate, 4);
        var (middle, share) = OnMap();
        var center = MapAt + new Vector2(MapWidth, MapHeight) / 2;
        Box On(Vector2 at, Vector2 size) => new() { X = center.X + (at.X - middle.X) * share, Y = center.Y + (at.Y - middle.Y) * share, Width = MathF.Max(LeastCard, size.X * share), Height = MathF.Max(LeastCard, size.Y * share) };
        foreach (var group in _sheet.Model.Groups) pass.Fill(On(group.At, group.Size), (group.Tint ?? _look.Group).WithAlpha(GroupEdge));
        foreach (var box in _sheet.Nodes)
            pass.Fill(On(box.At, box.Size), _picked.Contains(box.Node.Key) ? shades.Accent : box.IsWrong ? shades.Fault : shades.Off);
        pass.Cut(whole);
        pass.Edge(On(Sight.At, Size / Sight.Zoom), shades.Text);
        pass.EndCut();
        pass.Edge(whole, shades.Line, 1, 4);
    }
}
