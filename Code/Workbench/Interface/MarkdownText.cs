// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text;

namespace Fluxion.Workbench.Interface;

/// <summary>What a run of words in a page is.</summary>
public enum RunKind { Plain, Strong, Slanted, Code, Key, Link }

/// <summary>Words of one kind. A link's words are parted, so that a long one goes on in a new line.</summary>
/// <param name="Target">Where a link leads, as the page says it.</param>
public readonly record struct MarkdownRun(string Words, RunKind Kind, string? Target = null);

/// <summary>What stands together between two spaces: <c>**Speed**,</c> is two runs, and no line ends between them.</summary>
public sealed class MarkdownWord(IReadOnlyList<MarkdownRun> runs)
{
    public IReadOnlyList<MarkdownRun> Runs { get; } = runs;
}

public enum BlockKind { Words, Heading, Item, Code, Quote, Table, Picture, Rule }

/// <summary>One thing of a page, below the one before it.</summary>
public sealed record MarkdownBlock(BlockKind Kind)
{
    /// <summary>1 to 4 for a heading; how deep an item of a list stands, from 0.</summary>
    public int Level { get; init; }
    /// <summary>What a link leads to a heading by, <c>page#sockets</c>: what stands behind it in braces, <c>## Sockets {#sockets}</c>, or its words in small letters.</summary>
    public string Anchor { get; init; } = "";
    /// <summary>The number of an item in a list that counts; null for a dot.</summary>
    public int? Number { get; init; }
    public IReadOnlyList<MarkdownWord> Words { get; init; } = [];
    /// <summary>The same without any marks: all there is of a picture's words, and of a text that has none.</summary>
    public string Plain { get; init; } = "";
    /// <summary>Whether some of its words are of another kind than <see cref="RunKind.Plain"/>.</summary>
    public bool IsMixed { get; init; }
    /// <summary>The lines of code.</summary>
    public IReadOnlyList<string> Lines { get; init; } = [];
    /// <summary>The language of code, <c>csharp</c>; where a picture is.</summary>
    public string Name { get; init; } = "";
    /// <summary>The cells of a table, the first row its heads.</summary>
    public IReadOnlyList<IReadOnlyList<MarkdownBlock>> Rows { get; init; } = [];
}

/// <summary>A text in Markdown, ready to be drawn by <see cref="PanelUi.Markdown"/>. It knows headings, paragraphs, lists, tables, quotes, code, pictures on a line of their
/// own, links, <c>**strong**</c>, <c>*slanted*</c>, <c>`code`</c> and keys as <c>&lt;kbd>Ctrl+S&lt;/kbd></c>; anything else stays as it is written.</summary>
public sealed class MarkdownText
{
    private const string Fence = "```", KeyStart = "<kbd>", KeyEnd = "</kbd>";
    private const int DeepestHeading = 4, SpacesOfLevel = 2, MostSpacesOfNumber = 4;
    private const string Marks = @"\`*_[]<>#|!-.+", MarksAnywhere = @"\`*_[]<|", MarksAtStart = "#->.+";

    public IReadOnlyList<MarkdownBlock> Blocks { get; }
    /// <summary>Its first heading; empty where it has none.</summary>
    public string Title { get; }

    /// <summary>Whether its words hold these, in capitals or not.</summary>
    public bool Holds(string words) => Blocks.Any(block => Holds(block, words));

    private static bool Holds(MarkdownBlock block, string words) => block.Plain.Contains(words, StringComparison.CurrentCultureIgnoreCase)
        || block.Lines.Any(line => line.Contains(words, StringComparison.CurrentCultureIgnoreCase)) || block.Rows.Any(row => row.Any(cell => Holds(cell, words)));

    public MarkdownText(string text)
    {
        var blocks = new List<MarkdownBlock>();
        var paragraph = new StringBuilder();
        string[] lines = text.ReplaceLineEndings("\n").Split('\n');
        for (var at = 0; at < lines.Length; at++)
        {
            var (line, bare) = (lines[at], lines[at].Trim());
            if (bare.StartsWith(Fence, StringComparison.Ordinal))
            {
                End();
                var first = at + 1;
                for (at = first; at < lines.Length && lines[at].Trim() != Fence;) at++;
                blocks.Add(new(BlockKind.Code) { Name = bare[Fence.Length..], Lines = lines[first..Math.Min(at, lines.Length)] });
            }
            else if (bare.Length == 0) End();
            else if (HeadingOf(bare) is var level and > 0) Put(Heading(bare[level..].Trim(), level));
            else if (bare is "---" or "***") Put(new(BlockKind.Rule));
            else if (bare.StartsWith('|'))
            {
                End();
                var rows = new List<IReadOnlyList<MarkdownBlock>>();
                for (; at < lines.Length && lines[at].TrimStart().StartsWith('|'); at++)
                    if (!IsBelowHeads(lines[at])) rows.Add([.. CellsOf(lines[at].Trim()).Select(static cell => Of(BlockKind.Words, cell))]);
                at--;
                blocks.Add(new(BlockKind.Table) { Rows = rows });
            }
            else if (bare.StartsWith("![", StringComparison.Ordinal) && bare.EndsWith(')') && bare.IndexOf("](", StringComparison.Ordinal) is var middle and > 0)
                Put(new(BlockKind.Picture) { Plain = bare[2..middle], Name = bare[(middle + 2)..^1] });
            else if (ItemOf(bare) is { } item) Put(Of(BlockKind.Item, Joined(item.Words, lines, ref at)) with { Level = (line.Length - line.TrimStart().Length) / SpacesOfLevel, Number = item.Number });
            else if (bare.StartsWith('>'))
            {
                End();
                var words = bare[1..].Trim();
                while (at + 1 < lines.Length && lines[at + 1].TrimStart().StartsWith('>')) words += " " + lines[++at].TrimStart()[1..].Trim();
                blocks.Add(Of(BlockKind.Quote, words));
            }
            else paragraph.Append(paragraph.Length > 0 ? " " : "").Append(bare);
        }
        End();
        Blocks = blocks;
        Title = blocks.FirstOrDefault(static block => block.Kind == BlockKind.Heading)?.Plain ?? "";

        void Put(MarkdownBlock block)
        {
            End();
            blocks.Add(block);
        }

        void End()
        {
            if (paragraph.Length > 0) blocks.Add(Of(BlockKind.Words, paragraph.ToString()));
            paragraph.Clear();
        }
    }

    /// <summary>Has nothing in it read as a mark, for words of others that are put into a page.</summary>
    public static string Escaped(string words)
    {
        // "#", "-" and the like are marks only where a line begins with them, as is the full stop after the number of a list.
        var start = words.TakeWhile(static letter => letter == ' ' || char.IsAsciiDigit(letter)).Count();
        return string.Concat(words.Select((letter, at) => letter is '\n' or '\r' ? " " : MarksAnywhere.Contains(letter) || at == start && MarksAtStart.Contains(letter) ? "\\" + letter : letter.ToString()));
    }

    private static MarkdownBlock Heading(string words, int level)
    {
        const string start = "{#";
        if (words.EndsWith('}') && words.LastIndexOf(start, StringComparison.Ordinal) is var from and > 0)
            return Of(BlockKind.Heading, words[..from].TrimEnd()) with { Level = level, Anchor = words[(from + start.Length)..^1] };
        var heading = Of(BlockKind.Heading, words);
        return heading with { Level = level, Anchor = string.Join('-', heading.Plain.ToLowerInvariant().Split([' ', ',', '.', ':', '?', '!'], StringSplitOptions.RemoveEmptyEntries)) };
    }

    private static int HeadingOf(string line)
    {
        var level = line.TakeWhile(static letter => letter == '#').Count();
        return level <= DeepestHeading && level < line.Length && line[level] == ' ' ? level : 0;
    }

    private static (string Words, int? Number)? ItemOf(string line)
    {
        if (line.StartsWith("- ", StringComparison.Ordinal) || line.StartsWith("* ", StringComparison.Ordinal)) return (line[2..], null);
        var point = line.IndexOf(". ", StringComparison.Ordinal);
        return point is > 0 and <= MostSpacesOfNumber && int.TryParse(line.AsSpan(0, point), out var number) ? (line[(point + 2)..], number) : null;
    }

    /// <summary>An item goes on in the lines below it that are set in.</summary>
    private static string Joined(string words, string[] lines, ref int at)
    {
        while (at + 1 < lines.Length && lines[at + 1].StartsWith("  ", StringComparison.Ordinal) && lines[at + 1].Trim() is { Length: > 0 } next && ItemOf(next) is null && !next.StartsWith(Fence, StringComparison.Ordinal))
            (words, at) = (words + " " + next, at + 1);
        return words;
    }

    private static bool IsBelowHeads(string line) => line.Contains('-') && line.All(static letter => letter is '|' or '-' or ':' or ' ');

    private static IEnumerable<string> CellsOf(string line)
    {
        var cell = new StringBuilder();
        for (var at = 1; at < line.Length; at++)
        {
            if (line[at] == '\\' && at + 1 < line.Length) cell.Append(line[at]).Append(line[++at]);
            else if (line[at] != '|') cell.Append(line[at]);
            else
            {
                yield return cell.ToString().Trim();
                cell.Clear();
            }
        }
        if (cell.ToString().Trim() is { Length: > 0 } last) yield return last;
    }

    private static MarkdownBlock Of(BlockKind kind, string text)
    {
        var runs = RunsOf(text);
        return new(kind) { Words = WordsOf(runs), Plain = string.Concat(runs.Select(static run => run.Words)), IsMixed = runs.Any(static run => run.Kind != RunKind.Plain) };
    }

    private static List<MarkdownRun> RunsOf(string text)
    {
        var (runs, plain) = (new List<MarkdownRun>(), new StringBuilder());
        for (var at = 0; at < text.Length;)
        {
            if (text[at] == '\\' && at + 1 < text.Length && Marks.Contains(text[at + 1]))
            {
                plain.Append(text[at + 1]);
                at += 2;
            }
            else if (RunAt(text, at) is { } found)
            {
                End();
                runs.Add(found.Run);
                at = found.End;
            }
            else plain.Append(text[at++]);
        }
        End();
        return runs;

        void End()
        {
            if (plain.Length > 0) runs.Add(new(plain.ToString(), RunKind.Plain));
            plain.Clear();
        }
    }

    private static (MarkdownRun Run, int End)? RunAt(string text, int at) =>
        Between(text, at, "**", "**", RunKind.Strong) ?? Between(text, at, "`", "`", RunKind.Code) ?? Between(text, at, KeyStart, KeyEnd, RunKind.Key) ?? LinkAt(text, at) ?? SlantedAt(text, at);

    private static (MarkdownRun Run, int End)? Between(string text, int at, string start, string end, RunKind kind)
    {
        if (string.CompareOrdinal(text, at, start, 0, start.Length) != 0) return null;
        var (from, to) = (at + start.Length, text.IndexOf(end, Math.Min(at + start.Length, text.Length), StringComparison.Ordinal));
        return to > from ? (new(text[from..to], kind), to + end.Length) : null;
    }

    /// <summary>A star in a sum or a name with a line in it is none.</summary>
    private static (MarkdownRun Run, int End)? SlantedAt(string text, int at) =>
        text[at] is '*' or '_' && (at == 0 || !char.IsLetterOrDigit(text[at - 1])) && Between(text, at, text[at].ToString(), text[at].ToString(), RunKind.Slanted) is { } found
            && found.Run.Words[0] != ' ' && found.Run.Words[^1] != ' ' && (found.End == text.Length || !char.IsLetterOrDigit(text[found.End])) ? found : null;

    private static (MarkdownRun Run, int End)? LinkAt(string text, int at)
    {
        if (text[at] != '[' || text.IndexOf("](", at, StringComparison.Ordinal) is not (var middle and > 0) || text.IndexOf(')', middle) is not (var end and > 0)) return null;
        return (new(text[(at + 1)..middle], RunKind.Link, text[(middle + 2)..end]), end + 1);
    }

    private static List<MarkdownWord> WordsOf(List<MarkdownRun> runs)
    {
        var (words, word) = (new List<MarkdownWord>(), new List<MarkdownRun>());
        foreach (var run in runs)
        {
            // Code and keys are never parted.
            if (run.Kind is RunKind.Code or RunKind.Key)
            {
                word.Add(run);
                continue;
            }
            foreach (var (number, part) in run.Words.Split(' ').Index())
            {
                if (number > 0) End();
                if (part.Length > 0) word.Add(run with { Words = part });
            }
        }
        End();
        return words;

        void End()
        {
            if (word.Count > 0) words.Add(new([.. word]));
            word.Clear();
        }
    }
}
