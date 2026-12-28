// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text;
using Fluxion.Editor.Api;
using Fluxion.Workbench.Interface;

namespace Fluxion.Workbench.Tests;

/// <summary>Files of plain text: one that nobody changed keeps its very bytes, and one that is changed its ends of lines.</summary>
static class PlainTextTests
{
    public static void Run()
    {
        KeepsWhatItWas();
        IsADocument();
        TakesStepsTogether();
    }

    private static byte[] Bytes(string text, bool hasMark = false) => [.. hasMark ? Encoding.UTF8.Preamble.ToArray() : [], .. Encoding.UTF8.GetBytes(text)];
    private static string Written(PlainText text) => Convert.ToHexString(text.Bytes.Span);

    private static void KeepsWhatItWas()
    {
        foreach (var (hasMark, text) in ((bool, string)[])[(false, "a\r\nő\r\n"), (true, "a\r\nb"), (false, "a\nb\r\nc\n"), (false, "")])
        {
            var read = PlainText.Read(Bytes(text, hasMark), "one.txt");
            Check.Same(read.Text, text.ReplaceLineEndings("\n"));
            Check.Same(Written(read), Convert.ToHexString(Bytes(text, hasMark)), "the bytes it was read with");
            Check.True(ReferenceEquals(read.With(read.Text), read));
        }
        Check.Same(Written(PlainText.Read(Bytes("a\r\nb", hasMark: true), "").With("c\nd\n")), Convert.ToHexString(Bytes("c\r\nd\r\n", hasMark: true)));
        Check.Same(Written(PlainText.Read(Bytes("a\nb"), "").With("c\nd")), Convert.ToHexString(Bytes("c\nd")));
        try { PlainText.Read([0x61, 0xFF, 0x62], "folder/old.txt"); }
        catch (FormatException told)
        {
            Check.True(told.Message.Contains("old.txt") && !told.Message.Contains("folder"));
            return;
        }
        Check.True(false, "letters of another encoding are told of");
    }

    private sealed class Note(string path, PlainText? text) : PlainTextDocument(new(""), path, "note", text);

    private static void IsADocument() => InFolder(folder =>
    {
        var path = Path.Combine(folder, "note.txt");
        File.WriteAllBytes(path, Bytes("one\r\ntwo\r\nthree"));
        using var note = new Note(path, PlainText.Read(File.ReadAllBytes(path), path));
        // What is typed without a pause is one step, and a place is one line and one letter from one on.
        note.Write("Typing", new("one\ntwo\nthree!", 1));
        note.Write("Typing", new("one\ntwo\nthree!!", 1));
        note.Write("Typing", new("one\ntwo\nthree!! four", 2));
        note.PutIn("Writing", 2, 1, "before ");
        Check.Same(note.Text, "one\nbefore two\nthree!! four");
        note.PutIn("Writing", 99, 99, ".");
        Check.True(note.Text.EndsWith("four.", StringComparison.Ordinal), "a place behind the end is the end");
        foreach (var text in (string[])["one\nbefore two\nthree!! four", "one\ntwo\nthree!! four", "one\ntwo\nthree!!", "one\ntwo\nthree"]) Check.True(note.Undo() && note.Text == text, text);
        Check.True(!note.Undo() && !note.IsChanged && note.Redo());
        note.Save();
        Check.Same(File.ReadAllText(path), "one\r\ntwo\r\nthree!!");
        var told = 0;
        note.Changed += () => told++;
        note.Show(new(path, 3, 2));
        Check.True(told == 1 && note.TakeWanted() is { Line: 3, Column: 2 } && note.TakeWanted() is null);
        // Of a file that is not there.
        using var gone = new Note(Path.Combine(folder, "gone.txt"), null);
        Check.Same(gone.Text, "");
        gone.Write("Typing", new("new", 1));
        Check.Same(gone.Text, "new");
    });

    private static void TakesStepsTogether() => InFolder(folder =>
    {
        Note Of(string name)
        {
            var path = Path.Combine(folder, name);
            File.WriteAllText(path, "");
            return new(path, PlainText.Read([], path));
        }
        using var one = Of("one");
        using var two = Of("two");
        var together = new StepsTogether(() => [one, two]);
        Check.True(together.NextUndo is null && !together.Undo());
        foreach (var (note, text) in ((Note, string)[])[(one, "a"), (two, "b"), (one, "ac")])
        {
            note.Write("Writes " + text, new(text, text.Length));
            // Which was done first is told by the clock.
            Thread.Sleep(20);
        }
        string Now() => $"{one.Text}|{two.Text}";
        Check.Same(together.NextUndo, "Writes ac");
        string Rows() => $"{string.Join(", ", together.Done.Select(ShortOf))} | {string.Join(", ", together.Undone.Select(ShortOf))}";
        static string ShortOf(string name) => name["Writes ".Length..];
        Check.Same(Rows(), "a, b, ac | ", "all the steps in the order they were done");
        together.Undo();
        together.Undo();
        Check.Same(Rows(), "a | b, ac", "what is done again first stands first");
        Check.True(together.DoneAt.Count == 1 && together.UndoneAt is [var first, var second] && first < second);
        while (together.Redo()) { }
        // One that has no times but of the step that comes next.
        Check.Same(string.Join(", ", new StepsTogether(() => [one, new Timeless(two)]).Done.Select(ShortOf)), "a, b, ac");
        List<string> seen = [];
        while (together.Undo()) seen.Add(Now());
        while (together.Redo()) seen.Add(Now());
        Check.Same(string.Join(' ', seen), "a|b a| | a| a|b ac|b", "the newest first, and done again in the order they were done");
    });

    /// <summary>Steps of a plugin that says no more than it has to.</summary>
    private sealed class Timeless(ISteps steps) : ISteps
    {
        public string? NextUndo => steps.NextUndo;
        public string? NextRedo => steps.NextRedo;
        public IReadOnlyList<string> Done => steps.Done;
        public IReadOnlyList<string> Undone => steps.Undone;
        public DateTime? UndoAt => steps.UndoAt;
        public DateTime? RedoAt => steps.RedoAt;
        public bool Undo() => steps.Undo();
        public bool Redo() => steps.Redo();
    }

    private static void InFolder(Action<string> run)
    {
        var folder = Directory.CreateTempSubdirectory("workbench-texts-").FullName;
        try { run(folder); }
        finally { Directory.Delete(folder, recursive: true); }
    }
}
