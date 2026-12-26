// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Globalization;
using System.Numerics;
using Fluxion.RendererCore.UI;
using Fluxion.Workbench.Look;

namespace Fluxion.Workbench.Interface;

/// <summary>What is said of a place in a text: a line under it, a spot beside its number, and words while the pointer is on it.</summary>
/// <param name="Line">From one, as others count.</param>
/// <param name="Column">From one. The word that begins there is underlined.</param>
public readonly record struct CodeMark(int Line, int Column, string Words, StatusTone Tone = StatusTone.Fault);

/// <summary>How a text is shown while one works in it.</summary>
internal readonly record struct CodeLook(PaintedLines Painted, IReadOnlyList<CodeMark> Marks, IReadOnlyList<int> Found, int FoundLength);

// A text that is worked in line by line, with colours and numbers. What the keys do is in <see cref="CodeWork"/>.
public sealed unsafe partial class PanelUi
{
    private const float CodeLineShare = 1.5f, BesideNumbers = 12, SpotSize = 6, SpotRoom = 14, CaretWidth = 2, ScrollBarRoom = 10, EdgeRoom = 24;
    private const float LineShade = 0.45f, MarkedShade = 0.55f, FoundShade = 0.28f;
    private const uint CodeSample = 1, CodeScroll = 2, CodeCaret = 3, CodeMarks = 16;
    /// <summary>So many letters are measured to know how wide each is.</summary>
    private const string Sample = "0000000000000000000000000000000000000000";
    private const double ThirdClick = 0.45, PullsEach = 0.03;

    /// <summary>The text that the keys go to; null while they go elsewhere.</summary>
    internal CodeWork? CodeAtKeys { get; private set; }
    private ulong _codeField;
    private bool _codeSeen;
    private double _doubledAt = double.NegativeInfinity;
    /// <summary>What was marked by the click that a drag began with: whole words or lines are added to it.</summary>
    private (int Start, int End) _pulledFrom;
    private int _pulledBy;

    /// <summary>Where the caret is on the screen, in pixels, for what helps with typing.</summary>
    internal Box? CodeCaretBox => CodeAtKeys is not null && Raw.BoxOf(_text[Sub(_codeField, CodeCaret)], out var box) ? box : null;

    /// <summary>A field for a text of many lines, whose letters are all as wide.</summary>
    /// <returns>Whether the right button was pressed in it.</returns>
    internal bool CodeField(string id, CodeWork work, in CodeLook look)
    {
        var number = IdOf(id);
        var (scrolled, size) = (Sub(number, CodeScroll), TextSize + 1);
        var height = MathF.Round(size * CodeLineShare);
        var letter = BoxOf(Sub(number, CodeSample)) is { Width: > 0 } sample ? sample.Width / Sample.Length : 0;
        var digits = work.Lines.Count.ToString(CultureInfo.InvariantCulture).Length;
        var left = SpotRoom + MathF.Ceiling(Math.Max(digits, 2) * letter) + BesideNumbers;
        if (work.WantsKeys)
        {
            work.WantsKeys = false;
            if (_typing != 0) LeaveTyping();
            Raw.SetFocus(_text[number]);
            Again();
        }
        var hasKeys = Raw.IsFocused(_text[number]);
        if (hasKeys) (CodeAtKeys, _codeField, _codeSeen) = (work, number, true);
        else if (_codeField == number) (CodeAtKeys, _codeField) = (null, 0);

        Raw.ScrollOf(_text[scrolled], out var scroll);
        var (at, room) = (scroll.Position / Scale, new Vector2(scroll.Viewport.Width, scroll.Viewport.Height) / Scale);
        if (room.Y > 0) work.LinesSeen = Math.Max(1, (int)(room.Y / height));
        var focus = new Focus();
        using var field = Opened(new Declaration
        {
            Id = Name(number), Direction = Direction.TopToBottom, Width = Sizing.Grow(), Height = Sizing.Grow(), BackgroundColor = Of(Shades.Well), Capture = true, Cursor = Cursor.Ibeam, Focus = &focus,
            Clip = new Clip { Horizontal = true, Vertical = true, NoDragScroll = true },
        });
        // How wide a letter is depends on the scale, and is asked of what is laid out, out of sight above the field.
        using (FloatAt(0, -2 * height))
        using (Opened(new Declaration { Id = Name(Sub(number, CodeSample)), Passthrough = true })) Say(Sample, default, CodeFont, size);
        if (letter == 0)
        {
            Again();
            return false;
        }
        TakeCodePointer(number, work, at, room, left, letter, height);
        if (work.WantsCaretSeen && room.Y > 0)
        {
            work.WantsCaretSeen = false;
            var line = work.LineOf(work.Caret);
            var (x, y) = (CodeWork.WidthTo(work.Lines[line], work.ColumnOf(work.Caret)) * letter, line * height);
            var to = new Vector2(Near(x, at.X, room.X - left - EdgeRoom, 0), Near(y, at.Y, room.Y - height, height));
            if (to != at)
            {
                Raw.ScrollTo(_text[scrolled], to.X * Scale, to.Y * Scale);
                // Lines that were just added are no room to scroll in yet.
                if (y + height > scroll.Content.Height / Scale) work.WantsCaretSeen = true;
                Again();
            }
        }

        _scrolls.Add(scrolled);
        using (Opened(new Declaration
        {
            Id = Name(scrolled), Direction = Direction.TopToBottom, Width = Sizing.Grow(), Height = Sizing.Grow(),
            Clip = new Clip { Vertical = true, Horizontal = true, ScrollY = true, ScrollX = true, NoDragScroll = true, Scrollbar = _scrollbar },
        }))
        {
            var count = work.Lines.Count;
            var first = Math.Clamp((int)(at.Y / height), 0, count - 1);
            var end = Math.Min(count, first + (int)MathF.Ceiling((room.Y > 0 ? room.Y : WindowSize.Y) / height) + 1);
            Raw.Empty(new Declaration { Width = Sizing.Fixed(left + look.Painted.Longest * letter + EdgeRoom), Height = Sizing.Fixed(first * height) });
            var pair = hasKeys ? work.PairAtCaret() : null;
            for (var line = first; line < end; line++) DrawCodeLine(number, work, look, line, pair, new(at.X, left, letter, height, size), hasKeys);
            // The last line can be scrolled to the middle, to be worked on there.
            Raw.Empty(new Declaration { Width = Sizing.Fixed(1), Height = Sizing.Fixed((count - end) * height + room.Y / 2) });
        }
        return _input.RightPressed && IsWithin(number);
    }

    /// <summary>The nearest place to scroll to for something to be seen.</summary>
    private static float Near(float place, float from, float room, float beside) => MathF.Max(0, place - beside < from ? place - beside : place + beside > from + room ? place + beside - room : from);

    private readonly record struct CodeMeasures(float ScrolledBy, float Left, float Letter, float Height, int Size);

    private void DrawCodeLine(ulong number, CodeWork work, in CodeLook look, int line, (int One, int Other)? pair, CodeMeasures by, bool hasKeys)
    {
        var (text, start) = (work.Lines[line], work.PlaceOf(line, 0));
        var end = start + text.Length;
        var isCarets = line == work.LineOf(work.Caret);
        using var row = Opened(new Declaration
        {
            Width = Sizing.Grow(), Height = Sizing.Fixed(by.Height), BackgroundColor = Of(isCarets && hasKeys && !work.HasMarked ? Shades.Panel.WithAlpha(LineShade) : default),
        });
        // Behind the words.
        for (var index = FirstFrom(look.Found, start - look.FoundLength + 1); index < look.Found.Count && look.Found[index] < end; index++) Behind(look.Found[index], look.Found[index] + look.FoundLength, Shades.Warning.WithAlpha(FoundShade), 0);
        var (markedFrom, markedTo) = work.Marked;
        if (work.HasMarked && markedFrom <= end && markedTo > start) Behind(markedFrom, markedTo, Shades.Picked.WithAlpha(hasKeys ? 1 : MarkedShade), markedTo > end ? by.Letter / 2 : 0);
        if (pair is { } its)
            foreach (var bracket in (ReadOnlySpan<int>)[its.One, its.Other])
                if (bracket >= start && bracket < end) Behind(bracket, bracket + 1, Shades.Hover, 0);
        // The words.
        using (FloatAt(by.Left, 0, by.Height))
            foreach (var (words, ink) in look.Painted[line].Parts) Say(words, Shades.Theme[ink], CodeFont, by.Size);
        Color? spot = null;
        for (var index = 0; index < look.Marks.Count; index++)
        {
            var mark = look.Marks[index];
            if (mark.Line != line + 1) continue;
            var colour = mark.Tone == StatusTone.Warning ? Shades.Warning : Shades.Fault;
            if (spot is null || mark.Tone != StatusTone.Warning) spot = colour;
            var at = work.PlaceOf(line, mark.Column - 1);
            var (from, wide) = (WidthTo(at), Math.Max(1, WidthTo(work.WordAt(at).End) - WidthTo(at)));
            var id = Sub(number, CodeMarks + (uint)index);
            var place = new Floating { Attach = Attach.Parent, Offset = new Vector2(by.Left + from * by.Letter, 0), Clip = FloatClip.LikeChildren };
            Raw.Empty(new Declaration
            {
                Id = Name(id), Floating = &place, Width = Sizing.Fixed(wide * by.Letter), Height = Sizing.Fixed(by.Height), Cursor = Cursor.Ibeam,
                Border = new Border { Color = Of(colour), Width = new Padding { Bottom = 2 } },
            });
            TipOf(id, mark.Words);
        }
        if (isCarets && hasKeys)
        {
            var place = new Floating { Attach = Attach.Parent, Offset = new Vector2(by.Left + WidthTo(work.Caret) * by.Letter - 1, 1), Clip = FloatClip.LikeChildren };
            Raw.Empty(new Declaration { Id = Name(Sub(number, CodeCaret)), Floating = &place, Width = Sizing.Fixed(CaretWidth), Height = Sizing.Fixed(by.Height - 2), BackgroundColor = Of(Shades.Text), Passthrough = true });
        }
        // The numbers stay where they are while the words are scrolled sideways.
        var numbers = new Floating { Attach = Attach.Parent, Offset = new Vector2(by.ScrolledBy, 0), Clip = FloatClip.LikeChildren };
        using (Opened(new Declaration
        {
            Floating = &numbers, Width = Sizing.Fixed(by.Left - BesideNumbers / 2), Height = Sizing.Fixed(by.Height), AlignX = AlignX.Right, AlignY = AlignY.CenterY, BackgroundColor = Of(Shades.Well), Passthrough = true,
            Padding = new Padding { Right = (ushort)(BesideNumbers / 2) },
        }))
        {
            using (Row(by.Height, padding: 4))
                if (spot is { } said) Spot(said, SpotSize);
            Say((line + 1).ToString(CultureInfo.InvariantCulture), isCarets && hasKeys ? Shades.Text : Shades.Off, CodeFont, by.Size);
        }

        int WidthTo(int at) => CodeWork.WidthTo(text, Math.Clamp(at - start, 0, text.Length));

        void Behind(int from, int to, Color colour, float more)
        {
            var place = new Floating { Attach = Attach.Parent, Offset = new Vector2(by.Left + WidthTo(from) * by.Letter, 0), Clip = FloatClip.LikeChildren };
            Raw.Empty(new Declaration { Floating = &place, Width = Sizing.Fixed((WidthTo(to) - WidthTo(from)) * by.Letter + more), Height = Sizing.Fixed(by.Height), BackgroundColor = Of(colour), Passthrough = true });
        }
    }

    private static int FirstFrom(IReadOnlyList<int> places, int from)
    {
        var (low, high) = (0, places.Count);
        while (low < high)
        {
            var middle = (low + high) / 2;
            if (places[middle] < from) low = middle + 1;
            else high = middle;
        }
        return low;
    }

    private Part FloatAt(float x, float y, float height = 0)
    {
        var place = new Floating { Attach = Attach.Parent, Offset = new Vector2(x, y), Clip = FloatClip.LikeChildren };
        return Opened(new Declaration { Floating = &place, Height = height > 0 ? Sizing.Fixed(height) : Sizing.Fit(), AlignY = AlignY.CenterY, Passthrough = true });
    }

    /// <summary>Puts the caret where it is clicked, and marks what is gone over: letters, or whole words or lines after a second and a third click.</summary>
    private void TakeCodePointer(ulong number, CodeWork work, Vector2 scrolled, Vector2 room, float left, float letter, float height)
    {
        if (BoxOf(number) is not { } box) return;
        var isPress = _input.Pressed && IsWithin(number) && !(_input.Pointer.X > box.X + box.Width - ScrollBarRoom || _input.Pointer.Y > box.Y + box.Height - ScrollBarRoom);
        if (!isPress && !(IsHeld(number) && PointerDown && _pulled) && !(_input.RightPressed && IsWithin(number))) return;
        var place = Pointer - new Vector2(box.X, box.Y);
        var line = Math.Clamp((int)MathF.Floor((place.Y + scrolled.Y) / height), 0, work.Lines.Count - 1);
        var at = work.PlaceOf(line, CodeWork.ColumnAt(work.Lines[line], (place.X + scrolled.X - left) / letter));
        // The words lie over the field, and a press on them is not one on it.
        work.WantsKeys = true;
        if (_input.RightPressed)
        {
            if (at < work.Marked.Start || at > work.Marked.End) work.Go(at);
            return;
        }
        if (isPress)
        {
            _held = number;
            var isThird = Now - _doubledAt < ThirdClick && !_input.DoubleClicked;
            _pulledBy = place.X < left - BesideNumbers / 2 || isThird ? 2 : _input.DoubleClicked ? 1 : 0;
            _doubledAt = _input.DoubleClicked ? Now : double.NegativeInfinity;
            if (Shift && _pulledBy == 0) work.Go(at, marks: true);
            else
            {
                _pulledFrom = Whole(at);
                work.Mark(_pulledFrom.Start, _pulledFrom.End);
            }
            Again();
            return;
        }
        var (start, end) = Whole(at);
        if (_pulledBy == 0) work.Go(at, marks: true);
        else if (at < _pulledFrom.Start) work.Mark(_pulledFrom.End, start);
        else work.Mark(_pulledFrom.Start, Math.Max(end, _pulledFrom.End));
        // Beyond the edge it goes on by itself.
        if (place.Y < 0 || place.Y > room.Y || place.X > room.X) Wake(PullsEach);

        (int Start, int End) Whole(int place) => _pulledBy switch
        {
            1 => work.WordAt(place),
            2 => (work.PlaceOf(work.LineOf(place), 0), work.LineOf(place) + 1 < work.Lines.Count ? work.PlaceOf(work.LineOf(place) + 1, 0) : work.Text.Length),
            _ => (place, place),
        };
    }

    /// <summary>A text that is no longer shown has no keys either.</summary>
    private void EndCode()
    {
        if (CodeAtKeys is not null && !_codeSeen)
        {
            if (Raw.IsFocused(_text[_codeField])) Raw.ClearFocus();
            (CodeAtKeys, _codeField) = (null, 0);
        }
        _codeSeen = false;
    }
}
