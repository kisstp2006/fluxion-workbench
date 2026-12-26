// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Platform;
using Fluxion.Workbench.Commands;
using Fluxion.Workbench.Docking;
using Fluxion.Workbench.Interface;
using Fluxion.Workbench.Look;

namespace Fluxion.Workbench.Tests;

/// <summary>Working in a text of many lines: the caret, what the keys do, what is one step to take back, its colours, and the field for it in a window.</summary>
static class CodeTests
{
    private static string _copied = "";

    public static void Run()
    {
        TypesAndTakesBack();
        GoesThroughWords();
        GoesThroughLines();
        KeepsItsDepth();
        ChangesWholeLines();
        CopiesAndPastes();
        TakesATextFromOutside();
        FindsPairs();
        IsQuickInALongText();
        PaintsOnlyWhatIsNew();
        InAWindow();
    }

    /// <summary>A text with the caret where <c>|</c> stands, and what is marked from <c>[</c> to it.</summary>
    private static CodeWork Of(string text)
    {
        var (caret, anchor) = (text.Replace("[", "").IndexOf('|'), text.Replace("|", "").IndexOf('['));
        var work = new CodeWork(text.Replace("|", "").Replace("[", ""));
        if (anchor >= 0) work.Mark(anchor, caret);
        else work.Go(caret);
        return work;
    }

    private static string Seen(CodeWork work)
    {
        var text = work.Text.Insert(work.Caret, "|");
        return work.HasMarked ? text.Insert(work.Anchor + (work.Anchor > work.Caret ? 1 : 0), "[") : text;
    }

    private static bool Press(CodeWork work, Key key, Mods held = 0) => work.Press(key, held, static () => _copied, static words => _copied = words);

    private static void Becomes(string before, Key key, Mods held, string after)
    {
        var work = Of(before);
        Press(work, key, held);
        Check.Same(Seen(work), after, $"{held} {key} in \"{before.Replace("\n", "\\n")}\"");
        Fits(work);
    }

    /// <summary>What is kept of its lines is what its text has.</summary>
    private static void Fits(CodeWork work)
    {
        Check.Same(string.Join('\n', work.Lines), work.Text);
        for (var (line, at) = (0, 0); line < work.Lines.Count; at += work.Lines[line++].Length + 1)
        {
            Check.Same(work.PlaceOf(line, 0), at);
            Check.Same(work.LineOf(at + work.Lines[line].Length), line);
        }
    }

    private static void TypesAndTakesBack()
    {
        var work = new CodeWork();
        var steps = new List<int>();
        work.Changed += change =>
        {
            Check.Same(change.Text, work.Text);
            steps.Add(change.Step);
        };
        foreach (var letter in "one two") work.Type(letter.ToString());
        Check.Same(work.Text, "one two");
        Check.True(steps[..4].Distinct().Count() == 1 && steps[4..].Distinct().Count() == 1 && steps[3] != steps[4], $"a word is a step: {string.Join(' ', steps)}");
        Press(work, Key.Backspace);
        Press(work, Key.Backspace);
        Check.True(steps[^1] == steps[^2] && steps[^2] != steps[^3], "what is erased in a row is one step");
        work.Go(1);
        work.Type("x");
        Check.True(steps[^1] != steps[^2] && work.Text == "oxne t", "elsewhere another begins");
        work.IsReadOnly = true;
        work.Type("y");
        Check.Same(work.Text, "oxne t", "one that is only read");
        Fits(work);
    }

    private static void GoesThroughWords()
    {
        Becomes("|vec3 a = b;", Key.Right, Mods.Control, "vec3 |a = b;");
        Becomes("vec3| a\n  b", Key.Right, Mods.Control, "vec3 |a\n  b");
        Becomes("a|\n  b", Key.Right, Mods.Control, "a\n|  b");
        Becomes("vec3 abc|", Key.Left, Mods.Control, "vec3 |abc");
        Becomes("vec3 abc  |", Key.Left, Mods.Control | Mods.Shift, "vec3 |abc  [");
        Becomes("a = b.x|", Key.Backspace, Mods.Control, "a = b.|");
        Becomes("a |bcd = 1", Key.Delete, Mods.Control, "a |= 1");
        Becomes("a[bc|d", Key.Left, 0, "a|bcd");
        Becomes("a[bc|d", Key.Right, 0, "abc|d");
        // A letter of two halves is one.
        Becomes("a😀|b", Key.Left, 0, "a|😀b");
        Becomes("a😀|b", Key.Backspace, 0, "a|b");
        Check.Same(Of("a.xyz|").WordAt(3), (2, 5));
        Check.Same(Of("a.xyz|").WordAt(5), (2, 5));
        Check.Same(Of("|").WordAt(0), (0, 0));
    }

    private static void GoesThroughLines()
    {
        Becomes("abcd\nx\nabc|d", Key.Up, 0, "abcd\nx|\nabcd");
        var work = Of("abcd\nx\nabc|d");
        Press(work, Key.Up);
        Press(work, Key.Up);
        Check.Same(Seen(work), "abc|d\nx\nabcd", "a short line between does not take the column away");
        Press(work, Key.Up);
        Check.Same(Seen(work), "|abcd\nx\nabcd");
        Becomes("ab\n\tc|", Key.Up, 0, "ab|\n\tc");
        Becomes("    a|b", Key.Home, 0, "    |ab");
        Becomes("    |ab", Key.Home, 0, "|    ab");
        Becomes("a|b\nc", Key.End, Mods.Shift, "a[b|\nc");
        Becomes("a|b\nc", Key.End, Mods.Control, "ab\nc|");
        var paged = new CodeWork(string.Join('\n', Enumerable.Range(0, 100))) { LinesSeen = 11 };
        Press(paged, Key.PageDown);
        Check.Same(paged.LineOf(paged.Caret), 10);
        paged.GoTo(3, 2);
        Check.Same(paged.Caret, paged.PlaceOf(2, 1), "a place is counted from one");
    }

    private static void KeepsItsDepth()
    {
        Becomes("  a|", Key.Enter, 0, "  a\n  |");
        Becomes("void surface() {|", Key.Enter, 0, "void surface() {\n    |");
        Becomes("void surface() {|}", Key.Enter, 0, "void surface() {\n    |\n}");
        Becomes("a|", Key.Tab, 0, "a   |");
        Becomes("        |", Key.Backspace, 0, "    |");
        Becomes("      |", Key.Backspace, 0, "    |");
        Becomes("\t|a", Key.Backspace, 0, "|a");
        var work = Of("{\n    |");
        work.Type("}");
        Check.Same(Seen(work), "{\n}|", "what closes goes back a level");
    }

    private static void ChangesWholeLines()
    {
        Becomes("[a\nb|\nc", Key.Tab, 0, "[    a\n    b|\nc");
        Becomes("[    a\n  b\n|c", Key.Tab, Mods.Shift, "[a\nb|\nc");
        Becomes("a\n  b|", Key.Tab, Mods.Shift, "a\nb|");
        Becomes("    [a;\n\n        b;|", Key.Slash, Mods.Control, "[    // a;\n\n    //     b;|");
        Becomes("[    // a;\n    //     b;|", Key.Slash, Mods.Control, "[    a;\n        b;|");
        Becomes("a\nb|c\nd", Key.Up, Mods.Alt, "b|c\na\nd");
        Becomes("a\nb|c\nd", Key.Down, Mods.Alt, "a\nd\nb|c");
        Becomes("|a\nb", Key.Up, Mods.Alt, "|a\nb");
        Becomes("a|b\nc", Key.D, Mods.Control, "ab\na|b\nc");
        // What is only touched by the end of what is marked is left.
        Becomes("[a\n|b", Key.Tab, 0, "[    a|\nb");
    }

    private static void CopiesAndPastes()
    {
        _copied = "";
        Becomes("a[bc|d", Key.C, Mods.Control, "a[bc|d");
        Check.Same(_copied, "bc");
        Becomes("a\nb|c\nd", Key.X, Mods.Control, "a\n|d");
        Check.Same(_copied, "bc\n", "a whole line where nothing is marked");
        _copied = "1\r\n2";
        Becomes("a[b|c", Key.V, Mods.Control, "a1\n2|c");
        var work = Of("a|");
        Check.True(!Press(work, Key.Z, Mods.Control) && !Press(work, Key.S, Mods.Control), "undoing and saving are not its own");
    }

    private static void TakesATextFromOutside()
    {
        var work = Of("one two four|");
        var isTold = false;
        work.Changed += _ => isTold = true;
        work.Put("one four");
        Check.Same(Seen(work), "one |four", "the caret goes to what is another");
        work.Put("a\r\nb");
        Check.Same(work.Text, "a\nb");
        Check.True(!isTold, "what comes from outside is nobody's change");
        Fits(work);
    }

    private static void FindsPairs()
    {
        Check.Same(Of("a|(b(c))").PairAtCaret(), (1, 6));
        Check.Same(Of("a(b(c))|").PairAtCaret(), (6, 1));
        Check.Same(Of("a|b").PairAtCaret(), null);
        Check.Same(Of("|(").PairAtCaret(), null);
    }

    private static void IsQuickInALongText()
    {
        const int Lines = 20_000, Letters = 200;
        const double MostEach = 4;
        var work = new CodeWork(string.Join('\n', Enumerable.Repeat("    ALBEDO = vec3(0.5);", Lines)));
        var painted = new PaintedLines(work, new Remarks());
        _ = painted[Lines - 1];
        work.Go(work.PlaceOf(Lines / 2, 0));
        var clock = System.Diagnostics.Stopwatch.StartNew();
        for (var letter = 0; letter < Letters; letter++)
        {
            work.Type("x");
            _ = painted[Lines / 2 + 40];
        }
        var each = clock.Elapsed.TotalMilliseconds / Letters;
        Check.True(each < MostEach, $"a letter in {Lines} lines took {each:0.00} ms");
    }

    /// <summary>Remarks over several lines, counting the lines that it is asked for.</summary>
    private sealed class Remarks : CodeInks
    {
        public int Asked;

        public override int Paint(string line, int state, List<CodeRun> runs)
        {
            Asked++;
            var opens = state == 1 ? 0 : line.IndexOf("/*", StringComparison.Ordinal);
            if (opens < 0) return 0;
            var closes = line.IndexOf("*/", opens, StringComparison.Ordinal);
            runs.Add(new(opens, (closes < 0 ? line.Length : closes + 2) - opens, Ink.CodeRemark));
            return closes < 0 ? 1 : 0;
        }
    }

    private static void PaintsOnlyWhatIsNew()
    {
        var work = new CodeWork("a\n\tb\nc */ d\ne");
        var inks = new Remarks();
        var painted = new PaintedLines(work, inks);
        Check.Same(painted[3].Parts.Single(), ("e", Ink.Text));
        Check.Same(painted[1].Parts.Single(), ("    b", Ink.Text), "a tab is room up to its stop");
        Check.Same(inks.Asked, 4);
        work.Go(1);
        work.Type("/");
        work.Type("*");
        Check.Same(painted[2].Parts[0], ("c */", Ink.CodeRemark), "a remark goes on over the lines under it");
        Check.Same(painted[2].Parts[1], (" d", Ink.Text));
        _ = painted[3];
        Check.Same(inks.Asked, 4 + 1 + 2, "a line that follows on the same is not looked at again");
        Check.Same(painted.Longest, 6);
    }

    // ---- In a window

    private sealed class CodePanel : Panel
    {
        public CodePane Pane = null!;
        public string Other = "";

        public override void Draw(PanelUi ui)
        {
            using (ui.Row(width: 200)) ui.TextField("other", ref Other);
            using (ui.Column(fills: true)) Pane.Draw(ui);
        }
    }

    private static void InAWindow() => Check.InFolder(folder =>
    {
        const string Id = "test.code";
        using var shell = new Shell(new ShellOptions { Title = "Test", Offscreen = true, Software = true, Width = 1000, Height = 700, UserFolder = folder });
        var pane = new CodePane(shell, new Remarks());
        var panel = new CodePanel { Pane = pane };
        shell.AddPanel(Id, "Cube", () => panel);
        var layout = new DockLayout();
        layout.Open(Id);
        shell.UseLayout(layout);
        pane.Work.Put(string.Join('\n', Enumerable.Range(1, 500).Select(static line => $"line {line};")));
        pane.Marks = [new(2, 6, "no such number")];
        Frames(shell);
        var ran = 0;
        using var command = shell.Commands.Add(new("test.step-back", "Undo", () => ran++) { Keys = [Chord.Parse("Ctrl+Shift+F9")] });

        // A click puts the caret there, and the keys go to it, also where it is on a word.
        var box = Box(shell, panel, "text");
        const float OnWord = 70;
        Click(shell, box.X + OnWord, box.Y + 4);
        var clicked = pane.Work.Caret;
        shell.Typed("w");
        Frames(shell);
        Check.True(shell.Ui.IsTyping && clicked > 0 && clicked < "line 1;".Length && pane.Work.Lines[0] == "line 1;".Insert(clicked, "w"), $"a word that is clicked is typed into: {clicked}, {pane.Work.Lines[0]}");
        Press(pane.Work, Key.Backspace);
        Click(shell, box.X + 400, box.Y + 4);
        Check.True(shell.Ui.IsTyping && pane.Work.Caret == pane.Work.Lines[0].Length, $"the caret stands at the end of the line that is clicked: {pane.Work.Caret}");
        shell.Typed("x");
        Frames(shell);
        Check.Same(pane.Work.Lines[0], "line 1;x");
        shell.KeyTurned(Key.F9, KeyAction.Press, Mods.Control | Mods.Shift);
        shell.KeyTurned(Key.F9, KeyAction.Release, Mods.Control | Mods.Shift);
        shell.Typed("y");
        Frames(shell);
        Check.True(ran == 1 && pane.Work.Lines[0] == "line 1;xy", "a command runs, and the text keeps the keys");

        // The caret is scrolled to.
        pane.Work.GoTo(400, 3);
        Frames(shell);
        Frames(shell);
        Check.True(shell.Ui.CodeCaretBox is { } caret && caret.Y / shell.Ui.Scale > box.Y && caret.Y / shell.Ui.Scale < box.Y + box.Height, $"line 400 is in sight: {shell.Ui.CodeCaretBox}");

        // Finding goes from one to the next, and round.
        shell.KeyTurned(Key.F, KeyAction.Press, Mods.Control);
        shell.KeyTurned(Key.F, KeyAction.Release, Mods.Control);
        Frames(shell);
        foreach (var letter in "line 49") shell.Typed(letter.ToString());
        Frames(shell);
        shell.KeyTurned(Key.Enter, KeyAction.Press);
        shell.KeyTurned(Key.Enter, KeyAction.Release);
        Frames(shell);
        Check.Same(pane.Work.MarkedText, "line 49");
        var line = pane.Work.LineOf(pane.Work.Caret);
        Check.True(line is >= 489 or 48, $"found in line {line + 1}");

        // Another field takes the keys away.
        var other = Box(shell, panel, "other");
        Click(shell, other.X + 10, other.Y + 5);
        var before = pane.Work.Text;
        shell.Typed("z");
        Frames(shell);
        Check.True(pane.Work.Text == before && shell.Ui.CodeAtKeys is null, "what is typed elsewhere is not written here");
        shell.SavePicture(Path.Combine(Path.GetTempPath(), "workbench-code.png"));
    });

    private static RendererCore.UI.Box Box(Shell shell, Panel panel, string id)
    {
        using var scope = shell.Ui.Scope(panel.Tab.Key);
        return shell.Ui.BoxOf(id) ?? throw new Exception("there is no " + id);
    }

    private static void Click(Shell shell, float x, float y)
    {
        shell.PointerMoved(x, y);
        shell.PointerButton(MouseButton.Left, true);
        shell.PointerButton(MouseButton.Left, false);
        Frames(shell);
    }

    private static void Frames(Shell shell)
    {
        shell.Frame();
        shell.Frame();
    }
}
