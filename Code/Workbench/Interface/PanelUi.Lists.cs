// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.RendererCore.UI;

namespace Fluxion.Workbench.Interface;

public sealed unsafe partial class PanelUi
{
    /// <summary>The parts that scroll, the inner ones after those they are in.</summary>
    private readonly List<ulong> _scrolls = [];

    /// <summary>What a long list was drawn as, to see afterwards whether that was enough.</summary>
    private readonly record struct DrawnList(ulong Id, int First, int End, int Rows, int Across, float RowHeight, float TileWidth, int Gap);
    private readonly List<DrawnList> _lists = [];
    /// <summary>A row that is to be brought in sight as soon as its list is there.</summary>
    private (string Id, int Index, float Height, ulong Scope)? _wanted;

    /// <summary>Looks after a frame was laid out whether the long lists showed all that is in sight now: they go by the size
    /// they had before, which is another when they are new or their room has changed.</summary>
    /// <returns>Whether the frame is to be laid out again.</returns>
    internal bool ListsAreShort()
    {
        if (_wanted is { } wanted)
        {
            _wanted = null;
            _scope = wanted.Scope;
            if (Raw.ScrollOf(_text[IdOf(wanted.Id)], out _)) Reveal(wanted.Id, wanted.Index, wanted.Height);
            _wanted = null;
            _scope = FirstScope;
        }
        foreach (var list in _lists)
        {
            if (!Raw.ScrollOf(_text[list.Id], out var scroll)) continue;
            var (top, bottom) = (scroll.Position.Y / Scale, (scroll.Position.Y + scroll.Viewport.Height) / Scale);
            if (top < list.First * list.RowHeight || list.End < list.Rows && bottom > list.End * list.RowHeight) return true;
            if (list.TileWidth > 0 && AcrossIn(BoxOf(list.Id)?.Width ?? 0, list.TileWidth, list.Gap) != list.Across) return true;
        }
        return _again;
    }

    /// <summary>How many tiles stand beside each other in a width.</summary>
    private static int AcrossIn(float room, float tile, int gap) => Math.Max(1, (int)((room + gap) / (tile + gap)));

    /// <summary>A part whose things go below each other and scroll where there is no room for all.</summary>
    /// <param name="across">It scrolls sideways too.</param>
    public Part Scroll(string id, int padding = 0, int gap = 0, bool across = false)
    {
        var number = IdOf(id);
        _scrolls.Add(number);
        return Opened(new Declaration
        {
            Id = Name(number), Direction = Direction.TopToBottom, Width = Sizing.Grow(), Height = Sizing.Grow(), Padding = Padding.All((ushort)padding), Gap = (ushort)gap,
            Clip = new Clip { Vertical = true, Horizontal = true, ScrollY = true, ScrollX = across, NoDragScroll = true, Scrollbar = _scrollbar },
        });
    }

    /// <summary>The numbers of those rows of a long list that are in sight; the rest is only room. All rows are as high.
    /// <code>foreach (var index in ui.Rows("all", things.Count)) using (ui.TreeRow(…)) { }</code></summary>
    public RowList Rows(string id, int count, float height = 0, int gap = 0) => new(this, id, count, height > 0 ? height : Shades.RowHeight, 1, gap, 0);

    /// <summary>The same for tiles, as many beside each other as fit.</summary>
    /// <param name="width">How wide a tile is.</param>
    /// <param name="height">How high one is, with its name.</param>
    public RowList Tiles(string id, int count, float width = 104, float height = 0, int gap = 10) =>
        new(this, id, count, height > 0 ? height : MathF.Round(width * 0.8f) + 22, TilesAcross(id, width, gap), gap, gap, width);

    /// <summary>How many such tiles stand beside each other, which the keys go by.</summary>
    public int TilesAcross(string id, float width = 104, int gap = 10) => AcrossIn(BoxOf(IdOf(id))?.Width ?? Room.X, width, gap);

    /// <summary>Scrolls a list so that a row of it is in sight, once it is there where it was not drawn yet.</summary>
    public void Reveal(string id, int index, float height = 0)
    {
        height = height > 0 ? height : Shades.RowHeight;
        if (!Raw.ScrollOf(_text[IdOf(id)], out var scroll))
        {
            _wanted = (id, index, height, _scope);
            return;
        }
        var (top, bottom, seen) = (index * height * Scale, (index + 1) * height * Scale, scroll.Viewport.Height);
        // A list that has just grown scrolls no further than it was long: once more when it is laid out.
        if (bottom > scroll.Content.Height) _wanted = (id, index, height, _scope);
        if (top < scroll.Position.Y) Raw.ScrollTo(_text[IdOf(id)], 0, top);
        else if (bottom > scroll.Position.Y + seen) Raw.ScrollTo(_text[IdOf(id)], 0, bottom - seen);
        Again();
    }

    /// <summary>Scrolls a part as far as is needed for something in it to be seen.</summary>
    /// <returns>Whether both are there already.</returns>
    public bool Reveal(string scroll, string id) => ShowIn(IdOf(scroll), IdOf(id));

    /// <param name="shown">Its number (<see cref="NumberOf"/>), where it stands in another scope.</param>
    public bool Reveal(string scroll, ulong shown) => ShowIn(IdOf(scroll), shown);
    /// <summary>What tells an item of here from all others of the window.</summary>
    public ulong NumberOf(string id) => IdOf(id);
    /// <summary>The same for the line of a field (<see cref="Field"/>), by its name.</summary>
    public ulong NumberOfField(string name) => Sub(IdOf(name), FieldLine);

    /// <summary>What on a page of the settings is to be looked at, and where a part of the page said that it stands.</summary>
    internal string? Sought
    {
        get;
        set
        {
            if (value is not null) SoughtAt = null;
            field = value;
        }
    }
    internal ulong? SoughtAt { get; private set; }

    /// <summary>A row of a part of a settings page for something that may be what is looked for there, as the plugin somebody was led to: that
    /// one is marked and brought in sight.</summary>
    /// <param name="what">What it is of, by its id.</param>
    public Part SoughtRow(string what, int gap = 6, int padding = 0)
    {
        var (number, isIt) = (IdOf(what), what == Sought);
        if (isIt) SoughtAt = number;
        return Opened(new Declaration { Id = Name(number), Width = Sizing.Grow(), Gap = (ushort)gap, Padding = Padding.All((ushort)padding), AlignY = AlignY.CenterY, CornerRadius = Corners.All(Shades.SmallRound), BackgroundColor = Of(isIt ? Shades.Raised : default) });
    }

    private bool ShowIn(ulong scroll, ulong shown)
    {
        const float Beside = 4;
        if (BoxOf(scroll) is not { } room || BoxOf(shown) is not { } box) return false;
        var (above, below) = (box.Y - room.Y - Beside, box.Y + box.Height - (room.Y + room.Height - Beside));
        if (above >= 0 && below <= 0) return true;
        Raw.ScrollBy(_text[scroll], 0, (above < 0 ? above : below) * Scale);
        Again();
        return true;
    }

    private readonly List<ulong> _wheeled = [];
    private (ulong Id, float Notches) _turned;

    /// <summary>Has the wheel turn a thing in place of the list that it is in: how far it was turned up over it since the last frame, in notches.</summary>
    public float WheelOver(string id)
    {
        var number = IdOf(id);
        _wheeled.Add(number);
        return _turned.Id == number ? _turned.Notches : 0;
    }

    /// <summary>Turns what takes the wheel for itself. True where such a thing is under the pointer.</summary>
    internal bool TurnWheel(float notches)
    {
        foreach (var id in _wheeled)
            if (Raw.IsPointerWithin(_text[id]))
            {
                _turned = (id, _turned.Id == id ? _turned.Notches + notches : notches);
                return true;
            }
        return false;
    }

    /// <summary>Scrolls what is under the pointer. True where something could move.</summary>
    internal bool Wheel(Vector2 pixels)
    {
        for (var index = _scrolls.Count - 1; index >= 0; index--)
        {
            var name = _text[_scrolls[index]];
            if (!Raw.IsPointerWithin(name) || !Raw.ScrollOf(name, out var scroll)) continue;
            if ((!scroll.ScrollY || scroll.Content.Height <= scroll.Viewport.Height) && (!scroll.ScrollX || scroll.Content.Width <= scroll.Viewport.Width)) continue;
            Raw.ScrollBy(name, pixels.X, pixels.Y);
            return true;
        }
        return false;
    }

    /// <summary>Goes through the rows of a list that are in sight, and holds the list open for them.</summary>
    public ref struct RowList
    {
        private const int Spare = 2;

        private readonly PanelUi _ui;
        private readonly Part _list;
        private readonly int _count, _across, _rowEnd, _sideGap;
        private readonly float _height;
        private int _index;
        private bool _inRow;

        internal RowList(PanelUi ui, string id, int count, float height, int across, int gap, int sideGap, float tileWidth = 0)
        {
            (_ui, _count, _across, _height, _sideGap) = (ui, count, across, height + gap, sideGap);
            var rows = (count + across - 1) / across;
            var (first, seen) = (0, ui.WindowSize.Y);
            if (ui.Raw.ScrollOf(ui._text[ui.IdOf(id)], out var scroll)) (first, seen) = ((int)(scroll.Position.Y / ui.Scale / _height), scroll.Viewport.Height / ui.Scale);
            first = Math.Clamp(first, 0, Math.Max(0, rows - 1));
            _rowEnd = Math.Min(rows, first + (int)MathF.Ceiling(seen / _height) + Spare);
            ui._lists.Add(new(ui.IdOf(id), first, _rowEnd, rows, across, _height, tileWidth, sideGap));
            _list = ui.Scroll(id);
            Room(first);
            _index = first * across - 1;
        }

        private readonly void Room(int rows)
        {
            if (rows > 0) _ui.Raw.Empty(new Declaration { Width = Sizing.Fixed(1), Height = Sizing.Fixed(rows * _height) });
        }

        public readonly RowList GetEnumerator() => this;
        public readonly int Current => _index;

        public bool MoveNext()
        {
            _index++;
            if (_index < _count && _index < _rowEnd * _across)
            {
                if (_across == 1) return true;
                if (_index % _across != 0) return true;
                if (_inRow) _ui.Close();
                _ui.Open(new Declaration { Width = Sizing.Grow(), Height = Sizing.Fixed(_height), Gap = (ushort)_sideGap });
                return _inRow = true;
            }
            if (_inRow) _ui.Close();
            _inRow = false;
            Room((_count + _across - 1) / _across - _rowEnd);
            return false;
        }

        public readonly void Dispose() => _list.Dispose();
    }

    // ---- Dragging things

    private const float CarryStart = 5;
    /// <summary>What would take the thing that is carried, to be marked in the next frame.</summary>
    private ulong _dropTarget;
    private ulong _dropFound;

    /// <summary>Lets a thing that was just drawn be dragged away.</summary>
    /// <param name="payload">What is carried; made only when it is.</param>
    public void Drags(string id, Func<object> payload, string label, string? icon = null)
    {
        var number = IdOf(id);
        if (_input.Pressed && IsOver(number)) _held = number;
        if (!IsHeld(number) || !PointerDown || Drag.Payload is not null || Vector2.Distance(Pointer, _heldAt) < CarryStart) return;
        Drag.Start(payload(), label, icon);
        _held = 0;
        Again();
    }

    /// <summary>Takes a thing that is dropped on one that was just drawn, a field, a row, a tile or a part with an id.</summary>
    /// <param name="takes">Whether this one is wanted; all of the type are where it is left out.</param>
    /// <returns>Whether it was dropped here now.</returns>
    public bool Drops<T>(string id, out T dropped, Func<T, bool>? takes = null) where T : notnull
    {
        dropped = default!;
        var number = IdOf(id);
        if (Drag.Payload is not T payload || !IsWithin(number) || takes?.Invoke(payload) == false) return false;
        if (!PointerReleased)
        {
            _dropFound = number;
            return false;
        }
        dropped = payload;
        Drag.Take();
        Again();
        return true;
    }

    /// <summary>A part that things can be dropped on, as a whole view. It takes the room there is, whatever is in it, so that a picture drawn as large as
    /// it was does not keep it so.</summary>
    public Part DropArea(string id)
    {
        var number = IdOf(id);
        return Opened(new Declaration
        {
            Id = Name(number), Direction = Direction.TopToBottom, Width = Sizing.Grow(), Height = Sizing.Grow(), Border = _dropTarget == number ? new Border { Color = Of(Shades.Accent), Width = Padding.All(2) } : default,
            Clip = new Clip { Horizontal = true, Vertical = true, NoDragScroll = true },
        });
    }

    private void EndDrag()
    {
        if (_dropFound != _dropTarget) Again();
        (_dropTarget, _dropFound) = (_dropFound, 0);
        Drag.IsTaken = _dropTarget != 0;
        if (Drag.Payload is null) return;
        if (PointerReleased || !PointerDown) Again();
        if (PointerReleased || !PointerDown) Drag.Cancel();
    }

    /// <summary>What is carried, beside the pointer.</summary>
    internal void DrawCarried()
    {
        if (Drag.Payload is null) return;
        var place = new Floating { Attach = Attach.Root, Offset = Pointer + new Vector2(14, 12), ZIndex = Layer.Dragged };
        using (Opened(new Declaration
        {
            Floating = &place, Height = Sizing.Fixed(26), Padding = Padding.Xy(8, 0), Gap = 6, AlignY = AlignY.CenterY, CornerRadius = Corners.All(Shades.FieldRound), BackgroundColor = Of(Shades.Menu), Passthrough = true,
            Border = new Border { Color = Of(Drag.IsTaken ? Shades.Accent : Shades.Line), Width = Padding.All(1) },
        }))
        {
            if (Drag.Icon is not null) Icon(Drag.Icon);
            Say(Drag.Label, Shades.Text, PlainFont, TextSize);
        }
    }

    // ---- Hints

    private const double TipAfter = 0.5;
    private const float TipWidth = 360, MostTipped = 220;
    private ulong _tip;
    private double _tipSince;
    private string? _tipWords;

    /// <summary>Says what a thing just drawn is for, once the pointer rests on it.</summary>
    public void Tip(string id, string words) => TipOf(IdOf(id), words);

    /// <param name="has">The words that it has itself, which are not said twice.</param>
    internal void TipOf(ulong id, string? words, string? has = null)
    {
        if (words == has || IsBehind) return;
        if (string.IsNullOrEmpty(words) || !IsOver(id) || PointerDown || _popup != 0 || IsMenuOpen) return;
        if (_tip != id) (_tip, _tipSince) = (id, Now);
        _tipWords = words;
    }

    internal bool HasTip => _tip != 0;

    /// <summary>What is drawn now is behind a question or a list, which the pointer is for: it says nothing.</summary>
    internal bool IsBehind { get; set; }

    /// <summary>The hint for what the pointer rests on, over all else.</summary>
    internal void DrawTip()
    {
        if (_tipWords is not { } words)
        {
            _tip = 0;
            return;
        }
        _tipWords = null;
        if (Now - _tipSince < TipAfter)
        {
            Wake(TipAfter - (Now - _tipSince) + 0.01);
            return;
        }
        // What is as high as a few lines, as a tile with its name, is not to be covered: the tip stands under it.
        var from = BoxOf(_tip) is { } box && box.Height > Shades.RowHeight * 2 && box.Height < MostTipped ? new Vector2(box.X, box.Y + box.Height + 4) : Pointer + new Vector2(0, 20);
        var place = new Floating { Attach = Attach.Root, Offset = from, ZIndex = Layer.Toast, KeepOnScreen = true };
        using (Opened(new Declaration
        {
            Floating = &place, Width = Sizing.Fit(0, TipWidth), Padding = Padding.Xy(9, 5), CornerRadius = Corners.All(Shades.FieldRound), BackgroundColor = Of(Shades.Menu), Passthrough = true,
            Border = new Border { Color = Of(Shades.Line), Width = Padding.All(1) }, Shadow = new Shadow { Color = Of(Shades.Shadow), Blur = 12, Offset = new Vector2(0, 3) },
        })) Raw.Text(_text[words], new TextStyle { Color = Of(Shades.Text), FontSize = (ushort)TextSize });
    }
}
