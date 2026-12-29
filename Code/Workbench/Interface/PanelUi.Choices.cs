// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Core.Graphics;
using Fluxion.Platform;
using Fluxion.RendererCore.UI;

namespace Fluxion.Workbench.Interface;

/// <summary>What was asked of a field that names another thing.</summary>
public enum LinkAct { None, Open, Point, Clear }

public sealed unsafe partial class PanelUi
{
    private const uint PopupPart = 3;
    private const float PickerSize = 200, MostListHeight = 320, PopupGap = 4;

    /// <summary>The thing whose list or picker is open; 0 for none.</summary>
    private ulong _popup;
    private bool _popupSeen;
    private PickerState _picker;

    // ---- What is on or off

    /// <summary>A box to tick, with a word beside it.</summary>
    public bool Tick(string id, ref bool on, string? word = null, bool mixed = false, bool enabled = true)
    {
        var number = IdOf(id);
        var clicked = enabled && Clicks(number);
        if (clicked) on = mixed || !on;
        var filled = on && !mixed;
        using (Opened(new Declaration { Id = Name(number), Height = Sizing.Fixed(FieldHeight), Gap = 5, AlignY = AlignY.CenterY, Capture = true }))
        {
            using (Opened(new Declaration
            {
                Width = Sizing.Fixed(15), Height = Sizing.Fixed(15), CornerRadius = Corners.All(3), AlignX = AlignX.CenterX, AlignY = AlignY.CenterY, BackgroundColor = Of(filled ? enabled ? Shades.Accent : Shades.Off : Shades.Well),
                Border = filled ? default : new Border { Color = Of(IsOver(number) ? Shades.Text : Shades.Edge), Width = Padding.All(1) },
            }))
            {
                if (filled) Icon(Icons.Check, Shades.OnAccent, 14);
                else if (mixed) Raw.Empty(new Declaration { Width = Sizing.Fixed(7), Height = Sizing.Fixed(2), BackgroundColor = Of(Shades.Text) });
            }
            if (word is not null) Say(word, enabled ? Shades.Quiet : Shades.Off, PlainFont, TextSize);
        }
        return clicked;
    }

    /// <summary>A box to tick with the word for how it is now, "on" or "off": all fields that are one of the two are drawn so.</summary>
    public bool OnOff(string id, ref bool on, bool mixed = false, bool enabled = true) => Tick(id, ref on, mixed ? MixedMark : on ? OnWord : OffWord, mixed, enabled);

    internal string OnWord { get; set; } = "on";
    internal string OffWord { get; set; } = "off";
    /// <summary>What a switch says.</summary>
    public string WordOf(bool on) => on ? OnWord : OffWord;

    /// <summary>A switch, as for a part that can be off.</summary>
    public bool Switch(string id, ref bool on, bool mixed = false, bool enabled = true) => Switch(IdOf(id), ref on, mixed, enabled);

    private bool Switch(ulong number, ref bool on, bool mixed, bool enabled)
    {
        var clicked = enabled && Clicks(number);
        if (clicked) on = mixed || !on;
        var filled = on && !mixed;
        using (Opened(new Declaration
        {
            Id = Name(number), Width = Sizing.Fixed(26), Height = Sizing.Fixed(14), Padding = Padding.All(2), CornerRadius = Corners.All(7), AlignX = (byte)(mixed ? AlignX.CenterX : filled ? AlignX.Right : AlignX.Left), Capture = true,
            BackgroundColor = Of(filled ? enabled ? Shades.Accent : Shades.Off : IsOver(number) ? Color.Mix(Shades.Hover, Shades.Text, 0.12f) : Shades.Hover), Border = EdgeOf(true),
        })) Raw.Empty(new Declaration { Width = Sizing.Fixed(10), Height = Sizing.Fixed(10), CornerRadius = Corners.All(5), BackgroundColor = Of(filled ? Shades.OnAccent : Shades.Quiet) });
        return clicked;
    }

    // ---- One of several

    /// <summary>One of several by their names, chosen from a list.</summary>
    /// <param name="icons">An icon for each, or none.</param>
    public bool Choice(string id, ref int chosen, IReadOnlyList<string> names, IReadOnlyList<string?>? icons = null, bool mixed = false, bool enabled = true, float width = 0)
    {
        var number = IdOf(id);
        var isKnown = !mixed && (uint)chosen < (uint)names.Count;
        if (enabled && Clicks(number))
        {
            TogglePopup(number);
            _choiceMark = isKnown ? chosen : -1;
        }
        using (FieldBox(number, _popup == number, width, FieldHeight, !enabled, false, Cursor.PointingHand))
        {
            if (isKnown && icons?[chosen] is { } icon) Icon(icon);
            Fitting(mixed ? MixedMark : isKnown ? names[chosen] : "", enabled ? Shades.Text : Shades.Off);
            Icon(Icons.ChevronDown, Shades.Off, 14);
        }
        if (_popup != number) return false;
        var before = chosen;
        _choiceCount = names.Count;
        if (PointerMoved) _choiceByKeys = false;
        using (PopupBox(number, BoxOf(number)?.Width ?? 120))
            for (var index = 0; index < names.Count; index++)
            {
                var entry = Sub(number, 16 + (uint)index);
                var isMarked = _choiceByKeys && index == _choiceMark;
                var clicked = Clicks(entry) || isMarked && _choiceTaken;
                if (isMarked && _menuMarkMoved) _menuMarkMoved = !ShowIn(Sub(number, PopupPart), entry);
                using (EntryBox(entry, true, isMarked, !_choiceByKeys))
                {
                    if (icons?[index] is { } entryIcon) Icon(entryIcon, index == chosen ? Shades.Accent : Shades.Quiet);
                    Say(names[index], index == chosen && !mixed ? Shades.Accent : Shades.Text, PlainFont, TextSize);
                }
                if (!clicked) continue;
                chosen = index;
                ClosePopup();
            }
        _choiceTaken = false;
        return chosen != before || mixed && _popup == 0;
    }

    /// <summary>The field of one that is chosen from a list of a plugin's own, as one to be searched: it opens <see cref="Popup"/> of the same id.</summary>
    /// <returns>Whether that was opened now.</returns>
    public bool Chooser(string id, string words, bool mixed = false, bool enabled = true)
    {
        var number = IdOf(id);
        var clicked = enabled && Clicks(number);
        if (clicked) TogglePopup(number);
        using (FieldBox(number, _popup == number, 0, FieldHeight, !enabled, false, Cursor.PointingHand))
        {
            Fitting(mixed ? MixedMark : words, enabled ? Shades.Text : Shades.Off);
            Icon(Icons.ChevronDown, Shades.Off, 14);
        }
        return clicked && _popup == number;
    }

    /// <summary>How many entries the open list has, 0 where none is open; which one the keys are at; and whether that one is taken.</summary>
    private int _choiceCount, _choiceMark = -1;
    private bool _choiceByKeys, _choiceTaken;

    /// <summary>What a key does in an open list of choices.</summary>
    /// <returns>Whether one is open that takes it.</returns>
    internal bool ChoiceKey(Key key)
    {
        if (_popup == 0 || _choiceCount == 0) return false;
        switch (key)
        {
            case Key.Down: _choiceMark = (_choiceMark + 1) % _choiceCount; break;
            case Key.Up: _choiceMark = (Math.Max(_choiceMark, 0) + _choiceCount - 1) % _choiceCount; break;
            case Key.Home when _typing == 0: _choiceMark = 0; break;
            case Key.End when _typing == 0: _choiceMark = _choiceCount - 1; break;
            case Key.Enter or Key.KpEnter when _choiceMark >= 0: _choiceTaken = true; break;
            default: return false;
        }
        (_choiceByKeys, _menuMarkMoved) = (true, true);
        Again();
        return true;
    }

    /// <summary>In an open <see cref="Popup"/> with a list of its own: has the arrows go through its rows and Enter take one, also while something is
    /// typed above them.</summary>
    /// <returns>The row the keys are at; less than 0 where they are at none.</returns>
    /// <param name="isTaken">Enter was pressed on it.</param>
    public int RowAtKeys(int count, out bool isTaken)
    {
        (_choiceCount, isTaken) = (count, _choiceTaken && _choiceMark < count);
        _choiceTaken = false;
        return _choiceMark < count ? _choiceMark : -1;
    }

    /// <summary>Puts the keys at a row, as at the first after other words were typed.</summary>
    public void PutKeysAt(int row) => _choiceMark = row;

    /// <summary>One value of an enum, by its names as they are in the code.</summary>
    public bool Choice<T>(string id, ref T chosen, bool mixed = false) where T : struct, Enum
    {
        var values = Enum.GetValues<T>();
        var index = Array.IndexOf(values, chosen);
        if (!Choice(id, ref index, Enum.GetNames<T>(), mixed: mixed)) return false;
        chosen = values[index];
        return true;
    }

    // ---- Colours

    /// <summary>A colour, with a picker below it while that is open.</summary>
    /// <param name="words">What stands beside it; its name or its value where it is left out.</param>
    /// <param name="isLight">It is that of a light, which may be given as how hot what glows so is.</param>
    public bool ColorField(string id, ref Color color, bool alpha = false, string? words = null, bool mixed = false, bool enabled = true, bool isLight = false)
    {
        var number = IdOf(id);
        if (enabled && Clicks(number)) OpenPicker(number, color);
        using (FieldBox(number, _popup == number, 0, FieldHeight, !enabled, false, Cursor.PointingHand))
        {
            Raw.Empty(new Declaration { Width = Sizing.Fixed(30), Height = Sizing.Fixed(12), CornerRadius = Corners.All(2), BackgroundColor = Of(mixed ? Shades.Hover : color with { A = 1 }), Border = new Border { Color = Of(Shades.Line), Width = Padding.All(1) } });
            Fitting(mixed ? MixedMark : words ?? WordsOf(color, isLight), Shades.Text);
        }
        return PickerBelow(number, ref color, alpha, isLight);
    }

    /// <summary>A colour in words: the heat of a light, the name of a plain one, and else its code.</summary>
    public string WordsOf(Color color, bool isLight = false)
    {
        if (color.ToHex() is var code && ColorNames.TryGetValue(code, out var name)) return name;
        return isLight && LightColors.KelvinOf(color) is { } kelvin ? $"{kelvin:0}\u00A0{Kelvin}" : code.ToUpperInvariant();
    }
    private const string Kelvin = "K";
    /// <summary>What the plain colours are called, by their codes.</summary>
    internal IReadOnlyDictionary<string, string> ColorNames { get; set; } = new Dictionary<string, string>();

    /// <summary>A round spot of a colour, to choose among a few.</summary>
    public bool Swatch(string id, Color color, bool chosen)
    {
        var number = IdOf(id);
        var clicked = Clicks(number);
        using (Opened(new Declaration
        {
            Id = Name(number), Width = Sizing.Fixed(36), Height = Sizing.Fixed(36), CornerRadius = Corners.All(18), AlignX = AlignX.CenterX, AlignY = AlignY.CenterY, Capture = true, Cursor = Cursor.PointingHand,
            Border = chosen || IsOver(number) ? new Border { Color = Of(chosen ? Shades.Text : Shades.Off), Width = Padding.All(2) } : default,
        })) Raw.Empty(new Declaration { Width = Sizing.Fixed(26), Height = Sizing.Fixed(26), CornerRadius = Corners.All(13), BackgroundColor = Of(color) });
        return clicked;
    }

    /// <summary>A button that opens a picker for a colour.</summary>
    public bool ColorButton(string id, string words, ref Color color)
    {
        if (Button(id, words)) OpenPicker(IdOf(id), color);
        return PickerBelow(IdOf(id), ref color, false);
    }

    /// <summary>Opens the picker of a <see cref="ColorField"/>, as a click on it does.</summary>
    public void OpenColor(string id, Color color) => OpenPicker(IdOf(id), color);

    private void OpenPicker(ulong number, Color color)
    {
        TogglePopup(number);
        _picker = Ui.PickerStateOf(Of(color));
    }

    private unsafe bool PickerBelow(ulong number, ref Color color, bool alpha, bool isLight = false)
    {
        if (_popup != number) return false;
        using (PopupBox(number, 0, 8))
        {
            if (isLight)
            {
                var known = LightColors.KelvinOf(color);
                var kelvin = known ?? LightColors.Coldest;
                var isGiven = false;
                using (Row(FieldHeight + 6, 6, width: PickerSize))
                    isGiven = Slider("kelvin", ref kelvin, LightColors.Coldest, LightColors.Hottest, new() { Unit = Kelvin, Step = 50, Mixed = known is null });
                if (isGiven)
                {
                    color = LightColors.OfKelvin(kelvin) with { A = color.A };
                    _picker = Ui.PickerStateOf(Of(color));
                    MovedBy = null;
                    return true;
                }
            }
            var changed = Raw.Picker(ref _picker, new PickerOptions
            {
                Id = Name(Sub(number, PopupPart + 1)), Size = PickerSize, Alpha = alpha, SquareName = Str.Of(_text[SquareName]), WheelName = Str.Of(_text[WheelName]),
                Style = new PickerStyle
                {
                    FontSize = (ushort)SmallTextSize, Text = Of(Shades.Text), Dim = Of(Shades.Quiet), Field = Of(Shades.Well), Border = Of(Shades.Line), Accent = Of(Shades.Accent), Checker = Of(Shades.Off), Radius = Shades.SmallRound,
                },
            });
            if (!changed) return false;
            var picked = Ui.PickerColor(_picker);
            color = new Color(picked.R, picked.G, picked.B, alpha ? picked.A : color.A);
            MovedBy = null;
            return true;
        }
    }

    /// <summary>What the picker's two ways are called.</summary>
    internal string SquareName { get; set; } = "Square";
    internal string WheelName { get; set; } = "Wheel";

    // ---- Links to other things

    /// <summary>A field that names another thing, with a pipette to point at one. To let things be dropped on it, ask
    /// <see cref="Drops{T}"/> with its id.</summary>
    /// <param name="name">What it names; null for nothing yet.</param>
    /// <param name="missing">The thing it names is gone.</param>
    public LinkAct Link(string id, string? name, string? icon = null, bool missing = false, bool mixed = false, bool pointing = false, string empty = "")
    {
        var number = IdOf(id);
        var act = Clicks(number) ? LinkAct.Open : LinkAct.None;
        using (FieldBox(number, pointing, 0, FieldHeight, false, missing, Cursor.PointingHand))
        {
            if (icon is not null && !mixed && name is not null) Icon(icon, missing ? Shades.Fault : Shades.Quiet);
            Fitting(mixed ? MixedMark : name ?? empty, missing ? Shades.Fault : name is null || mixed ? Shades.Off : Shades.Text);
            if (name is not null && IsWithin(number) && Mark(Sub(number, 4), Icons.Cross, Shades.Off, null, TextSize)) act = LinkAct.Clear;
            if (Mark(Sub(number, 5), Icons.Crosshair, pointing ? Shades.Accent : Shades.Off, null, 14)) act = LinkAct.Point;
        }
        return act;
    }

    /// <summary>The same as small as an icon, for a picture that belongs to the field before it: it shows only that there is one. A click asks for
    /// another, with <see cref="LinkAct.Open"/>.</summary>
    /// <param name="picture">None for a field that names nothing, or something that has no picture yet.</param>
    public LinkAct SmallLink(string id, PictureId picture, bool isSet, string icon, bool missing = false, bool mixed = false)
    {
        var number = IdOf(id);
        var act = Clicks(number) ? LinkAct.Open : LinkAct.None;
        using (Opened(new Declaration
        {
            Id = Name(number), Width = Sizing.Fixed(FieldHeight), Height = Sizing.Fixed(FieldHeight), AlignX = AlignX.CenterX, AlignY = AlignY.CenterY, CornerRadius = Corners.All(3), Capture = true, Cursor = Cursor.PointingHand,
            BackgroundColor = Of(IsOver(number) ? Shades.Hover : Shades.Well), Border = missing ? new Border { Color = Of(Shades.Fault), Width = Padding.All(1) } : default,
        }))
        {
            if (mixed) Say(MixedMark, Shades.Off, PlainFont, TextSize);
            else if (isSet && !missing && !picture.IsNone) Picture(picture, FieldHeight, FieldHeight, 3, covers: true);
            else Icon(icon, missing ? Shades.Fault : isSet ? Shades.Accent : Shades.Off, 14);
        }
        return act;
    }

    // ---- What opens over the rest

    internal bool IsPopupOpen => _popup != 0;

    /// <summary>Opens what belongs to a thing, or closes it.</summary>
    public void TogglePopup(string id) => TogglePopup(IdOf(id));

    private void TogglePopup(ulong number)
    {
        _popup = _popup == number ? 0 : number;
        _popupSeen = true;
        (_choiceCount, _choiceMark, _choiceByKeys, _choiceTaken) = (0, -1, false, false);
        Again();
    }

    /// <returns>Whether one was open.</returns>
    public bool ClosePopup()
    {
        if (_popup == 0) return false;
        _popup = 0;
        Again();
        return true;
    }

    /// <summary>A box below a thing while that is open: <c>using var box = ui.Popup("filter", 200); if (box is { } …)</c>.</summary>
    /// <returns>The box to draw in; null while it is closed.</returns>
    public Part? Popup(string id, float width, int padding = 4)
    {
        var number = IdOf(id);
        return _popup == number ? PopupBox(number, width, padding) : null;
    }

    private unsafe Part PopupBox(ulong number, float width, int padding = 4)
    {
        _popupSeen = true;
        var own = Sub(number, PopupPart);
        var height = BoxOf(own)?.Height ?? 0;
        var isAbove = BoxOf(number) is { } owner && owner.Y + owner.Height + PopupGap + height > WindowSize.Y && owner.Y > height;
        var place = new Floating
        {
            Attach = Attach.Id, To = Name(number), ZIndex = Layer.Popup, KeepOnScreen = true, Offset = new Vector2(0, isAbove ? -PopupGap : PopupGap),
            Anchor = new Anchor { ElementY = (byte)(isAbove ? AlignY.Bottom : AlignY.Top), ParentY = (byte)(isAbove ? AlignY.Top : AlignY.Bottom) },
        };
        return Floats(own, place, width, padding, MostListHeight);
    }

    /// <summary>The ground of lists, menus and pickers.</summary>
    internal unsafe Part Floats(ulong number, Floating place, float width, int padding, float mostHeight)
    {
        _scrolls.Add(number);
        return Opened(new Declaration
        {
            Id = Name(number), Floating = &place, Direction = Direction.TopToBottom, Width = width > 0 ? Sizing.Fit(width) : Sizing.Fit(), Height = Sizing.Fit(0, mostHeight), Padding = Padding.All((ushort)padding),
            BackgroundColor = Of(Shades.Menu), CornerRadius = Corners.All(Shades.Round), Capture = true, PreserveFocus = true,
            Border = new Border { Color = Of(Shades.Line), Width = Padding.All(1) }, Shadow = new Shadow { Color = Of(Shades.Shadow), Blur = 16, Offset = new Vector2(0, 4) },
            Clip = new Clip { Vertical = true, ScrollY = true, NoDragScroll = true, Scrollbar = _scrollbar },
        });
    }

    /// <param name="marked">The keys are at it, or what it opens is open.</param>
    /// <param name="byPointer">Whether the pointer counts now.</param>
    internal Part EntryBox(ulong number, bool enabled, bool marked = false, bool byPointer = true) => Opened(new Declaration
    {
        Id = Name(number), Width = Sizing.Grow(), Height = Sizing.Fixed(Shades.RowHeight), Padding = Padding.Xy(8, 0), Gap = 8, AlignY = AlignY.CenterY, Capture = true, PreserveFocus = true,
        CornerRadius = Corners.All(Shades.SmallRound), BackgroundColor = enabled && (marked || byPointer && IsOver(number)) ? Of(Shades.Hover) : default,
    });

    /// <summary>A press beside what is open closes it.</summary>
    private void LeavePopup()
    {
        if (_popup != 0 && !IsWithin(_popup) && !IsWithin(Sub(_popup, PopupPart))) _popup = 0;
    }

    private void EndPopup()
    {
        if (_popup != 0 && !_popupSeen) ClosePopup();
        _popupSeen = false;
    }
}
