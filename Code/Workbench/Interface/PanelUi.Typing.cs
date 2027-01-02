// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text;
using Fluxion.RendererCore.UI;

namespace Fluxion.Workbench.Interface;

/// <summary>How a field for words is.</summary>
public readonly record struct TextLook
{
    /// <summary>What stands in it, faint, while it is empty.</summary>
    public string? Hint { get; init; }
    public string? Icon { get; init; }
    /// <summary>What stands at its end, faint, such as a unit.</summary>
    public string? Unit { get; init; }
    /// <summary>It changes with every letter, not only once it is left.</summary>
    public bool AtOnce { get; init; }
    /// <summary>The things it is of have different words: it shows a dash until something is typed.</summary>
    public bool Mixed { get; init; }
    public bool ReadOnly { get; init; }
    public bool Strong { get; init; }
    /// <summary>It is shown as wrong.</summary>
    public bool Wrong { get; init; }
    /// <summary>Its width; 0 takes the room there is.</summary>
    public float Width { get; init; }
    public float Height { get; init; }
    /// <summary>It has several lines, as high as <see cref="Height"/>.</summary>
    public bool Lines { get; init; }
}

public sealed unsafe partial class PanelUi
{
    private float FieldHeight => Shades.FieldHeight;
    /// <summary>What a field shows whose things differ.</summary>
    public const string MixedMark = "—";
    private const uint InputPart = 1;

    /// <summary>The field that is typed in; 0 for none.</summary>
    private ulong _typing;
    private bool _typingSeen;
    /// <summary>What a field is to begin with, put in once it was laid out.</summary>
    private string? _fill;
    private bool _fillAtEnd;

    /// <summary>Whether a field is typed in, so that letters are no shortcuts.</summary>
    public bool IsTyping => _typing != 0 || CodeAtKeys is not null || Raw.FocusedEdit(out _);
    /// <summary>Whether the pointer is in the field that is typed in.</summary>
    internal bool IsTypingAt() => IsWithin(CodeAtKeys is null ? _typing : _codeField);
    internal bool TypesLines { get; private set; }

    /// <summary>A field for words.</summary>
    /// <returns>Whether they changed: once the field is left or Enter is pressed, or with each letter where
    /// <see cref="TextLook.AtOnce"/> says so. Escape puts back what stood there.</returns>
    public bool TextField(string id, ref string words, TextLook look = default)
    {
        var number = IdOf(id);
        var (isTyping, height) = (_typing == number, look.Height > 0 ? look.Height : FieldHeight);
        if (!isTyping && !look.ReadOnly && WantsTyping(number)) isTyping = StartTyping(number, look.Mixed ? "" : words);
        using var box = FieldBox(number, isTyping, look.Width, height, look.ReadOnly, look.Wrong, Cursor.Ibeam, look.Lines);
        if (look.Icon is not null) Icon(look.Icon, Shades.Off);
        var changed = false;
        if (isTyping)
        {
            var typed = Type(number, look.Hint, look.Strong, look.Lines, out var ended);
            if ((ended || look.AtOnce) && typed != words && !(look.Mixed && typed.Length == 0))
            {
                words = typed;
                changed = true;
                Again();
            }
        }
        else if (look.Mixed || words.Length == 0) Fitting(look.Mixed ? MixedMark : look.Hint ?? "", Shades.Off);
        else if (look.Lines) Paragraph(words, Shades.Text);
        else Fitting(words, look.ReadOnly ? Shades.Quiet : Shades.Text, look.Strong);
        if (look.Unit is not null) Say(look.Unit, Shades.Off, PlainFont, TextSize);
        return changed;
    }

    /// <summary>A field to look for something in, which finds with each letter.</summary>
    public bool Search(string id, ref string words, string hint, float width = 0, float height = 24) => Search(id, ref words, hint, out _, width, height);

    /// <summary>The same, which tells too whether Enter was pressed in it, that takes the first thing found.</summary>
    public bool Search(string id, ref string words, string hint, out bool isEntered, float width = 0, float height = 24)
    {
        var number = IdOf(id);
        var isTyping = _typing == number;
        if (!isTyping && WantsTyping(number)) isTyping = StartTyping(number, words);
        var changed = false;
        isEntered = isTyping && _fill is null && Raw.TextSubmitted(_text[Sub(number, InputPart)]);
        hint = ShortHint(number, hint);
        using (FieldBox(number, isTyping, width, height, false, false, Cursor.Ibeam))
        {
            Icon(Fluxion.Core.Graphics.Icons.Search, Shades.Off);
            if (!isTyping) Fitting(words.Length > 0 ? words : hint, words.Length > 0 ? Shades.Text : Shades.Off);
            else if (Type(number, hint, false, false, out _) is var typed && typed != words) (words, changed) = (typed, true);
            // The first Escape takes the words away, and the next one leaves the field.
            if (isTyping) _clears = words.Length > 0;
            if (isTyping && _clearsNow)
            {
                (words, changed, _fill, _clears) = ("", true, "", false);
            }
            _clearsNow &= !isTyping;
            if (words.Length > 0 && Mark(Sub(number, InputPart + 1), Fluxion.Core.Graphics.Icons.Cross, Shades.Off, null, TextSize))
            {
                (words, changed) = ("", true);
                if (isTyping) _fill = "";
            }
        }
        if (changed) Again();
        return changed;
    }

    /// <summary>The words that stand in an empty field to look for something: where they have no room, only the first, which says what it is for.</summary>
    private string ShortHint(ulong field, string hint)
    {
        const float BesideHint = 14 + IconSize + 6;
        if (Faces.Length == 0 || BoxOf(field) is not { } box || WidthOf(hint) <= box.Width - BesideHint) return hint;
        return hint.Split(' ', 2)[0].TrimEnd(':', ',');
    }

    /// <summary>Goes into a field, as after a dialog opened, with all in it marked.</summary>
    public void TypeInto(string id)
    {
        Raw.SetFocus(_text[IdOf(id)]);
        Again();
    }

    /// <summary>For the only field of several that is laid out, as on a sheet where the others are only drawn: Tab does not go on to what else there is
    /// in the window, but is told here once the field was left.</summary>
    /// <returns>1 for the next field, -1 for the one before, 0 while Tab was not pressed.</returns>
    public int TabFrom(string id)
    {
        if (_typing == IdOf(id)) _ownTab = _typing;
        (var way, _tabbed) = (_tabbed, 0);
        return way;
    }
    private ulong _ownTab;
    private int _tabbed;

    /// <summary>Tab was pressed in the field that is typed in.</summary>
    /// <returns>Whether whoever has the field goes on by itself.</returns>
    internal bool TellsTab(int way)
    {
        if (_typing == 0 || _ownTab != _typing) return false;
        _tabbed = way;
        return true;
    }

    private Part FieldBox(ulong number, bool isTyping, float width, float height, bool readOnly, bool wrong, byte cursor, bool lines = false, bool tight = false, bool bare = false)
    {
        var isOver = !readOnly && IsOver(number);
        var focus = new Focus();
        var target = _dropTarget == number;
        // A part of a field has the ground and the edge of the whole.
        var edge = bare ? default : wrong ? Shades.Fault : isTyping || target ? Shades.Accent : default;
        return Opened(new Declaration
        {
            Id = Name(number), Width = width > 0 ? Sizing.Fixed(width) : Sizing.Grow(), Height = Sizing.Fixed(height), Padding = Padding.Xy((ushort)(tight ? 5 : 7), (ushort)(lines ? 4 : 0)), Gap = (ushort)(tight ? 4 : 6),
            AlignY = lines ? (byte)AlignY.Top : (byte)AlignY.CenterY, Capture = true, PreserveFocus = isTyping || readOnly, Cursor = readOnly ? (byte)Cursor.Arrow : cursor, Focus = isTyping || readOnly ? null : &focus,
            BackgroundColor = Of(isOver && !isTyping ? Shades.WellHover : bare ? default : Shades.Well), CornerRadius = Corners.All(Shades.FieldRound),
            Border = edge.A > 0 ? new Border { Color = Of(edge), Width = Padding.All(2), Position = BorderPosition.Middle } : bare ? default : EdgeOf(true, isOver && !Shades.Edges ? Shades.Hover : null),
            Clip = new Clip { Horizontal = true, Vertical = true, NoDragScroll = true },
        });
    }

    /// <summary>A field was gone to by a click or with Tab, and the button is up again.</summary>
    private bool WantsTyping(ulong number)
    {
        if (!Raw.IsFocused(_text[number]) || PointerDown || _pulled) return false;
        return true;
    }

    private bool StartTyping(ulong number, string words, bool atEnd = false)
    {
        (_typing, _fill, _fillAtEnd) = (number, words, atEnd);
        Raw.SetFocus(_text[Sub(number, InputPart)]);
        Again();
        return true;
    }

    /// <summary>The words of the field that is typed in, and whether it was left with them.</summary>
    private string Type(ulong number, string? hint, bool strong, bool lines, out bool ended)
    {
        (_typingSeen, TypesLines) = (true, lines);
        var input = _text[Sub(number, InputPart)];
        var isNew = _fill is not null;
        ended = !isNew && (!Raw.IsFocused(input) || Raw.TextSubmitted(input));
        var words = isNew ? _fill! : Raw.TextValueOf(input, out var typed) ? typed.ToString() : "";
        Raw.TextInput(new Declaration
        {
            Id = Str.Of(input), Width = Sizing.Grow(), Height = lines ? Sizing.Grow() : Sizing.Fit(), Clip = new Clip { Horizontal = !lines, Vertical = lines, ScrollX = !lines, ScrollY = lines, NoDragScroll = true },
        }, new Field
        {
            Placeholder = Str.Of(_text[hint ?? ""]), DragSelect = true, Multiline = lines, FontSize = (ushort)TextSize,
            TextColor = Of(Shades.Text), PlaceholderColor = Of(Shades.Off), CursorColor = Of(Shades.Text), SelectionColor = Of(Color.Mix(Shades.Picked, Shades.Accent, 0.25f)),
        });
        if (!ended) return words;
        LeaveTyping();
        return words;
    }

    private void LeaveTyping()
    {
        if (Raw.IsFocused(_text[Sub(_typing, InputPart)])) Raw.ClearFocus();
        (_typing, _fill, _clears, _clearsNow) = (0, null, false, false);
        Again();
    }

    /// <summary>The field that is typed in looks for something, and has words that Escape takes away.</summary>
    private bool _clears, _clearsNow;

    /// <summary>Leaves the field without what was typed. One to look for something in is emptied first.</summary>
    internal void CancelTyping()
    {
        if (_typing != 0 && _clears) _clearsNow = true;
        else if (_typing != 0) LeaveTyping();
    }

    /// <summary>Puts what a field begins with into it, now that it is there.</summary>
    private void EndTyping()
    {
        if (_typing != 0 && !_typingSeen) LeaveTyping();
        _typingSeen = false;
        if (_fill is null || _typing == 0) return;
        Raw.SetTextValue(_text[Sub(_typing, InputPart)], Encoding.UTF8.GetBytes(_fill));
        Raw.TextAction(_fillAtEnd ? new EditAction { Kind = EditKind.Move, To = MoveTo.TextEnd } : new EditAction { Kind = EditKind.SelectAll });
        _fill = null;
        Again();
    }
}
