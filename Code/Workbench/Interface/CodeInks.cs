// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Workbench.Look;

namespace Fluxion.Workbench.Interface;

/// <summary>A part of a line in one colour.</summary>
/// <param name="Ink">The name of the colour in the theme, one of <see cref="Ink"/>'s for code.</param>
public readonly record struct CodeRun(int Start, int Length, string Ink);

/// <summary>Says which colours the words of a language have.</summary>
public abstract class CodeInks
{
    /// <summary>Tells the parts of a line that have a colour, from the left; what lies between has that of the text.</summary>
    /// <param name="state">What the line before it left open, as a remark over several lines; nought at first.</param>
    /// <returns>What this one leaves open.</returns>
    public abstract int Paint(string line, int state, List<CodeRun> runs);
}

/// <summary>The lines of a text with their colours. A line is looked at again only when it is another, or follows on something else than it did.</summary>
internal sealed class PaintedLines
{
    internal sealed record Line(int Before, int After, IReadOnlyList<(string Words, string Ink)> Parts);

    private readonly CodeWork _work;
    private readonly CodeInks? _inks;
    private readonly List<Line?> _lines = [];
    private readonly List<CodeRun> _runs = [];
    /// <summary>Up to here they are as they have to be.</summary>
    private int _known;

    public PaintedLines(CodeWork work, CodeInks? inks)
    {
        (_work, _inks) = (work, inks);
        _lines.AddRange(new Line?[work.Lines.Count]);
        work.Spliced += Splice;
    }

    private void Splice(int first, int gone, int come)
    {
        _lines.RemoveRange(first, gone);
        _lines.InsertRange(first, new Line?[come]);
        _known = Math.Min(_known, first);
        _longest = null;
    }

    /// <summary>How many letters wide the longest line is.</summary>
    public int Longest => _longest ??= _work.Lines.Max(static line => CodeWork.WidthTo(line, line.Length));
    private int? _longest;

    public Line this[int line]
    {
        get
        {
            for (; _known <= line; _known++)
            {
                var before = _known == 0 ? 0 : _lines[_known - 1]!.After;
                if (_lines[_known]?.Before != before) _lines[_known] = Painted(_work.Lines[_known], before);
            }
            return _lines[line]!;
        }
    }

    private Line Painted(string line, int before)
    {
        _runs.Clear();
        var after = _inks?.Paint(line, before, _runs) ?? 0;
        var parts = new List<(string, string)>();
        var at = 0;
        foreach (var run in _runs)
        {
            if (run.Start > at) parts.Add((CodeWork.Shown(line, at, run.Start), Ink.Text));
            parts.Add((CodeWork.Shown(line, run.Start, run.Start + run.Length), run.Ink));
            at = run.Start + run.Length;
        }
        if (at < line.Length) parts.Add((CodeWork.Shown(line, at, line.Length), Ink.Text));
        return new(before, after, parts);
    }
}
