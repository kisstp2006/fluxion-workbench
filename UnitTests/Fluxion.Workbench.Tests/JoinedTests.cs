// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Editor.Api;
using Fluxion.SceneText;
using Fluxion.Workbench.Interface;

namespace Fluxion.Workbench.Tests;

/// <summary>Steps that are one over documents of different kinds: they are taken back, done again and saved together, from whichever of them.</summary>
static class JoinedTests
{
    private const string FirstJson = "{ \"speed\": 0 }", FirstWords = "0\r\nend";

    /// <summary>A document that says one number, however it is written.</summary>
    private interface INumbered : IJoinsSteps, IDisposable
    {
        string Number { get; }
        string OnDisk { get; }
        void Give(string number, string step, string? goesOnWith = null);
    }

    private sealed class Values(string folder, TextHome home) : JsonTextDocument(home, System.IO.Path.Combine(folder, "values.json"), "test.values"), INumbered
    {
        protected override string? FileOf(Guid part) => Path;
        protected override Guid? PartOf(string file) => Own;
        private static string NumberIn(JsonText text) => text.Json("speed")!;
        public string Number => NumberIn(TextOf(Own)!);
        public string OnDisk => NumberIn(JsonText.Read(File.ReadAllBytes(Path), ""));
        public void Give(string number, string step, string? goesOnWith = null) => Change(step, draft => draft[Own] = JsonTexts.With(draft[Own], [new("speed", number)], ""), goesOnWith);
    }

    private sealed class Letter(string path, TextHome home) : PlainTextDocument(home, path, "test.letter", PlainText.Read(File.ReadAllBytes(path), path)), INumbered
    {
        private static string NumberIn(string text) => text.Split('\n')[0].TrimEnd('\r');
        public string Number => NumberIn(Text);
        public string OnDisk => NumberIn(File.ReadAllText(Path));
        public void Give(string number, string step, string? goesOnWith = null) => Change(step, draft => draft[Own] = draft[Own]!.With($"{number}\nend"), goesOnWith);
    }

    public static void Run()
    {
        Check.InFolder(OverKinds);
        Check.InFolder(SavedOverKinds);
        Check.InFolder(SavedAsFarAsItCanBe);
        Check.InFolder(TakenBackAfterSaving);
        Check.InFolder(WithoutTheClosed);
        Check.InFolder(AskedFirst);
        Check.InFolder(JoinedAgain);
        for (var round = 0; round < Rounds; round++) Check.InFolder(folder => AtRandom(folder, new(round), round));
    }
    private const int Rounds = 30, StepsInRound = 60;

    private static TextHome Home(string folder, List<JoinedFault>? refused = null, Func<OtherChange>? ask = null, List<string>? notSaved = null) => new(Path.Combine(folder, "own"))
        { KeepsAfter = TimeSpan.FromDays(1), Refused = fault => refused?.Add(fault), AskOfOther = (_, _) => Task.FromResult(ask?.Invoke() ?? OtherChange.NotNow), CannotSave = (name, _) => notSaved?.Add(name) };

    private static Values ValuesIn(string folder, string name, List<JoinedFault>? refused = null, Func<OtherChange>? ask = null, List<string>? notSaved = null)
    {
        var own = Directory.CreateDirectory(Path.Combine(folder, name)).FullName;
        File.WriteAllText(Path.Combine(own, "values.json"), FirstJson);
        return new(own, Home(own, refused, ask, notSaved));
    }

    private static Letter LetterIn(string folder, string name, List<JoinedFault>? refused = null)
    {
        var path = Path.Combine(folder, name + ".txt");
        File.WriteAllText(path, FirstWords);
        return new(path, Home(Path.Combine(folder, name), refused));
    }

    private static void OverKinds(string folder)
    {
        var refused = new List<JoinedFault>();
        using var values = ValuesIn(folder, "one", refused);
        using var letter = LetterIn(folder, "letter", refused);
        void Both(string number, string? goesOnWith = null)
        {
            values.Give(number, "Both", goesOnWith);
            letter.Give(number, "Both", goesOnWith);
            JoinedSteps.JoinLast(values, letter);
        }
        string Numbers() => $"{values.Number} {letter.Number}";

        Both("1");
        Check.True(letter.Undo() && Numbers() == "0 0" && values.Redo() && Numbers() == "1 1", "from whichever");
        letter.Give("2", "Alone");
        Check.True(!values.Undo() && Numbers() == "1 2" && refused is [{ Other: "letter.txt", First: "Alone", IsForth: false }], "one has gone on");
        Check.True(letter.Undo() && values.Undo() && Numbers() == "0 0");
        letter.Give("3", "Other");
        Check.True(!values.Redo() && Numbers() == "0 3" && refused is [_, { First: null, IsForth: true }], "it is no more in the other");

        // All moves of a drag are one step in both.
        foreach (var number in (string[])["4", "5", "6"]) Both(number, "drag");
        Check.True(Numbers() == "6 6" && values.Undo() && Numbers() == "0 3" && letter.Redo() && Numbers() == "6 6", "a drag through both");
        // One that comes back to where it began in one of them is a step of the other alone.
        values.Give("7", "Drag", "again");
        letter.Give("7", "Drag", "again");
        JoinedSteps.JoinLast(values, letter);
        values.Give("6", "Drag", "again");
        Check.True(letter.Undo() && Numbers() == "6 6" && letter.Redo() && Numbers() == "6 7");
    }

    private static void SavedOverKinds(string folder)
    {
        using var values = ValuesIn(folder, "one");
        using var letter = LetterIn(folder, "letter");
        using var other = LetterIn(folder, "other");
        foreach (var document in (INumbered[])[values, letter, other]) document.Give("1", "Changed");
        JoinedSteps.JoinLast(values, letter);
        Check.True(JoinedSteps.ChangedWith(values) is [var with] && with == letter);
        values.Save();
        Check.True(!values.IsChanged && !letter.IsChanged && other.IsChanged && letter.OnDisk == "1", "what was changed together, and nothing else");
        Check.Same(JoinedSteps.ChangedWith(values).Count, 0);
    }

    /// <summary>A step that is saved, taken back and written over by another is still what both files have and the documents have not.</summary>
    /// <summary>One of the files is held by another program: it is told by its own name, and all the others are saved.</summary>
    private static void SavedAsFarAsItCanBe(string folder)
    {
        using var values = ValuesIn(folder, "held");
        using var held = LetterIn(folder, "held-letter");
        using var free = LetterIn(folder, "free-letter");
        foreach (var each in (INumbered[])[values, held, free]) each.Give("1", "All");
        JoinedSteps.JoinLast(values, held, free);
        IReadOnlyList<(string Path, Exception Fault)> told = [];
        using (new FileStream(held.Path, FileMode.Open, FileAccess.Read, FileShare.Read))
            try { values.Save(); }
            catch (OthersNotSavedException fault) { told = fault.Faults; }
        Check.Same(string.Join(' ', told.Select(static each => each.Path)), held.Path);
        Check.Same((values.OnDisk, held.OnDisk, free.OnDisk), ("1", "0", "1"));
        Check.Same((values.IsChanged, held.IsChanged, free.IsChanged), (false, true, false));
        held.Save();
        Check.Same((held.OnDisk, held.IsChanged), ("1", false));

        // Where the document itself cannot be written, nothing is: what belongs together stays together.
        foreach (var each in (INumbered[])[values, held, free]) each.Give("2", "All");
        JoinedSteps.JoinLast(values, held, free);
        var isRefused = false;
        using (new FileStream(values.Path, FileMode.Open, FileAccess.Read, FileShare.Read))
            try { values.Save(); }
            catch (Exception fault) when (fault is not OthersNotSavedException) { isRefused = true; }
        Check.True(isRefused);
        Check.Same((values.OnDisk, held.OnDisk, free.OnDisk, values.IsChanged, held.IsChanged, free.IsChanged), ("1", "1", "1", true, true, true));
    }

    private static void TakenBackAfterSaving(string folder)
    {
        using var values = ValuesIn(folder, "one");
        using var letter = LetterIn(folder, "letter");
        values.Give("1", "Both");
        letter.Give("1", "Both");
        JoinedSteps.JoinLast(values, letter);
        values.Save();
        values.Undo();
        values.Give("2", "Alone");
        Check.True(values.IsChanged && letter.IsChanged);
        values.Save();
        Check.True(!values.IsChanged && !letter.IsChanged && letter.OnDisk == "0", "what was taken back together is saved together");
    }

    /// <summary>One is closed unsaved, so its file has nothing of what was done since: the other can go back to that by itself.</summary>
    private static void WithoutTheClosed(string folder)
    {
        using var values = ValuesIn(folder, "one");
        using var letter = LetterIn(folder, "letter");
        void Both(string number)
        {
            values.Give(number, "Both");
            letter.Give(number, "Both");
            JoinedSteps.JoinLast(values, letter);
        }

        Both("1");
        values.Save();
        var saved = letter.StepToUndo!;
        Both("2");
        var since = letter.StepToUndo!;
        Check.True(!JoinedSteps.IsUnsaved(values, saved) && JoinedSteps.IsUnsaved(values, since));
        values.Leave();
        Check.True(values.IsGone && JoinedSteps.IsUnsaved(values, since), "it can be asked once it is closed");
        Check.True(JoinedSteps.TurnWithoutOthers(letter, isForth: false) && letter.Number == "1" && !letter.IsChanged);
        Check.True(!JoinedSteps.IsUnsaved(letter, since) && JoinedSteps.IsUnsaved(values, since), "only one of them was turned");
        Check.True(JoinedSteps.TurnWithoutOthers(letter, isForth: true) && letter.Number == "2" && JoinedSteps.IsUnsaved(letter, since));
        Check.True(!JoinedSteps.TurnWithoutOthers(letter, isForth: true), "there is nothing left");
        letter.Give("3", "Alone");
        Check.True(!JoinedSteps.IsUnsaved(letter, letter.StepToUndo!), "it is one with nothing");
        Check.True(JoinedSteps.TurnWithoutOthers(letter, isForth: false) && letter.Number == "2");
    }

    private static void AskedFirst(string folder)
    {
        var (answer, notSaved) = (OtherChange.NotNow, new List<string>());
        using var values = ValuesIn(folder, "one", ask: () => answer, notSaved: notSaved);
        using var letter = LetterIn(folder, "letter");
        values.Give("1", "Both");
        letter.Give("1", "Both");
        JoinedSteps.JoinLast(values, letter);
        File.WriteAllText(values.Path, "{ \"speed\": 9 }");
        values.Save();
        Check.True(values.OnDisk == "9" && letter.OnDisk == "0" && values.IsChanged && letter.IsChanged, "nothing is written while the person is asked");
        answer = OtherChange.SaveOver;
        values.Save();
        Check.True(values.OnDisk == "1" && letter.OnDisk == "1" && !values.IsChanged && !letter.IsChanged, "all are, once they said so");

        values.Give("2", "Both");
        letter.Give("2", "Both");
        JoinedSteps.JoinLast(values, letter);
        File.WriteAllText(values.Path, "{ \"speed\": 9 }");
        using (new FileStream(letter.Path, FileMode.Open, FileAccess.Read, FileShare.Read)) values.Save();
        Check.Same(string.Join(' ', notSaved), "letter.txt");
        Check.True(values.OnDisk == "2" && !values.IsChanged && letter.IsChanged, "the one that could be");
    }

    /// <summary>One that is joined already brings those along that it is one with.</summary>
    private static void JoinedAgain(string folder)
    {
        using var one = ValuesIn(folder, "one");
        using var two = LetterIn(folder, "two");
        using var three = LetterIn(folder, "three");
        foreach (var document in (INumbered[])[one, two, three]) document.Give("1", "All");
        JoinedSteps.JoinLast(one, two);
        JoinedSteps.JoinLast(two, three);
        Check.True(three.Undo() && one.Number == "0" && two.Number == "0" && one.Redo() && three.Number == "1");
        // Nothing is joined to a document itself, nor to one that did nothing.
        one.Give("2", "Alone");
        JoinedSteps.JoinLast(one, one);
        Check.True(one.Undo() && two.Number == "1");
    }

    // ---- Against what it is to be

    /// <summary>What a document is to be: its steps by their numbers, and those that its file has.</summary>
    private sealed class Wanted(INumbered document)
    {
        public INumbered Document { get; } = document;
        public List<int> Done { get; } = [];
        public List<int> Undone { get; } = [];
        public List<int> InFile { get; private set; } = [];
        public string Number => Of(Done);
        public string NumberInFile => Of(InFile);
        public bool IsChanged => Number != NumberInFile;
        private static string Of(List<int> steps) => steps.Count == 0 ? "0" : $"{steps[^1]}";
        public bool IsApartBy(int step) => Done.Contains(step) != InFile.Contains(step);
        public void Save() => InFile = [.. Done];
    }

    private static void AtRandom(string folder, Random random, int round)
    {
        Wanted[] all = [new(ValuesIn(folder, "one")), new(ValuesIn(folder, "two")), new(LetterIn(folder, "three")), new(LetterIn(folder, "four"))];
        var with = new Dictionary<int, Wanted[]>();
        for (var number = 1; number <= StepsInRound; number++)
        {
            var one = all[random.Next(all.Length)];
            string did;
            switch (random.Next(6))
            {
                case 0 or 1:
                    var some = with[number] = [.. all.Where(each => each == one || random.Next(3) == 0)];
                    foreach (var each in some)
                    {
                        each.Document.Give($"{number}", $"Step {number}");
                        each.Done.Add(number);
                        each.Undone.Clear();
                    }
                    JoinedSteps.JoinLast([.. some.Select(static each => each.Document)]);
                    did = $"a step in {some.Length}";
                    break;
                case 2 or 3:
                    var turned = MayTurn(one, static each => each.Done, isForth: false);
                    Check.Same(one.Document.Undo(), turned is not null, $"round {round}, step {number}: taken back");
                    foreach (var each in turned ?? []) Move(each.Done, each.Undone);
                    did = "taken back";
                    break;
                case 4:
                    var again = MayTurn(one, static each => each.Undone, isForth: true);
                    Check.Same(one.Document.Redo(), again is not null, $"round {round}, step {number}: done again");
                    foreach (var each in again ?? []) Move(each.Undone, each.Done);
                    did = "done again";
                    break;
                default:
                    one.Document.Save();
                    foreach (var each in SavedWith(one)) each.Save();
                    did = "saved";
                    break;
            }
            foreach (var each in all)
                Check.Same($"{each.Document.Number} {each.Document.OnDisk} {each.Document.IsChanged}", $"{each.Number} {each.NumberInFile} {each.IsChanged}", $"round {round}, step {number}, {did}: {each.Document.Title}");
        }
        foreach (var each in all) each.Document.Dispose();

        static void Move(List<int> from, List<int> to)
        {
            to.Add(from[^1]);
            from.RemoveAt(from.Count - 1);
        }

        Wanted[]? MayTurn(Wanted from, Func<Wanted, List<int>> steps, bool isForth)
        {
            if (steps(from).Count == 0) return null;
            var step = steps(from)[^1];
            var able = with[step].Where(each => steps(each).Contains(step)).ToArray();
            return isForth && able.Length < with[step].Length || able.Any(each => steps(each)[^1] != step) ? null : able;
        }

        HashSet<Wanted> SavedWith(Wanted first)
        {
            var (found, next) = (new HashSet<Wanted> { first }, new Queue<Wanted>([first]));
            while (next.TryDequeue(out var at))
                foreach (var (step, members) in with)
                    if (members.Contains(at) && at.IsApartBy(step))
                        foreach (var other in members)
                            if (other.IsApartBy(step) && other.IsChanged && found.Add(other)) next.Enqueue(other);
            return found;
        }
    }
}
