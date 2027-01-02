// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Workbench.Look;

namespace Fluxion.Workbench.Interface;

/// <summary>A theme's colours and sizes by what the interface needs them for. All that is drawn takes them from here; a
/// plugin's own colours are found by their names in <see cref="Theme"/>.</summary>
public sealed class Shades(Theme theme)
{
    private const float CardShare = 0.33f, CardHeadShare = 0.8f, SideShare = 0.6f, WellHoverShare = 0.2f;

    public Theme Theme { get; } = theme;

    /// <summary>The ground of the window.</summary>
    public Color Window { get; } = theme[Ink.Window];
    /// <summary>The ground of fields and of wells in a panel.</summary>
    public Color Well { get; } = theme[Ink.Field];
    public Color Panel { get; } = theme[Ink.Panel];
    public Color Menu { get; } = theme[Ink.Menu];
    public Color Raised { get; } = theme[Ink.Raised];
    public Color Hover { get; } = theme[Ink.Hover];
    /// <summary>The ground of a field under the pointer. It stays darker than a card, which the field would else be lost in.</summary>
    public Color WellHover { get; } = Color.Mix(theme[Ink.Field], theme[Ink.Hover], WellHoverShare);
    public Color Picked { get; } = theme[Ink.Picked];
    /// <summary>What is round a picture that does not fill its place.</summary>
    public Color Around { get; } = theme[Ink.Around];
    public Color Line { get; } = theme[Ink.Line];
    /// <summary>The line that the knob of a slider goes along: as dark as a field, or where those have an edge as light as what parts two things.</summary>
    public Color Groove { get; } = theme[theme.SizeOf(Size.FieldEdge) > 0 ? Ink.Line : Ink.Field];
    public Color Card { get; } = Color.Mix(theme[Ink.Panel], theme[Ink.Raised], CardShare);
    public Color CardHead { get; } = Color.Mix(theme[Ink.Panel], theme[Ink.Raised], CardHeadShare);
    /// <summary>A list beside the main part of a panel, a little darker than it.</summary>
    public Color Side { get; } = Color.Mix(theme[Ink.Window], theme[Ink.Panel], SideShare);
    public Color Text { get; } = theme[Ink.Text];
    public Color Quiet { get; } = theme[Ink.Quiet];
    public Color Off { get; } = theme[Ink.Off];
    public Color Accent { get; } = theme[Ink.Accent];
    /// <summary>The accent as words.</summary>
    public Color AccentText { get; } = theme[Ink.AccentText];
    public Color OnAccent { get; } = theme[Ink.OnAccent];
    public Color Done { get; } = theme[Ink.Done];
    public Color Warning { get; } = theme[Ink.Warning];
    public Color Fault { get; } = theme[Ink.Fault];
    public Color Edge { get; } = theme[Ink.Edge];
    public Color X { get; } = theme[Ink.X];
    public Color Y { get; } = theme[Ink.Y];
    public Color Z { get; } = theme[Ink.Z];
    public Color W { get; } = theme[Ink.W];
    /// <summary>Behind words that stand on a picture.</summary>
    public Color Plate { get; } = theme[Ink.Plate];
    public Color Shadow { get; } = theme[Ink.Shadow];

    public float Round { get; } = (float)theme.SizeOf(Size.Corner);
    public float SmallRound { get; } = (float)theme.SizeOf(Size.SmallCorner);
    /// <summary>The corners of fields and buttons, between those two.</summary>
    public float FieldRound { get; } = (float)(theme.SizeOf(Size.Corner) + theme.SizeOf(Size.SmallCorner)) / 2;
    public float RowHeight { get; } = (float)theme.SizeOf(Size.Row);
    public float FieldHeight => RowHeight - 2;
    public float TabHeight { get; } = (float)theme.SizeOf(Size.Tab);
    public float TitleHeight { get; } = (float)theme.SizeOf(Size.TitleBar);
    public float BarHeight { get; } = (float)theme.SizeOf(Size.ToolBar);
    public float StatusHeight { get; } = (float)theme.SizeOf(Size.Status);
    public int TextSize { get; } = (int)theme.SizeOf(Size.Text);
    public int SmallTextSize { get; } = (int)theme.SizeOf(Size.SmallText);
    public int HeadTextSize { get; } = (int)theme.SizeOf(Size.HeadText);
    public int Indent { get; } = (int)theme.SizeOf(Size.Indent);
    /// <summary>Fields, buttons and cards have an edge drawn round them, as with high contrast.</summary>
    public bool Edges { get; } = theme.SizeOf(Size.FieldEdge) > 0;
    /// <summary>Panels have one.</summary>
    public bool PanelEdges { get; } = theme.SizeOf(Size.PanelEdge) > 0;
}
