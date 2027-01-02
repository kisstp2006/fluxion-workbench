// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Graphics;
using Fluxion.RendererCore.UI;
using Fluxion.Workbench.Look;

namespace Fluxion.Workbench.Interface;

/// <summary>What a page asks of who shows it.</summary>
public sealed class MarkdownLook
{
    /// <summary>The picture that a page names; none where it is null or not there.</summary>
    public Func<string, PictureId>? Picture { get; init; }
    /// <summary>The colours of a language that code is in, as the page names it; plain where it is null.</summary>
    public Func<string, CodeInks?>? Inks { get; init; }
    /// <summary>What is said of a link while the pointer is on it.</summary>
    public Func<string, string?>? LinkTip { get; init; }
}

public sealed unsafe partial class PanelUi
{
    private const int TitleSize = 22, PartSize = 17, BlockGap = 12, LineGap = 4, AboveHeading = 10, ItemInset = 18, DotSize = 5, NumberRoom = 20, CodeInset = 12, CellInset = 10;
    private const float WidestColumn = 220;

    /// <summary>A page of text. Only what is in a <see cref="Scroll"/> around it scrolls.</summary>
    /// <returns>Where the link leads that was pressed; null while none is.</returns>
    public string? Markdown(string id, MarkdownText text, MarkdownLook look)
    {
        string? pressed = null;
        using var scope = Scope(id);
        using var page = Column(gap: BlockGap);
        foreach (var (number, block) in text.Blocks.Index())
            using (Scope(number.ToString(System.Globalization.CultureInfo.InvariantCulture)))
                switch (block.Kind)
                {
                    case BlockKind.Heading:
                        if (block.Level > 1 && number > 0) Space(AboveHeading);
                        using (Opened(new Declaration { Id = Name(IdOf(HeadingId)), Width = Sizing.Grow() }))
                            Say(block.Plain, Shades.Text, StrongFont, block.Level switch { 1 => TitleSize, 2 => PartSize, _ => Shades.HeadTextSize });
                        break;
                    case BlockKind.Words:
                        Words(block, Shades.Text, look, ref pressed);
                        break;
                    case BlockKind.Item:
                        using (Opened(new Declaration { Width = Sizing.Grow(), Gap = 8, Padding = new Padding { Left = (ushort)(block.Level * ItemInset + 4) } }))
                        {
                            using (Opened(new Declaration { Width = Sizing.Fixed(block.Number is null ? DotSize + 3 : NumberRoom), Height = block.Number is null ? Sizing.Fixed(LineHeight) : Sizing.Fit(), AlignY = AlignY.CenterY }))
                                if (block.Number is { } counted) Say(counted + ".", Shades.Quiet, StrongFont, TextSize);
                                else Raw.Empty(new Declaration { Width = Sizing.Fixed(DotSize), Height = Sizing.Fixed(DotSize), CornerRadius = Corners.All(DotSize / 2f), BackgroundColor = Of(Shades.Quiet) });
                            using (Column()) Words(block, Shades.Text, look, ref pressed);
                        }
                        break;
                    case BlockKind.Code:
                        CodeBlock(block, look);
                        break;
                    case BlockKind.Quote:
                        using (Opened(new Declaration { Width = Sizing.Grow(), BackgroundColor = Of(Shades.Card), CornerRadius = Corners.All(Shades.Round), Padding = Padding.Xy(CodeInset, 10), Gap = 10 }))
                        {
                            Icon(Icons.InfoCircle, Shades.Accent);
                            using (Column()) Words(block, Shades.Text, look, ref pressed);
                        }
                        break;
                    case BlockKind.Table:
                        Table(block, look, ref pressed);
                        break;
                    case BlockKind.Picture:
                        if (look.Picture?.Invoke(block.Name) is { IsNone: false } picture) Picture(picture, round: Shades.Round);
                        if (block.Plain.Length > 0) Paragraph(block.Plain);
                        break;
                    case BlockKind.Rule:
                        Rule();
                        break;
                }
        return pressed;
    }

    private const string HeadingId = "heading";

    /// <summary>Scrolls so that a heading of a page is the first thing seen; to its beginning where no heading is meant, or there is none of that name.</summary>
    /// <param name="scroll">The id of the <see cref="Scroll"/> that the page is right in.</param>
    /// <returns>False while the page is not laid out yet: then it is to be asked for again in the next frame.</returns>
    public bool GoTo(string scroll, string id, MarkdownText text, string? anchor)
    {
        var outer = IdOf(scroll);
        if (!Raw.ScrollOf(_text[outer], out var place) || BoxOf(outer) is not { } seen) return false;
        var found = anchor is null ? -1 : text.Blocks.ToList().FindIndex(block => block.Kind == BlockKind.Heading && block.Anchor == anchor);
        if (found < 0)
        {
            Raw.ScrollTo(_text[outer], 0, 0);
            return true;
        }
        Box? heading;
        using (Scope(id))
        using (Scope(found.ToString(System.Globalization.CultureInfo.InvariantCulture))) heading = BoxOf(HeadingId);
        if (heading is not { } box) return false;
        Raw.ScrollTo(_text[outer], 0, place.Position.Y + (box.Y - seen.Y - BlockGap) * Scale);
        return true;
    }

    private float LineHeight => MathF.Round(TextSize * 1.4f);

    private void Words(MarkdownBlock block, Color color, MarkdownLook look, ref string? pressed)
    {
        if (!block.IsMixed)
        {
            Paragraph(block.Plain, color);
            return;
        }
        using var lines = Wrapped((int)MathF.Max(WidthOf(" "), 3), LineGap);
        foreach (var (number, word) in block.Words.Index())
        {
            if (word.Runs is [var only])
            {
                Run(number, only, color, look, ref pressed);
                continue;
            }
            using (Opened(new Declaration { AlignY = AlignY.CenterY }))
                foreach (var (place, run) in word.Runs.Index()) Run((number << 8) + place, run, color, look, ref pressed);
        }
    }

    private void Run(int number, in MarkdownRun run, Color color, MarkdownLook look, ref string? pressed)
    {
        switch (run.Kind)
        {
            case RunKind.Code:
                using (Opened(new Declaration { Padding = Padding.Xy(4, 1), CornerRadius = Corners.All(3), BackgroundColor = Of(Shades.Text with { A = BadgeVeil }) })) Say(run.Words, color, CodeFont, TextSize);
                break;
            case RunKind.Key:
                using (Opened(new Declaration { Padding = Padding.Xy(6, 1), CornerRadius = Corners.All(3), BackgroundColor = Of(Shades.Raised), Border = new Border { Color = Of(Shades.Line), Width = Padding.All(1) } }))
                    Say(run.Words, color, PlainFont, SmallTextSize);
                break;
            case RunKind.Link:
                var id = IdOf("link" + number);
                if (Clicks(id)) pressed = run.Target;
                using (Opened(new Declaration { Id = Name(id), Capture = true, Cursor = Cursor.PointingHand }))
                    Say(run.Words, IsOver(id) ? Color.Mix(Shades.Accent, Shades.Text, 0.4f) : Shades.AccentText, PlainFont, TextSize);
                if (look.LinkTip?.Invoke(run.Target ?? "") is { Length: > 0 } tip) TipOf(id, tip, null);
                break;
            default:
                Say(run.Words, color, run.Kind switch { RunKind.Strong => StrongFont, RunKind.Slanted => SlantedFont, _ => PlainFont }, TextSize);
                break;
        }
    }

    private void CodeBlock(MarkdownBlock block, MarkdownLook look)
    {
        var (inks, state, runs) = (look.Inks?.Invoke(block.Name), 0, new List<CodeRun>());
        using var plate = Column(padding: CodeInset, fill: Shades.Well, round: Shades.Round, line: Shades.Line);
        foreach (var line in block.Lines)
            using (Row(LineHeight, 0))
            {
                runs.Clear();
                state = inks?.Paint(line, state, runs) ?? 0;
                var at = 0;
                foreach (var run in runs)
                {
                    if (run.Start > at) Code(line[at..run.Start]);
                    Code(line.Substring(run.Start, run.Length), Shades.Theme[run.Ink]);
                    at = run.Start + run.Length;
                }
                if (at < line.Length) Code(line[at..]);
            }
    }

    /// <summary>How wide words with marks are that stand in one line.</summary>
    private float WidthOf(MarkdownBlock words)
    {
        if (!words.IsMixed) return WidthOf(words.Plain, strong: true);
        const int AroundMark = 12;
        return words.Words.Sum(word => word.Runs.Sum(run => run.Kind is RunKind.Code or RunKind.Key ? WidthOf(run.Words, CodeFont) + AroundMark : WidthOf(run.Words, strong: true))) + (words.Words.Count - 1) * MathF.Max(WidthOf(" "), LineGap);
    }

    /// <summary>Each column is as wide as its words, and the last one takes the rest.</summary>
    private void Table(MarkdownBlock block, MarkdownLook look, ref string? pressed)
    {
        if (block.Rows.Count == 0) return;
        // The last one has what is left, so that nobody has to measure its long words.
        float[] widths = [.. Enumerable.Range(0, block.Rows.Max(static row => row.Count) - 1).Select(column => MathF.Min(block.Rows.Max(row => column < row.Count ? WidthOf(row[column]) : 0), WidestColumn) + 2 * CellInset)];
        using var table = Column(round: Shades.Round, line: Shades.Line);
        foreach (var (number, row) in block.Rows.Index())
        {
            if (number > 0) Rule();
            using var line = Opened(new Declaration { Width = Sizing.Grow(), BackgroundColor = Of(number == 0 ? Shades.CardHead : Shades.Card) });
            foreach (var (column, cell) in row.Index())
                using (Scope($"{number}.{column}"))
                using (Opened(new Declaration { Width = column == widths.Length ? Sizing.Grow() : Sizing.Fixed(widths[column]), Padding = Padding.Xy(CellInset, 6) }))
                    if (number == 0) Say(cell.Plain, Shades.Quiet, StrongFont, SmallTextSize);
                    else using (Column()) Words(cell, Shades.Text, look, ref pressed);
        }
    }
}
