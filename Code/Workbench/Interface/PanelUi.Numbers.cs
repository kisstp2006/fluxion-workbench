// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Globalization;
using System.Numerics;
using Fluxion.RendererCore.UI;

namespace Fluxion.Workbench.Interface;

/// <summary>How a number is shown and changed.</summary>
public readonly record struct NumberLook
{
    /// <summary>What stands behind it, as "m" or "°".</summary>
    public string? Unit { get; init; }
    public double? Least { get; init; }
    public double? Most { get; init; }
    /// <summary>What it goes by; 1 makes it whole.</summary>
    public double Step { get; init; }
    /// <summary>The digits after the point; as many as are needed, up to three, or two for degrees, where it is left out.</summary>
    public int? Places { get; init; }
    /// <summary>How much a pixel of dragging is; by its size and range where it is 0.</summary>
    public double Speed { get; init; }
    /// <summary>The things it is of have different numbers: it shows a dash. Dragging moves each by the same, which
    /// <see cref="PanelUi.MovedBy"/> says.</summary>
    public bool Mixed { get; init; }
    /// <summary>What stands there as long as nobody says a number, as "none"; dragging begins at the value.</summary>
    public string? Unsaid { get; init; }
    /// <summary>The words that stand there in place of the number.</summary>
    internal string? Instead => Mixed ? PanelUi.MixedMark : Unsaid;
    public bool ReadOnly { get; init; }
    /// <summary>Its width; 0 takes the room there is.</summary>
    public float Width { get; init; }
    /// <summary>The ends of its slider are only where it usually is: any other number can be typed.</summary>
    public bool GoesBeyond { get; init; }
    /// <summary>Its slider is finer the nearer it is to the least, as for the strength of a light.</summary>
    public bool IsCurved { get; init; }

    internal double Held(double value)
    {
        if (Step > 0) value = Math.Round(value / Step) * Step;
        return Math.Min(Math.Max(value, Least ?? double.NegativeInfinity), Most ?? double.PositiveInfinity);
    }
}

public sealed unsafe partial class PanelUi
{
    private const float SliderNumberWidth = 66, KnobSize = 12;
    /// <summary>What a field takes beside its number, and by how much the fields of longer numbers are wider: by whole steps, so that those below each
    /// other have few widths.</summary>
    private const float NumberBeside = 20, SliderNumberStep = 16, MostSliderNumberWidth = SliderNumberWidth + 2 * SliderNumberStep;
    private const int MostDigits = 7;
    /// <summary>How a curved slider goes: half its way is an eighth of its range.</summary>
    private const float Curve = 3;

    /// <summary>What a number that is dragged would be without its steps and limits.</summary>
    private double _dragged;

    /// <summary>By how much the number that changed last was dragged; null where it was typed or picked. Of several things
    /// at once each is moved by it, while a number that was typed is given to all.</summary>
    public double? MovedBy { get; private set; }

    /// <summary>A number: dragged sideways, or clicked and typed.</summary>
    public bool Number(string id, ref double value, NumberLook look = default) => Number(IdOf(id), ref value, look, null, default);

    public bool Number(string id, ref float value, NumberLook look = default) => Number(IdOf(id), ref value, look, null, default);

    public bool Number(string id, ref int value, NumberLook look = default)
    {
        double number = value;
        if (!Number(IdOf(id), ref number, look with { Step = Math.Max(1, look.Step) }, null, default)) return false;
        value = (int)number;
        return true;
    }

    private bool Number(ulong id, ref float value, in NumberLook look, string? letter, Color color)
    {
        double number = value;
        if (!Number(id, ref number, look, letter, color)) return false;
        value = (float)number;
        return true;
    }

    private bool Number(ulong id, ref double value, in NumberLook look, string? letter, Color color)
    {
        var (before, isTyping) = (value, _typing == id);
        if (!isTyping && !look.ReadOnly)
        {
            if (_input.Pressed && IsOver(id)) (_held, _dragged) = (id, double.IsFinite(value) ? value : 0);
            if (IsHeld(id) && _pulled) DragNumber(ref value, look);
            else if (WantsTyping(id)) isTyping = StartTyping(id, look.Instead is not null ? "" : TextOf(value, look, plain: true));
        }
        using (FieldBox(id, isTyping || IsHeld(id) && _pulled, look.Width, FieldHeight, look.ReadOnly, false, look.ReadOnly ? (byte)Cursor.Arrow : (byte)Cursor.ResizeEw, tight: letter is not null, bare: letter is ""))
        {
            if (letter is { Length: > 0 }) Say(letter, color, StrongFont, TextSize);
            if (isTyping)
            {
                var typed = Type(id, null, false, false, out var ended);
                // One that was only gone through keeps the digits that are not shown.
                if (ended && (look.Instead is not null || typed != TextOf(before, look, plain: true)) && TypedNumber.Read(typed) is { } number) (value, MovedBy) = (look.Held(number), null);
                if (ended && look.Instead is not null && typed.Length > 0 && value == before) return true;
            }
            else SayNumber(id, value, look, letter is null ? null : Behind(look.Unit));
            if (look.Unit is not null && letter is null) Say(look.Unit, Shades.Off, PlainFont, TextSize);
        }
        if (value.Equals(before)) return false;
        Again();
        return true;
    }

    /// <summary>A unit as it stands right behind a number: with a narrow gap, but for the signs that touch it.</summary>
    private static string? Behind(string? unit) => unit is null or "°" or "%" ? unit : "\u2009" + unit;

    /// <summary>The number as it stands in its field. One that has more digits than there is room for is rounded to those that have it, and tells
    /// them all when it is pointed at.</summary>
    /// <param name="unit">What stands right behind the number; null where the field says its unit itself.</param>
    private void SayNumber(ulong id, double value, in NumberLook look, string? unit)
    {
        var place = Sub(id, NumberWords);
        var whole = look.Instead ?? TextOf(value, look) + unit;
        var room = BoxOf(place)?.Width ?? float.PositiveInfinity;
        var toPlaces = look with { Places = null };
        // Digits say more than a unit does, which stands beside others of its kind and is told when it is pointed at.
        var behind = look.Instead is not null || HasRoom(whole, room) || unit is { Length: 1 } ? unit : null;
        var words = look.Instead is not null ? whole : Rounded(behind == unit ? whole : TextOf(value, look), value, number => TextOf(number, toPlaces) + behind, shorter => HasRoom(shorter, room));
        using (Opened(new Declaration { Id = Name(place), Width = Sizing.Grow(), Clip = new Clip { Horizontal = true, NoDragScroll = true }, Passthrough = true }))
            Say(words, look.ReadOnly || look.Instead is not null ? Shades.Quiet : Shades.Text, PlainFont, TextSize);
        if (IsOver(id) && (words != whole || !HasRoom(whole, room))) TipOf(id, unit is null && look.Unit is not null ? $"{whole} {look.Unit}" : whole);
    }

    /// <summary>A number with as many places as there is room for. Digits before the point are never left out.</summary>
    internal static string Rounded(string whole, double value, Func<double, string> textOf, Func<string, bool> hasRoom)
    {
        var words = whole;
        for (var places = MostDigits; places >= 0 && !hasRoom(words); places--)
            if (textOf(Math.Round(value, places)) is var shorter && shorter.Length < words.Length) words = shorter;
        return words;
    }

    private bool HasRoom(string words, float room) => Faces.Length == 0 || float.IsPositiveInfinity(room) || WidthOf(words) <= room;

    /// <summary>The part of a field that its words are, beside those of a slider and of a vector.</summary>
    private const uint NumberWords = 3;

    private void DragNumber(ref double value, in NumberLook look)
    {
        var speed = SpeedOf(_dragged, look);
        if (Shift) speed /= 10;
        _dragged += (Pointer.X - _last.X) * speed;
        var next = look.Held(look.Step > 0 ? _dragged : Rounded(_dragged, speed));
        (MovedBy, value) = (next - value, next);
    }

    /// <summary>By how much a number changes for each unit that it is dragged.</summary>
    internal static double SpeedOf(double value, in NumberLook look)
    {
        var speed = look.Speed > 0 ? look.Speed : look is { Least: { } least, Most: { } most } ? (most - least) / 300 : Math.Max(Math.Abs(value), 1) * 0.01;
        return look.Step >= 1 ? Math.Max(speed, look.Step / 8) : speed;
    }

    /// <summary>What a number that was dragged from another is, with its steps and limits.</summary>
    internal static double DraggedTo(double value, double from, in NumberLook look) => look.Held(look.Step > 0 ? value : Rounded(value, SpeedOf(from, look)));

    /// <summary>Drops the digits that a drag of this speed cannot mean.</summary>
    private static double Rounded(double value, double speed) => Math.Round(value, Math.Clamp(1 - (int)Math.Floor(Math.Log10(speed)), 0, MostDigits));

    /// <summary>A number between two others, on a line and in a field beside it.</summary>
    public bool Slider(string id, ref double value, double least, double most, NumberLook look = default)
    {
        // As wide as its longest number, so that it does not jump while it is dragged.
        var longest = WidthOf(FormattableString.Invariant($"{Math.Round(most)} {look.Unit}")) + NumberBeside;
        var steps = MathF.Ceiling(Math.Max(0, longest - SliderNumberWidth) / SliderNumberStep);
        look = look with { Width = look.Width > 0 ? look.Width : Math.Min(SliderNumberWidth + steps * SliderNumberStep, MostSliderNumberWidth) };
        if (!look.GoesBeyond) look = look with { Least = look.Least ?? least, Most = look.Most ?? most };
        var number = IdOf(id);
        var changed = Track(Sub(number, 2), ref value, least, most, look);
        Space(0);
        return Number(number, ref value, look, null, default) || changed;
    }

    public bool Slider(string id, ref float value, float least, float most, NumberLook look = default)
    {
        double number = value;
        if (!Slider(id, ref number, least, most, look)) return false;
        value = (float)number;
        return true;
    }

    /// <summary>Only the line of a slider, as for the size of tiles.</summary>
    public bool Track(string id, ref double value, double least, double most, float width = 90)
    {
        using (Row(FieldHeight, grow: false, width: width)) return Track(IdOf(id), ref value, least, most, default);
    }

    private bool Track(ulong id, ref double value, double least, double most, in NumberLook look)
    {
        var before = value;
        if (!look.ReadOnly && _input.Pressed && IsOver(id)) _held = id;
        if (IsHeld(id) && PointerDown && BoxOf(id) is { Width: > KnobSize } box)
        {
            var share = Math.Clamp((Pointer.X - box.X - KnobSize / 2) / (box.Width - KnobSize), 0, 1);
            var way = (most - least) * (look.IsCurved ? Math.Pow(share, Curve) : share);
            var fine = look.IsCurved ? Math.Max(way / 50, (most - least) / 10_000) : (most - least) / 300;
            (value, MovedBy) = (look.Held(look.Step > 0 ? least + way : Rounded(least + way, fine)), null);
        }
        var at = most > least && double.IsFinite(value) ? (float)Math.Clamp((value - least) / (most - least), 0, 1) : 0;
        if (look.IsCurved) at = MathF.Pow(at, 1 / Curve);
        var isLit = IsHeld(id) || IsOver(id);
        using (Opened(new Declaration { Id = Name(id), Width = Sizing.Grow(), Height = Sizing.Fixed(FieldHeight), AlignY = AlignY.CenterY, Capture = true, Cursor = look.ReadOnly ? (byte)Cursor.Arrow : (byte)Cursor.PointingHand }))
        {
            using (Opened(new Declaration { Width = Sizing.Grow(), Height = Sizing.Fixed(4), CornerRadius = Corners.All(2), BackgroundColor = Of(Shades.Groove) }))
                if (!look.Mixed) Raw.Empty(new Declaration { Width = Sizing.Percent(at), Height = Sizing.Grow(), CornerRadius = Corners.All(2), BackgroundColor = Of(isLit ? Shades.Text : Shades.Quiet) });
            if (!look.Mixed)
            {
                var place = new Fractions { ElementX = at, ElementY = 0.5f, TargetX = at, TargetY = 0.5f };
                var knob = new Floating { Attach = Attach.Parent, Fractions = &place, Clip = FloatClip.LikeChildren };
                Raw.Empty(new Declaration { Width = Sizing.Fixed(KnobSize), Height = Sizing.Fixed(KnobSize), CornerRadius = Corners.All(KnobSize / 2), BackgroundColor = Of(isLit ? Color.White : Shades.Text), Floating = &knob, Passthrough = true });
            }
        }
        if (value.Equals(before)) return false;
        Again();
        return true;
    }

    /// <summary>Numbers of a place or a size, each with its letter.</summary>
    /// <param name="mixed">Which of them differ: a bit for each, the first for X.</param>
    /// <returns>Whether one changed; <see cref="ChangedPart"/> says which.</returns>
    public bool Vector(string id, Span<float> values, NumberLook look = default, int mixed = 0)
    {
        ReadOnlySpan<string> letters = ["X", "Y", "Z", "W"];
        ReadOnlySpan<Color> colors = [Shades.X, Shades.Y, Shades.Z, Shades.W];
        var (number, changed) = (IdOf(id), false);
        for (var part = 0; part < values.Length; part++)
            if (Number(Sub(number, 8 + (uint)part), ref values[part], look with { Mixed = (mixed & 1 << part) != 0 }, letters[part], colors[part])) (ChangedPart, changed) = (part, true);
        return changed;
    }

    public bool Vector(string id, ref Vector2 value, NumberLook look = default, int mixed = 0)
    {
        Span<float> parts = [value.X, value.Y];
        if (!Vector(id, parts, look, mixed)) return false;
        value = new(parts[0], parts[1]);
        return true;
    }

    public bool Vector(string id, ref Vector3 value, NumberLook look = default, int mixed = 0)
    {
        Span<float> parts = [value.X, value.Y, value.Z];
        if (!Vector(id, parts, look, mixed)) return false;
        value = new(parts[0], parts[1], parts[2]);
        return true;
    }

    /// <summary>From where to where a number may be: "4 – 9 s" in one box. Each is dragged or typed, and neither goes past the other.</summary>
    /// <param name="mixed">Which of them differ among the things it is of: 1 for the least, 2 for the most.</param>
    /// <returns>Whether one changed; <see cref="ChangedPart"/> says which.</returns>
    public bool Span(string id, ref float least, ref float most, NumberLook look = default, int mixed = 0)
    {
        const string Between = "–";
        const uint LeastPart = 8, MostPart = 9;
        const int AroundNumber = 10, WidestFirst = 96;
        var number = IdOf(id);
        bool Is(uint part) => _typing == Sub(number, part) || IsHeld(Sub(number, part)) && _pulled;
        var edge = Is(LeastPart) || Is(MostPart) ? new Border { Color = Of(Shades.Accent), Width = Padding.All(2), Position = BorderPosition.Middle } : EdgeOf(true);
        using var box = Opened(new Declaration
        {
            Id = Name(number), Width = look.Width > 0 ? Sizing.Fixed(look.Width) : Sizing.Grow(), Height = Sizing.Fixed(FieldHeight), Padding = new Padding { Left = 2, Right = (ushort)(look.Unit is null ? 2 : 7) }, Gap = 2, AlignY = AlignY.CenterY,
            BackgroundColor = Of(Shades.Well), CornerRadius = Corners.All(Shades.FieldRound), Border = edge,
        });
        var inside = look with { Unit = null, Width = 0 };
        // The first is as wide as its digits, so that the two read as one: "4 – 9".
        var width = Faces.Length == 0 || _typing == Sub(number, LeastPart) ? 0 : Math.Min((int)WidthOf((mixed & 1) != 0 ? MixedMark : TextOf(least, inside)) + AroundNumber, WidestFirst);
        var changed = Number(Sub(number, LeastPart), ref least, inside with { Width = width, Most = Math.Min(look.Most ?? double.PositiveInfinity, most), Mixed = (mixed & 1) != 0 }, "", default);
        if (changed) ChangedPart = 0;
        Say(Between, Shades.Off, PlainFont, TextSize);
        if (Number(Sub(number, MostPart), ref most, inside with { Least = Math.Max(look.Least ?? double.NegativeInfinity, least), Mixed = (mixed & 2) != 0 }, "", default)) (ChangedPart, changed) = (1, true);
        if (look.Unit is not null) Say(look.Unit, Shades.Off, PlainFont, TextSize);
        return changed;
    }

    /// <summary>Which number of a vector changed last, 0 for X.</summary>
    public int ChangedPart { get; private set; }

    /// <summary>What stands before the parts of a whole in the chosen language. A person may type either sign.</summary>
    public string DecimalSign { get; internal set; } = Point;
    private const string Point = ".";

    /// <summary>A number as people write it in the chosen language: with no more places than it needs, or with so many.</summary>
    public string Written(double value, int? places = null) => TextOf(value, new() { Places = places });

    /// <summary>How many there are, with room between the thousands: "10 000".</summary>
    public string Counted(long count) => count.ToString("#,0", Thousands);
    private static readonly NumberFormatInfo Thousands = new() { NumberGroupSeparator = "\u00A0" };

    /// <summary>A number as it is shown.</summary>
    /// <param name="plain">As it is typed, without its unit and with an ordinary minus.</param>
    private string TextOf(double value, in NumberLook look, bool plain = false)
    {
        var text = value.ToString(look.Places is { } places ? "F" + places : look.Unit == "°" ? "0.##" : "0.###", CultureInfo.InvariantCulture);
        // What is rounded to nought has no sign.
        if (text[0] == '-' && text.AsSpan(1).IndexOfAnyExcept('0', '.') < 0) text = text[1..];
        text = text.Replace(Point, DecimalSign);
        return plain ? text : text.Replace('-', '−');
    }
}
