// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Platform;

namespace Fluxion.Workbench.Interface;

/// <summary>A text after something was done to it.</summary>
/// <param name="Step">Changes of the same number are one step to take back, as the letters of a word are.</param>
public readonly record struct CodeChange(string Text, int Step);

/// <summary>A text that is worked on: its lines, where the caret stands, what is marked, and what the keys do to it. It knows nothing of how it is drawn, which
/// <see cref="CodePane"/> does. A line ends in <c>\n</c>.</summary>
public sealed class CodeWork
{
    /// <summary>So many letters deeper is each level, and so far apart are the stops of a tab.</summary>
    public const int Indent = 4;
    private const char LineEnd = '\n', Tab = '\t', Opens = '{', Closes = '}';
    private const string Pairs = "(){}[]";
    /// <summary>The other one of a pair is looked for so far away.</summary>
    private const int PairReach = 20_000;

    /// <summary>What goes on with the change before it.</summary>
    private enum Act { Alone, Typing, Erasing }

    private readonly List<string> _lines = [""];
    private readonly List<int> _starts = [0];
    private Act _act;
    private int _step;
    /// <summary>Where the caret would be on a longer line, while it goes up and down; below nought for where it is.</summary>
    private int _wished = -1;

    public CodeWork(string text = "") => Put(text);

    public string Text { get; private set; } = "";
    public IReadOnlyList<string> Lines => _lines;
    public bool IsReadOnly { get; set; }
    /// <summary>What a line begins with that is only said to people.</summary>
    public string Remark { get; init; } = "//";
    /// <summary>How many lines are in sight, by which a page is gone up and down.</summary>
    public int LinesSeen { get; set; } = 1;

    public int Caret { get; private set; }
    /// <summary>Where what is marked begins; the caret is its other end.</summary>
    public int Anchor { get; private set; }
    public (int Start, int End) Marked => (Math.Min(Caret, Anchor), Math.Max(Caret, Anchor));
    public bool HasMarked => Caret != Anchor;
    public string MarkedText => Text[Marked.Start..Marked.End];

    /// <summary>The person changed the text. It is not told of what <see cref="Put"/> does.</summary>
    public event Action<CodeChange>? Changed;
    /// <summary>Lines are others from this one on: so many went, and so many came.</summary>
    internal event Action<int, int, int>? Spliced;
    /// <summary>The caret is to be seen, as after a key.</summary>
    internal bool WantsCaretSeen { get; set; }
    /// <summary>The keys are to go to it.</summary>
    internal bool WantsKeys { get; set; }
    /// <summary>Is asked about a key first, and says whether it was for it.</summary>
    internal Func<Key, Mods, bool>? Asks { get; set; }

    // ---- Places

    public int LineOf(int at) => _starts.BinarySearch(at) is var line && line >= 0 ? line : ~line - 1;
    public int ColumnOf(int at) => at - _starts[LineOf(at)];
    public int PlaceOf(int line, int column)
    {
        line = Math.Clamp(line, 0, _lines.Count - 1);
        return _starts[line] + Math.Clamp(column, 0, _lines[line].Length);
    }

    /// <summary>How many letters wide a line is up to a column: a tab goes to its next stop.</summary>
    internal static int WidthTo(string line, int column)
    {
        var width = 0;
        for (var at = 0; at < column; at++) width += line[at] == Tab ? Indent - width % Indent : 1;
        return width;
    }

    /// <summary>The column that is so many letters from the left, or nearest to it.</summary>
    internal static int ColumnAt(string line, double width)
    {
        const double Nearer = 0.5;
        var (at, passed) = (0, 0);
        for (; at < line.Length; at++)
        {
            var wide = line[at] == Tab ? Indent - passed % Indent : 1;
            if (width < passed + wide * Nearer) break;
            passed += wide;
        }
        return at;
    }

    /// <summary>A line as it is seen, with room in place of its tabs.</summary>
    internal static string Shown(string line, int from, int to)
    {
        if (!line.AsSpan(from, to - from).Contains(Tab)) return line[from..to];
        var shown = new System.Text.StringBuilder();
        for (var at = from; at < to; at++)
            if (line[at] == Tab) shown.Append(' ', WidthTo(line, at + 1) - WidthTo(line, at));
            else shown.Append(line[at]);
        return shown.ToString();
    }

    private int Next(int at) => at >= Text.Length ? at : at + (char.IsHighSurrogate(Text[at]) && at + 1 < Text.Length ? 2 : 1);
    private int Before(int at) => at <= 0 ? 0 : at - (char.IsLowSurrogate(Text[at - 1]) && at > 1 ? 2 : 1);

    private enum Sort { Room, Word, Mark }
    private static Sort SortOf(char letter) => char.IsWhiteSpace(letter) ? Sort.Room : char.IsLetterOrDigit(letter) || letter == '_' ? Sort.Word : Sort.Mark;

    private int NextWord(int at)
    {
        if (at >= Text.Length) return at;
        for (var sort = SortOf(Text[at]); at < Text.Length && SortOf(Text[at]) == sort && sort != Sort.Room;) at++;
        for (var begins = at; at < Text.Length && SortOf(Text[at]) == Sort.Room; at++)
            if (Text[at] == LineEnd) return at == begins ? at + 1 : at;
        return at;
    }

    private int WordBefore(int at)
    {
        for (var begins = at; at > 0 && SortOf(Text[at - 1]) == Sort.Room; at--)
            if (Text[at - 1] == LineEnd) return at == begins ? at - 1 : at;
        if (at == 0) return 0;
        for (var sort = SortOf(Text[at - 1]); at > 0 && SortOf(Text[at - 1]) == sort;) at--;
        return at;
    }

    /// <summary>The bracket at the caret and the one that goes with it; null where there is none.</summary>
    public (int One, int Other)? PairAtCaret()
    {
        foreach (var at in (ReadOnlySpan<int>)[Caret, Caret - 1])
        {
            if ((uint)at >= (uint)Text.Length || Pairs.IndexOf(Text[at]) is not (>= 0 and var which)) continue;
            var (own, other, way, depth) = (Text[at], Pairs[which ^ 1], (which & 1) == 0 ? 1 : -1, 0);
            for (var next = at; (uint)next < (uint)Text.Length && Math.Abs(next - at) < PairReach; next += way)
            {
                if (Text[next] == own) depth++;
                else if (Text[next] == other && --depth == 0) return (at, next);
            }
        }
        return null;
    }

    // ---- The caret

    /// <param name="marks">Whether what lies between is marked.</param>
    public void Go(int at, bool marks = false, bool keepsWish = false)
    {
        Caret = Math.Clamp(at, 0, Text.Length);
        if (!marks) Anchor = Caret;
        if (!keepsWish) _wished = -1;
        (_act, WantsCaretSeen) = (Act.Alone, true);
    }

    /// <summary>Goes to a place as others name it, from one, and has the keys.</summary>
    public void GoTo(int line, int column = 1)
    {
        Go(PlaceOf(line - 1, column - 1));
        WantsKeys = true;
    }

    public void Mark(int from, int to)
    {
        Go(to);
        Anchor = Math.Clamp(from, 0, Text.Length);
    }

    /// <summary>The word that a place is in, or what stands there in place of one.</summary>
    internal (int Start, int End) WordAt(int at)
    {
        var line = LineOf(at);
        var (first, last) = (_starts[line], _starts[line] + _lines[line].Length);
        if (first == last) return (at, at);
        var sort = SortOf(Text[Math.Min(at, last - 1)]);
        if (at > first && sort != Sort.Word && SortOf(Text[at - 1]) == Sort.Word) (at, sort) = (at - 1, Sort.Word);
        var (start, end) = (Math.Min(at, last - 1), Math.Min(at, last - 1));
        while (start > first && SortOf(Text[start - 1]) == sort) start--;
        while (end < last && SortOf(Text[end]) == sort) end++;
        return (start, end);
    }

    private void GoLines(int lines, bool marks)
    {
        var line = LineOf(Caret);
        var wished = _wished >= 0 ? _wished : WidthTo(_lines[line], ColumnOf(Caret));
        var to = line + lines;
        if (to < 0) Go(0, marks);
        else if (to >= _lines.Count) Go(Text.Length, marks);
        else Go(PlaceOf(to, ColumnAt(_lines[to], wished)), marks);
        _wished = wished;
    }

    /// <summary>The first letter of the line, and its very beginning from there.</summary>
    private int Home()
    {
        var line = LineOf(Caret);
        var first = _starts[line] + DepthOf(_lines[line]);
        return Caret == first ? _starts[line] : first;
    }

    private static int DepthOf(string line) => line.Length - line.AsSpan().TrimStart().Length;

    // ---- Changing it

    /// <summary>Has another text, as after a step was taken back: the caret goes to where it is another.</summary>
    public void Put(string text)
    {
        text = text.ReplaceLineEndings("\n");
        if (text == Text) return;
        var same = Text.AsSpan().CommonPrefixLength(text);
        var after = 0;
        while (after < Math.Min(Text.Length, text.Length) - same && Text[^(after + 1)] == text[^(after + 1)]) after++;
        var isFirst = Text.Length == 0;
        Replace(same, Text.Length - after, text[same..(text.Length - after)]);
        Go(isFirst ? 0 : text.Length - after);
    }

    private void Replace(int start, int end, string with)
    {
        var (first, last) = (LineOf(start), LineOf(end));
        var lines = (_lines[first][..(start - _starts[first])] + with + _lines[last][(end - _starts[last])..]).Split(LineEnd);
        _lines.RemoveRange(first, last - first + 1);
        _lines.InsertRange(first, lines);
        _starts.RemoveRange(first + 1, _starts.Count - first - 1);
        for (var line = first; line < _lines.Count - 1; line++) _starts.Add(_starts[line] + _lines[line].Length + 1);
        Text = string.Concat(Text.AsSpan(0, start), with, Text.AsSpan(end));
        Spliced?.Invoke(first, last - first + 1, lines.Length);
    }

    /// <summary>Does something that a person asked for.</summary>
    /// <param name="act">What goes on with the last change where that was of the same sort.</param>
    private void Change(int start, int end, string with, Act act = Act.Alone, int? caret = null, int? anchor = null)
    {
        if (IsReadOnly || start == end && with.Length == 0) return;
        // A word that is begun can be taken back without the one before it.
        var beginsWord = act == Act.Typing && start > 0 && char.IsWhiteSpace(Text[start - 1]) && !char.IsWhiteSpace(with[0]);
        if (act == Act.Alone || act != _act || beginsWord) _step++;
        Replace(start, end, with);
        Go(caret ?? start + with.Length);
        if (anchor is { } other) Anchor = other;
        _act = act;
        Changed?.Invoke(new(Text, _step));
    }

    /// <summary>Puts words in place of what is marked, as pasted ones.</summary>
    public void Write(string words) => Change(Marked.Start, Marked.End, words.ReplaceLineEndings("\n"));

    /// <summary>A letter was typed.</summary>
    public void Type(string letter)
    {
        var (start, end) = Marked;
        var line = _lines[LineOf(start)];
        // What closes a level goes back to where that was opened.
        if (letter[0] == Closes && !HasMarked && ColumnOf(start) is > 0 and var column && string.IsNullOrWhiteSpace(line[..column])) start = _starts[LineOf(start)] + StopBefore(line, column);
        Change(start, end, letter, HasMarked ? Act.Alone : Act.Typing);
    }

    /// <summary>The column where the level before it begins, in the room that a line begins with.</summary>
    private static int StopBefore(string line, int column) => ColumnAt(line, (WidthTo(line, column) - 1) / Indent * Indent);

    private void Erase(bool isForth, bool word)
    {
        var (start, end) = Marked;
        if (!HasMarked)
        {
            if (isForth) end = word ? NextWord(end) : Next(end);
            else if (word) start = WordBefore(start);
            else
            {
                var (line, column) = (_lines[LineOf(start)], ColumnOf(start));
                start = column > 0 && string.IsNullOrWhiteSpace(line[..column]) ? start - column + StopBefore(line, column) : Before(start);
            }
        }
        Change(start, end, "", HasMarked || word ? Act.Alone : Act.Erasing);
    }

    /// <summary>A new line as deep as this one, or a level deeper behind what opens one.</summary>
    private void BreakLine()
    {
        var (start, end) = Marked;
        var line = _lines[LineOf(start)];
        var before = line[..ColumnOf(start)];
        var room = before[..DepthOf(before)];
        var opens = before.TrimEnd().EndsWith(Opens);
        var deeper = room + (opens ? new string(' ', Indent) : "");
        var closesNext = opens && end < Text.Length && Text[end] == Closes;
        Change(start, end, LineEnd + deeper + (closesNext ? LineEnd + room : ""), caret: start + 1 + deeper.Length);
    }

    // ---- Whole lines

    /// <summary>The lines that something marked goes through; one that is only touched by its end is none of them.</summary>
    private (int First, int Last) MarkedLines()
    {
        var (start, end) = Marked;
        var (first, last) = (LineOf(start), LineOf(end));
        return (first, last > first && _starts[last] == end ? last - 1 : last);
    }

    /// <summary>Changes each of the marked lines, and has the same marked afterwards.</summary>
    private void ChangeLines(Func<string, string> change)
    {
        var (first, last) = MarkedLines();
        string[] before = [.. _lines[first..(last + 1)]], after = [.. before.Select(change)];
        if (before.SequenceEqual(after)) return;
        var (start, end) = (_starts[first], _starts[last] + _lines[last].Length);
        var with = string.Join(LineEnd, after);
        if (HasMarked) Change(start, end, with, anchor: start);
        else Change(start, end, with, caret: start + Math.Clamp(Caret - start + after[0].Length - before[0].Length, 0, after[0].Length));
    }

    private static string Deeper(string line) => line.Length == 0 ? line : new string(' ', Indent) + line;
    private static string LessDeep(string line) => DepthOf(line) is > 0 and var depth ? line[Math.Min(depth, Math.Max(1, ColumnAt(line, Indent)))..] : line;

    /// <summary>Has the marked lines said to people only, or no longer.</summary>
    public void TurnRemarks()
    {
        var (first, last) = MarkedLines();
        var lines = _lines[first..(last + 1)].Where(static line => !string.IsNullOrWhiteSpace(line)).ToArray();
        if (lines.Length == 0) return;
        if (lines.All(line => line.AsSpan().TrimStart().StartsWith(Remark)))
            ChangeLines(line => DepthOf(line) is var depth && line.Length > depth ? line[..depth] + (line[(depth + Remark.Length)..] is [' ', ..] and var rest ? rest[1..] : line[(depth + Remark.Length)..]) : line);
        else
        {
            var depth = lines.Min(DepthOf);
            ChangeLines(line => string.IsNullOrWhiteSpace(line) ? line : $"{line[..depth]}{Remark} {line[depth..]}");
        }
    }

    private void MoveLines(int way)
    {
        var (first, last) = MarkedLines();
        if (first + way < 0 || last + way >= _lines.Count) return;
        var (from, to) = way < 0 ? (first - 1, last) : (first, last + 1);
        var moved = _lines[first..(last + 1)];
        List<string> lines = way < 0 ? [.. moved, _lines[from]] : [_lines[to], .. moved];
        var by = way < 0 ? -(_lines[from].Length + 1) : _lines[to].Length + 1;
        var (caret, anchor) = (Caret + by, Anchor + by);
        Change(_starts[from], _starts[to] + _lines[to].Length, string.Join(LineEnd, lines), caret: caret, anchor: anchor);
    }

    private void Double()
    {
        var (first, last) = MarkedLines();
        var end = _starts[last] + _lines[last].Length;
        var more = LineEnd + Text[_starts[first]..end];
        var (caret, anchor) = (Caret + more.Length, Anchor + more.Length);
        Change(end, end, more, caret: caret, anchor: anchor);
    }

    // ---- What the keys do

    /// <summary>Takes a key.</summary>
    /// <param name="pasted">Gives what is to be pasted.</param>
    /// <param name="copies">Takes what is copied.</param>
    /// <returns>False for one that means nothing here, as undoing: that is left to who keeps the steps.</returns>
    public bool Press(Key key, Mods held, Func<string> pasted, Action<string> copies)
    {
        if (Asks?.Invoke(key, held) == true) return true;
        var (control, shift, alt) = (held.HasFlag(Mods.Control), held.HasFlag(Mods.Shift), held.HasFlag(Mods.Alt));
        switch (key)
        {
            case Key.Up or Key.Down when alt: MoveLines(key == Key.Up ? -1 : 1); return true;
            case not (Key.Up or Key.Down) when alt: return false;
            case Key.Left: Go(control ? WordBefore(Caret) : HasMarked && !shift ? Marked.Start : Before(Caret), shift); return true;
            case Key.Right: Go(control ? NextWord(Caret) : HasMarked && !shift ? Marked.End : Next(Caret), shift); return true;
            case Key.Up: GoLines(-1, shift); return true;
            case Key.Down: GoLines(1, shift); return true;
            case Key.PageUp: GoLines(-Math.Max(1, LinesSeen - 1), shift); return true;
            case Key.PageDown: GoLines(Math.Max(1, LinesSeen - 1), shift); return true;
            case Key.Home: Go(control ? 0 : Home(), shift); return true;
            case Key.End: Go(control ? Text.Length : PlaceOf(LineOf(Caret), int.MaxValue), shift); return true;
            case Key.Backspace: Erase(isForth: false, control); return true;
            case Key.Delete: Erase(isForth: true, control); return true;
            case Key.Enter or Key.KpEnter when !control: BreakLine(); return true;
            case Key.Tab when !control:
                if (shift) ChangeLines(LessDeep);
                else if (LineOf(Marked.Start) != LineOf(Marked.End)) ChangeLines(Deeper);
                else Write(new string(' ', Indent - WidthTo(_lines[LineOf(Marked.Start)], ColumnOf(Marked.Start)) % Indent));
                return true;
            case Key.Escape when HasMarked: Go(Caret); return true;
            case Key.A when control: Mark(0, Text.Length); return true;
            case Key.D when control: Double(); return true;
            case Key.Slash or Key.KpDivide when control: TurnRemarks(); return true;
            case Key.C when control: Copy(copies); return true;
            case Key.X when control: Cut(copies); return true;
            case Key.V when control:
                if (pasted() is { Length: > 0 } words) Write(words);
                return true;
            default: return false;
        }
    }

    /// <summary>What is marked, or else the whole line.</summary>
    private (int Start, int End) ToCopy()
    {
        if (HasMarked) return Marked;
        var line = LineOf(Caret);
        return (_starts[line], line + 1 < _lines.Count ? _starts[line + 1] : Text.Length);
    }

    public void Copy(Action<string> copies)
    {
        var (start, end) = ToCopy();
        if (end > start) copies(Text[start..end]);
    }

    public void Cut(Action<string> copies)
    {
        var (start, end) = ToCopy();
        if (end == start || IsReadOnly) return;
        copies(Text[start..end]);
        Change(start, end, "");
    }
}
