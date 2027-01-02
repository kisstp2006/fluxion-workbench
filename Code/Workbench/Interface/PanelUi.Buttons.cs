// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Graphics;
using Fluxion.RendererCore.UI;

namespace Fluxion.Workbench.Interface;

/// <summary>What a button is for: one of many, the one to press here, or one that takes something away.</summary>
public enum ButtonKind { Plain, Main, Danger }

public sealed unsafe partial class PanelUi
{
    private const float ButtonRoom = 4;
    private float ButtonHeight => Shades.RowHeight + ButtonRoom;

    /// <summary>A button with words, in a page or a dialog.</summary>
    /// <param name="wide">It takes the width there is, its words in the middle.</param>
    public bool Button(string id, string words, string? icon = null, ButtonKind kind = ButtonKind.Plain, bool enabled = true, bool wide = false, string? tip = null)
    {
        var number = IdOf(id);
        var clicked = enabled && Clicks(number);
        var (fill, color) = kind == ButtonKind.Main ? (Shades.Accent, Shades.OnAccent) : (Shades.Raised, kind == ButtonKind.Danger ? Shades.Fault : Shades.Text);
        // What cannot be pressed does not call for it either.
        if (!enabled) (fill, color) = (Shades.Raised, Shades.Off);
        using (Pressable(number, enabled, fill, ButtonHeight, 14, 8, wide ? Sizing.Grow() : Sizing.Fit()))
        {
            if (icon is not null) Icon(icon, kind == ButtonKind.Plain && enabled ? Shades.Quiet : color);
            Say(words, color, kind == ButtonKind.Main ? StrongFont : PlainFont, TextSize);
        }
        TipOf(number, tip, words);
        return clicked;
    }

    /// <summary>A button of a bar: an icon, words, or both.</summary>
    /// <param name="on">It is chosen, as the tool in use.</param>
    /// <param name="raised">It has a ground of its own while it is not chosen.</param>
    /// <param name="ink">The colour of its icon, where that says something: on or off, it has this one.</param>
    public bool Tool(string id, string? icon, string? words = null, bool on = false, bool raised = false, bool enabled = true, string? tip = null, bool main = false, Color? ink = null)
    {
        var number = IdOf(id);
        var clicked = enabled && Clicks(number);
        var fill = main ? Shades.Accent : on ? Shades.Picked : raised ? Shades.Raised : default;
        var color = main ? Shades.OnAccent : !enabled ? Shades.Off : on ? Shades.Accent : raised ? Shades.Text : Shades.Quiet;
        using (Pressable(number, enabled, fill, Shades.RowHeight, words is null ? 4 : main ? 12 : 9, 6, words is null ? Sizing.Fit(Shades.RowHeight) : Sizing.Fit()))
        {
            if (icon is not null) Icon(icon, ink ?? (main || on || !enabled ? color : Shades.Quiet));
            if (words is not null) Say(words, color, main ? StrongFont : PlainFont, TextSize);
        }
        TipOf(number, tip, words);
        return clicked;
    }

    /// <summary>Words that lead somewhere, in the accent colour unless another ink is given.</summary>
    public bool WordLink(string id, string words, string? icon = null, string? tip = null, Color? ink = null)
    {
        var number = IdOf(id);
        var clicked = Clicks(number);
        var color = IsOver(number) ? Color.Mix(ink ?? Shades.Accent, Shades.Text, 0.4f) : ink ?? Shades.AccentText;
        using (Opened(new Declaration { Id = Name(number), Capture = true, Gap = 6, AlignY = AlignY.CenterY, Cursor = Cursor.PointingHand }))
        {
            if (icon is not null) Icon(icon, color);
            Say(words, color, PlainFont, TextSize);
        }
        TipOf(number, tip, words);
        return clicked;
    }

    /// <summary>A small icon at the end of a row or a field, as the eye in a tree.</summary>
    public bool Mark(string id, string icon, Color? color = null, string? tip = null, int size = IconSize) => Mark(IdOf(id), icon, color, tip, size);

    internal bool Mark(ulong number, string icon, Color? color, string? tip, int size = IconSize)
    {
        var clicked = Clicks(number);
        using (Opened(new Declaration { Id = Name(number), Capture = true, PreserveFocus = true })) Icon(icon, IsOver(number) ? Shades.Text : color ?? Shades.Quiet, size);
        TipOf(number, tip);
        return clicked;
    }

    /// <summary>Pages of one place, chosen by their names.</summary>
    public bool Tabs(string id, ref int chosen, params ReadOnlySpan<string> names)
    {
        var before = chosen;
        using (Scope(id))
        using (Row(Shades.RowHeight, 4, grow: false))
            for (var index = 0; index < names.Length; index++)
                if (Tool(names[index], null, names[index], raised: index == chosen) && index != chosen) chosen = index;
        if (chosen != before) Again();
        return chosen != before;
    }

    /// <summary>One of a few, all of which are seen: each a button with its words.</summary>
    public bool OneOfFew(string id, ref int chosen, IReadOnlyList<string> names)
    {
        var before = chosen;
        using (Scope(id))
        using (Row(FieldHeight, 8, grow: false))
            for (var index = 0; index < names.Count; index++)
                if (Tool(names[index], null, names[index], on: index == before, raised: true)) chosen = index;
        return chosen != before;
    }

    /// <summary>A bar of tools at the top of a panel.</summary>
    public Part Bar() => Row(Shades.BarHeight, 4, 6, Shades.Panel);

    private Part Pressable(ulong number, bool enabled, Color fill, float height, int padding, int gap, Sizing width)
    {
        var isOver = enabled && IsOver(number);
        if (isOver) fill = fill.A == 0 ? Shades.Hover : Color.Mix(fill, IsHeld(number) ? Shades.Window : Shades.Text, 0.12f);
        return Opened(new Declaration
        {
            Id = Name(number), Width = width, Height = Sizing.Fixed(height), Padding = Padding.Xy((ushort)padding, 0), Gap = (ushort)gap, AlignX = AlignX.CenterX, AlignY = AlignY.CenterY,
            BackgroundColor = Of(fill), CornerRadius = Corners.All(Shades.FieldRound), Capture = true, PreserveFocus = true, Border = EdgeOf(fill.A > 0),
        });
    }

    /// <summary>The edge of a field or a button where the theme has one, or one of this colour.</summary>
    internal Border EdgeOf(bool drawn, Color? color = null) => drawn && (Shades.Edges || color is not null)
        ? new Border { Color = Of(color ?? Shades.Edge), Width = Padding.All(1) } : default;
}
