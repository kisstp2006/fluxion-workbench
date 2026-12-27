// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Core.Graphics;
using Fluxion.RendererCore.UI;

namespace Fluxion.Workbench.Interface;

/// <summary>How the row of a field is marked.</summary>
public readonly record struct FieldLook
{
    /// <summary>Its value is another than it comes with: a dot stands behind the name. A click on that asks for a reset.</summary>
    public bool Changed { get; init; }
    /// <summary>A bar at its left in this colour, as for what differs from a prefab.</summary>
    public Color? Mark { get; init; }
    public string? Tip { get; init; }
    /// <summary>Several fields stand beside each other in it: in a narrow panel they get more of the room.</summary>
    public bool Several { get; init; }
    /// <summary>How deep it lies in others.</summary>
    public int Depth { get; init; }
    /// <summary>Its name stands above its value and not beside it, as one that is long.</summary>
    public bool IsAbove { get; init; }
}

/// <summary>How a row of a tree is.</summary>
public readonly record struct TreeLook
{
    public int Depth { get; init; }
    public bool HasChildren { get; init; }
    public bool IsOpen { get; init; }
    public bool IsPicked { get; init; }
    public string? Icon { get; init; }
    public Color? IconColor { get; init; }
    /// <summary>The colour of its name; that of ordinary words where it is left out.</summary>
    public Color? Color { get; init; }
    /// <summary>It is there but not seen, as what is hidden.</summary>
    public bool IsDim { get; init; }
    /// <summary>Its name stands in slanted letters, as that of something of another origin than those beside it.</summary>
    public bool IsSlanted { get; init; }
}

/// <summary>A row that is open for more at its end, and what was done with it.</summary>
public readonly struct RowPart(Part part, bool clicked, bool toggled, bool doubleClicked, bool rightClicked, bool isPointedAt) : IDisposable
{
    public bool Clicked { get; } = clicked;
    /// <summary>Its arrow was clicked.</summary>
    public bool Toggled { get; } = toggled;
    public bool DoubleClicked { get; } = doubleClicked;
    public bool RightClicked { get; } = rightClicked;
    /// <summary>The pointer is over it, for icons that show only then.</summary>
    public bool IsPointedAt { get; } = isPointedAt;

    public void Dispose() => part.Dispose();
}

/// <summary>A card with a head that folds, open for its rows where <see cref="IsOpen"/>.</summary>
public readonly struct SectionPart(Part part, bool isOpen, bool switched, bool wantsMenu) : IDisposable
{
    public bool IsOpen { get; } = isOpen;
    /// <summary>Its switch was clicked.</summary>
    public bool Switched { get; } = switched;
    /// <summary>The three dots were clicked, or the head with the right button.</summary>
    public bool WantsMenu { get; } = wantsMenu;

    public void Dispose() => part.Dispose();
}

public sealed unsafe partial class PanelUi
{
    /// <summary>How much of a row the names take: more where a longer one is there, as in some languages, but never more than the most.</summary>
    private const float NameShare = 0.4f, MostNameShare = 0.52f, NarrowNameShare = 0.25f, NarrowPanel = 320, NarrowTree = 240;
    /// <summary>What a row leaves free at both sides, with the card it stands in, and what the dot of a changed one takes.</summary>
    private const float BesideRow = 34, DotRoom = 16;
    private float FieldRowHeight => Shades.RowHeight + 2;
    private float SectionHeadHeight => Shades.RowHeight + 4;
    private int Indent => Shades.Indent;
    /// <summary>What a field's line is called below its name, which its value may be called too.</summary>
    internal const uint FieldLine = 6;

    private readonly Dictionary<ulong, bool> _folds = [];
    /// <summary>How wide the longest name of a field was in each panel, so that all its fields begin at one line.</summary>
    private readonly Dictionary<ulong, float> _longestNames = [];
    private ulong _panel;
    /// <summary>What stays free between the longest name and its field.</summary>
    private const float AfterName = 8;

    /// <summary>What is drawn from here on is in this panel.</summary>
    internal void EnterPanel(ulong panel) => _panel = panel;

    /// <summary>The part of a row that the names of the panel take.</summary>
    private float ShareOfNames(string name, FieldLook look)
    {
        if (Faces.Length == 0 || Room.X <= BesideRow) return NameShare;
        var wide = WidthOf(name) + AfterName + (look.Changed ? DotRoom : 0) + look.Depth * Indent;
        var longest = _longestNames.GetValueOrDefault(_panel);
        if (wide > longest)
        {
            _longestNames[_panel] = longest = wide;
            Again();
        }
        // Several numbers need the room more than the short names they have; a longer one is whole all the same.
        return look.Several ? Math.Clamp(wide / (Room.X - BesideRow), Room.X < NarrowPanel ? NarrowNameShare : NameShare, MostNameShare) : Math.Clamp(longest / (Room.X - BesideRow), NameShare, MostNameShare);
    }

    /// <summary>The dot of the last field's row was clicked: it is to have the value it comes with.</summary>
    public bool WantsReset { get; private set; }

    /// <summary>A row with a name and room for a field: <c>using (ui.Field("Reach")) ui.Number("reach", ref reach);</c>.</summary>
    public Part Field(string name, FieldLook look = default)
    {
        var number = Sub(IdOf(name), FieldLine);
        var row = Opened(new Declaration
        {
            Id = Name(number), Width = Sizing.Grow(), Height = Sizing.Fit(FieldRowHeight), Padding = new Padding { Left = (ushort)(10 + look.Depth * Indent), Right = 8, Top = 1, Bottom = (ushort)(look.IsAbove ? 5 : 1) }, AlignY = (byte)(look.IsAbove ? AlignY.Top : AlignY.CenterY),
            Direction = (byte)(look.IsAbove ? Direction.TopToBottom : 0),
        });
        if (look.Mark is { } mark) MarkAtLeft(mark);
        var words = Sub(number, 1);
        WantsReset = false;
        using (Opened(new Declaration { Id = Name(words), Width = look.IsAbove ? Sizing.Grow() : Sizing.Percent(ShareOfNames(name, look)), Gap = 5, AlignY = AlignY.CenterY, Clip = new Clip { Horizontal = true, NoDragScroll = true } }))
        {
            if (look.IsAbove) Fitting(name, Shades.Quiet);
            else Say(name, Shades.Quiet, PlainFont, TextSize);
            if (look.Changed) Dot(number);
        }
        TipOf(words, IsCut(words, name, look.Changed) ? look.Tip is { Length: > 0 } tip ? $"{name}\n{tip}" : name : look.Tip);
        Open(new Declaration { Width = Sizing.Grow(), Gap = 4, AlignY = AlignY.CenterY });
        return row;
    }

    /// <summary>Whether a name has less room than it needs.</summary>
    private bool IsCut(ulong place, string name, bool hasDot) => IsOver(place) && BoxOf(place) is { } box && WidthOf(name) + (hasDot ? DotRoom : 0) > box.Width + 1;

    private void MarkAtLeft(Color mark)
    {
        var place = new Floating { Attach = Attach.Parent, Offset = new Vector2(0, 3), Clip = FloatClip.LikeChildren };
        Raw.Empty(new Declaration { Width = Sizing.Fixed(3), Height = Sizing.Fixed(20), BackgroundColor = Of(mark), Floating = &place, Passthrough = true });
    }

    /// <summary>Says that a field has another value than it comes with; a click asks for a reset.</summary>
    private void Dot(ulong field)
    {
        var dot = Sub(field, 2);
        WantsReset = Clicks(dot);
        using (Opened(new Declaration { Id = Name(dot), Width = Sizing.Fixed(11), Height = Sizing.Fixed(16), AlignX = AlignX.CenterX, AlignY = AlignY.CenterY, Capture = true, Cursor = Cursor.PointingHand })) Spot(IsOver(dot) ? Shades.Accent : Shades.Text, 5);
    }

    /// <summary>A card with a head: <c>using var place = ui.Section("place", "Place", Icons.Move); if (place.IsOpen) …</c>.</summary>
    /// <param name="note">A few quiet words behind the title, as how much of it is not as usual.</param>
    public SectionPart Section(string id, string title, string? icon = null, bool opens = true, bool menu = true, string? note = null)
    {
        var on = false;
        return Section(id, title, icon, ref on, false, opens, menu, note);
    }

    /// <summary>The same with a switch in its head, for what can be off.</summary>
    public SectionPart Section(string id, string title, string? icon, ref bool on, bool opens = true, bool menu = true) => Section(id, title, icon, ref on, true, opens, menu);

    private SectionPart Section(string id, string title, string? icon, ref bool on, bool hasSwitch, bool opens, bool menu, string? note = null)
    {
        var number = IdOf(id);
        var isOpen = _folds.GetValueOrDefault(number, opens);
        if (Clicks(number)) _folds[number] = isOpen = !isOpen;
        var (switched, wantsMenu) = (false, _input.RightPressed && IsWithin(number));
        var outer = Inset(8, 0, 8, 8);
        Open(new Declaration { Direction = Direction.TopToBottom, Width = Sizing.Grow(), BackgroundColor = Of(Shades.Card), CornerRadius = Corners.All(Shades.Round), Border = EdgeOf(true, Shades.Edges ? Shades.Line : null) });
        using (Opened(new Declaration
        {
            Id = Name(number), Width = Sizing.Grow(), Height = Sizing.Fixed(SectionHeadHeight), Padding = Padding.Xy(8, 0), Gap = 7, AlignY = AlignY.CenterY, Capture = true, BackgroundColor = Of(IsWithin(number) ? Color.Mix(Shades.CardHead, Shades.Hover, 0.5f) : Shades.CardHead),
            CornerRadius = isOpen ? new Corners { TopLeft = Shades.Round, TopRight = Shades.Round } : Corners.All(Shades.Round),
        }))
        {
            Icon(isOpen ? Icons.ChevronDown : Icons.ChevronRight, Shades.Quiet);
            if (icon is not null) Icon(icon, Shades.Accent);
            Fitting(title, strong: true);
            if (note is not null) Quiet(note);
            if (hasSwitch) switched = Switch(Sub(number, 1), ref on, false, true);
            if (menu) wantsMenu |= Mark(Sub(number, 2), Icons.MenuVertical, null, null);
        }
        if (isOpen) Open(new Declaration { Direction = Direction.TopToBottom, Width = Sizing.Grow(), Padding = Padding.Xy(0, 4) });
        return new(outer, isOpen, switched, wantsMenu);
    }

    /// <summary>Has a <see cref="Section(string, string, string?, bool, bool, string?)"/> or a <see cref="Fold(string, string, bool)"/> of here be open, so that something in it can be seen.</summary>
    public void Unfold(string id) => _folds[IdOf(id)] = true;

    /// <summary>A line that folds what is under it, as "More (7)". True while that is open.</summary>
    public bool Fold(string id, string words, bool opens = false) => Fold(id, words, default, opens);

    /// <summary>The same for a field of several lines, as a list: it can have the dot of what differs, the mark at its left and a tip.</summary>
    public bool Fold(string id, string words, FieldLook look, bool opens = false)
    {
        var number = IdOf(id);
        var isOpen = _folds.GetValueOrDefault(number, opens);
        if (Clicks(number)) _folds[number] = isOpen = !isOpen;
        using (Opened(new Declaration { Id = Name(number), Width = Sizing.Grow(), Height = Sizing.Fixed(FieldRowHeight), Padding = Padding.Xy(10, 0), Gap = 0, AlignY = AlignY.CenterY, Capture = true }))
        {
            if (look.Mark is { } mark) MarkAtLeft(mark);
            Icon(isOpen ? Icons.ChevronDown : Icons.ChevronRight);
            Say(words, IsOver(number) ? Shades.Text : Shades.Quiet, PlainFont, TextSize);
            WantsReset = false;
            if (look.Changed)
            {
                Space(5);
                Dot(number);
            }
        }
        TipOf(number, look.Tip);
        return isOpen;
    }

    // ---- Rows of lists and trees

    /// <summary>A row of a list, open for what stands in it.</summary>
    public RowPart ListRow(string id, bool picked = false, float height = 0, int padding = 8, int gap = 6) => RowOf(IdOf(id), picked, height, padding, gap, false);

    private RowPart RowOf(ulong number, bool picked, float height, int left, int gap, bool toggled)
    {
        height = height > 0 ? height : Shades.RowHeight;
        var (isPointedAt, clicked) = (IsWithin(number) && Drag.Payload is null && _popup == 0, Clicks(number));
        var isTarget = _dropTarget == number;
        var row = Opened(new Declaration
        {
            Id = Name(number), Width = Sizing.Grow(), Height = Sizing.Fixed(height), Padding = new Padding { Left = (ushort)left, Right = 8 }, Gap = (ushort)gap, AlignY = AlignY.CenterY, Capture = true, Clip = new Clip { Horizontal = true, NoDragScroll = true },
            BackgroundColor = Of(picked ? Shades.Picked : isPointedAt ? Shades.Hover : default), Border = isTarget ? new Border { Color = Of(Shades.Accent), Width = Padding.All(1) } : default,
        });
        if (picked) PickedEdge(height);
        return new(row, clicked, toggled, _input.DoubleClicked && IsOver(number), _input.RightPressed && IsWithin(number), isPointedAt);
    }

    private unsafe void PickedEdge(float height)
    {
        var place = new Floating { Attach = Attach.Parent, Clip = FloatClip.LikeChildren };
        Raw.Empty(new Declaration { Width = Sizing.Fixed(2), Height = Sizing.Fixed(height), BackgroundColor = Of(Shades.Accent), Floating = &place, Passthrough = true });
    }

    /// <summary>A row of a tree. What is drawn while it is open stands at its right end.</summary>
    public RowPart TreeRow(string id, string name, TreeLook look = default)
    {
        var number = IdOf(id);
        var toggled = look.HasChildren && Clicks(Sub(number, 1));
        // In a narrow tree the signs at the right stand closer, for the name to have the room.
        var row = RowOf(number, look.IsPicked, 0, 8 + look.Depth * Indent, Room.X < NarrowTree ? 4 : 6, toggled);
        if (look.HasChildren)
            using (Opened(new Declaration { Id = Name(Sub(number, 1)), Capture = true })) Icon(look.IsOpen ? Icons.ChevronDown : Icons.ChevronRight, Shades.Off, 12);
        else Space(12);
        if (look.Icon is not null) Icon(look.Icon, look.IsDim ? Shades.Off : look.IconColor);
        Fitting(name, look.IsDim ? Shades.Off : look.Color ?? Shades.Text, slanted: look.IsSlanted);
        return row;
    }

    // ---- Tiles

    /// <summary>A box that is pressed as a whole, for a few big choices: what is drawn in it stands side by side, or one below
    /// the other.</summary>
    /// <param name="fill">Its ground; that of a card where it is null.</param>
    public RowPart Card(string id, float width, float height = 0, int gap = 0, int padding = 0, bool isColumn = false, bool picked = false, Color? fill = null)
    {
        var number = IdOf(id);
        var clicked = Clicks(number);
        var isPointedAt = IsWithin(number) && Drag.Payload is null;
        var ground = fill ?? Shades.Card;
        var card = Opened(new Declaration
        {
            Id = Name(number), Width = Sizing.Fixed(width), Height = height > 0 ? Sizing.Fixed(height) : Sizing.Fit(), Direction = isColumn ? (byte)Direction.TopToBottom : (byte)Direction.LeftToRight, Gap = (ushort)gap, Padding = Padding.All((ushort)padding),
            AlignY = isColumn ? (byte)AlignY.Top : (byte)AlignY.CenterY, Capture = true, CornerRadius = Corners.All(Shades.Round), BackgroundColor = Of(isPointedAt && ground.A > 0 ? Color.Mix(ground, Shades.Hover, 0.6f) : ground),
            Border = picked ? new Border { Color = Of(Shades.Accent), Width = Padding.All(2) } : default,
        });
        return new(card, clicked, false, _input.DoubleClicked && IsOver(number), _input.RightPressed && IsWithin(number), isPointedAt);
    }

    /// <summary>A picture with a name under it, as of a file.</summary>
    /// <param name="picture">What it shows; its icon where there is none.</param>
    /// <param name="family">The colour of the stripe under the picture, which says what kind it is.</param>
    /// <param name="mark">An icon in the picture's corner, for what is to be told from others of its kind.</param>
    public RowPart Tile(string id, string name, PictureId picture = default, string? icon = null, Color? family = null, bool picked = false, float width = 104, string? mark = null)
    {
        var number = IdOf(id);
        var clicked = Clicks(number);
        var isPointedAt = IsWithin(number) && Drag.Payload is null;
        var height = MathF.Round(width * 0.8f);
        var tile = Opened(new Declaration { Id = Name(number), Width = Sizing.Fixed(width), Direction = Direction.TopToBottom, Gap = 4, Capture = true });
        using (Opened(new Declaration
        {
            Width = Sizing.Grow(), Height = Sizing.Fixed(height), CornerRadius = Corners.All(4), BackgroundColor = Of(isPointedAt ? Color.Mix(Shades.Well, Shades.Hover, 0.6f) : Shades.Well), AlignX = AlignX.CenterX, AlignY = AlignY.CenterY,
            Border = picked || _dropTarget == number ? new Border { Color = Of(Shades.Accent), Width = Padding.All(2) } : default,
        }))
        {
            if (!picture.IsNone) Paint(picture, 4);
            else if (icon is not null) Icon(icon, Shades.Quiet, (int)(width * 0.38f));
            FamilyStripe(family ?? Shades.Off, width, height);
            if (mark is not null) CornerMark(mark, family ?? Shades.Off, width, height);
        }
        Fitting(name, centred: true);
        return new(tile, clicked, false, _input.DoubleClicked && IsOver(number), _input.RightPressed && IsWithin(number), isPointedAt);
    }

    private unsafe void FamilyStripe(Color color, float width, float height)
    {
        var place = new Floating { Attach = Attach.Parent, Offset = new Vector2(0, height - 3), Clip = FloatClip.LikeChildren };
        Raw.Empty(new Declaration { Width = Sizing.Fixed(width), Height = Sizing.Fixed(3), CornerRadius = new Corners { BottomLeft = 3, BottomRight = 3 }, BackgroundColor = Of(color), Floating = &place, Passthrough = true });
    }

    private unsafe void CornerMark(string icon, Color color, float width, float height)
    {
        const int Side = 20, Beside = 4, Stripe = 3, Drawn = 14;
        var place = new Floating { Attach = Attach.Parent, Offset = new Vector2(width - Side - Beside, height - Side - Beside - Stripe), Clip = FloatClip.LikeChildren };
        using (Opened(new Declaration { Width = Sizing.Fixed(Side), Height = Sizing.Fixed(Side), AlignX = AlignX.CenterX, AlignY = AlignY.CenterY, CornerRadius = Corners.All(4), BackgroundColor = Of(Shades.Panel), Floating = &place, Passthrough = true }))
            Icon(icon, color, Drawn);
    }
}
