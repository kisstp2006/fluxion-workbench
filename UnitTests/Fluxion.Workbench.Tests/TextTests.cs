// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text;
using Fluxion.Editor.Api;
using Fluxion.SceneText;

namespace Fluxion.Workbench.Tests;

/// <summary>Documents that are their text: steps, the disk, older versions, and what is not saved when the program ends.</summary>
static class TextTests
{
    private const string First = "{ \"speed\": 8, /* by hand */\r\n  \"name\": \"walk\" }", Kind = "test.kind";
    private static readonly Guid Beside = new("11111111-1111-1111-1111-111111111111");

    /// <summary>A file, and one beside it that goes along: what is changed in that is done to what others wrote.</summary>
    private sealed class Paper(string folder, TextHome home) : JsonTextDocument(home, System.IO.Path.Combine(folder, "paper.json"), Kind)
    {
        private string BesideFile => System.IO.Path.Combine(folder, "paper.beside");
        /// <summary>The picture whose settings the other file has was deleted.</summary>
        public bool IsBesideGone { get; set; }
        protected override string? FileOf(Guid part) => part == Own ? Path : IsBesideGone ? null : BesideFile;
        protected override Guid? PartOf(string file) => file == Path ? Own : file == BesideFile ? TextTests.Beside : null;
        /// <summary>What somebody else changes in its own file is taken beside what was changed here.</summary>
        public bool MergesAll { get; init; }
        protected override bool Merges(Guid part) => MergesAll || part != Own;
        public void New(string text) => Take(Own, JsonText.Read(Encoding.UTF8.GetBytes(text), "new"), isSaved: false);
        public string? this[Guid part] => TextOf(part)?.ToString();
        public bool Give(string path, string? json, string? goesOnWith = null, Guid part = default, string? step = null) =>
            Change(step ?? path, draft => draft[part] = JsonTexts.With(draft[part], [new(path, json)], ""), goesOnWith);
    }

    /// <summary>Those of the test that runs. What one keeps beside it is written a moment later, and may not come once the folder is taken away.</summary>
    private static readonly List<Paper> Opened = [];

    private static Paper Open(string folder, int versions = 10, string? text = First, Func<bool, OtherChange>? ask = null)
    {
        if (text is not null) File.WriteAllText(Path.Combine(folder, "paper.json"), text);
        var own = Path.Combine(folder, "own");
        return Noted(new(folder, new(own) { Versions = new(own, () => versions), KeepsAfter = TimeSpan.FromMilliseconds(20), AskOfOther = (_, isSaving) => Task.FromResult(ask?.Invoke(isSaving) ?? OtherChange.NotNow) }));
    }

    private static Paper Noted(Paper paper)
    {
        Opened.Add(paper);
        return paper;
    }

    private static void InFolder(Action<string> test) => Check.InFolder(folder =>
    {
        try { test(folder); }
        finally
        {
            foreach (var paper in Opened) paper.Dispose();
            Opened.Clear();
        }
    });

    private static string Disk(string folder, string file = "paper.json") => File.ReadAllText(Path.Combine(folder, file));

    public static void Run()
    {
        InFolder(Names);
        InFolder(Steps);
        InFolder(Drags);
        InFolder(Joined);
        InFolder(SavedTogether);
        InFolder(OwnGone);
        InFolder(Versions);
        InFolder(Followed);
        InFolder(Kept);
        InFolder(KeptApart);
        InFolder(PartGone);
        InFolder(KeptWhileMoved);
        InFolder(OthersFirst);
    }

    private static void Names(string folder)
    {
        static string Next(string name, params string[] taken) => FreeNames.Next(name, taken.Contains);
        Check.Same(Next("Star 5"), "Star 5");
        Check.Same(Next("Star", "Star"), "Star 2");
        Check.Same(Next("Star 5", "Star 5", "Star 6"), "Star 7");
        Check.Same(Next("walk_09", "walk_09"), "walk_10");
        Check.Same(Next("99999999999", "99999999999"), "99999999999 2");
        string At(string file) => Path.Combine(folder, file);
        File.WriteAllText(At("Star 5.png"), "");
        // An id that was left behind belongs to the file that is gone.
        File.WriteAllText(At("Star 6.png.uid"), "");
        Check.Same(FreeNames.NextFile(At("Star 5.png")), At("Star 7.png"));
        Check.Same(FreeNames.NextFile(At("Star 5.png"), path => path == At("Star 7.png")), At("Star 8.png"));
        Check.Same(FreeNames.NextFile(At("Moon.png")), At("Moon.png"));
        Check.True(AlikeNames.Of("Lamp", "lamp") == 1 && AlikeNames.Of("Lamp", "Lamps") > AlikeNames.Of("Lamp", "Ramps") && AlikeNames.Of("Lamp", "Door") == 0 && AlikeNames.Of("", "") == 0);
    }

    private static void Steps(string folder)
    {
        var paper = Open(folder);
        Check.True(!paper.IsChanged && paper[TextDocument<JsonText>.Own] == First);
        paper.Give("speed", "9");
        paper.Give("cut", "4", part: Beside);
        paper.Give("speed", "10");
        Check.Same(string.Join(' ', paper.Done), "speed cut speed");
        Check.True(!paper.Give("speed", "10") && paper.Done.Count == 3, "what changes nothing is no step");
        paper.Undo();
        Check.True(paper.Undo() && string.Join(' ', paper.Undone) == "cut speed" && paper[Beside] is null);
        paper.Save();
        Check.True(!paper.IsChanged && Disk(folder) == First.Replace("8", "9") && !File.Exists(Path.Combine(folder, "paper.beside")));
        paper.Undo();
        Check.True(paper.IsChanged && !paper.Undo());
        paper.Save();
        Check.Same(Disk(folder), First);
        while (paper.Redo()) { }
        paper.Save();
        Check.True(Disk(folder, "paper.beside").Contains("\"cut\": 4") && Disk(folder).Contains("10"));
        paper.Undo();
        paper.Undo();
        paper.Save();
        Check.True(!File.Exists(Path.Combine(folder, "paper.beside")), "a file that came with a step goes with it");
    }

    private static void Drags(string folder)
    {
        var paper = Open(folder);
        foreach (var speed in (string[])["9", "10", "11"]) paper.Give("speed", speed, "drag");
        paper.EndStep();
        paper.Give("speed", "20", "drag");
        Check.Same(paper.Done.Count, 2);
        paper.Undo();
        Check.True(paper[TextDocument<JsonText>.Own]!.Contains("11"));
        paper.Undo();
        paper.Give("speed", "9", "drag");
        paper.Give("speed", "8", "drag");
        Check.True(paper.Done.Count == 0 && !paper.IsChanged, "one that came back leaves none");
    }

    /// <summary>What was done in several documents at once is taken back in all of them, from whichever.</summary>
    private static void Joined(string folder)
    {
        var refused = new List<JoinedFault>();
        Paper Named(string name)
        {
            var own = Path.Combine(folder, name);
            Directory.CreateDirectory(own);
            File.WriteAllText(Path.Combine(own, "paper.json"), First);
            return Noted(new(own, new(own) { KeepsAfter = TimeSpan.FromMilliseconds(20), Refused = refused.Add }));
        }

        Paper[] papers = [Named("one"), Named("two"), Named("three")];
        var (one, two, three) = (papers[0], papers[1], papers[2]);
        string Speeds() => string.Join(' ', papers.Select(paper => paper[TextDocument<JsonText>.Own]!.Contains("9") ? 9 : 8));
        foreach (var paper in papers) paper.Give("speed", "9", step: "Faster");
        JoinedSteps.JoinLast(papers);
        Check.True(two.Undo() && Speeds() == "8 8 8", "it is taken back in all");
        Check.True(one.Redo() && Speeds() == "9 9 9", "and done again in all");

        // One that went on since is to go back there first, and says by what.
        three.Give("name", "\"run\"", step: "Named");
        Check.True(!one.Undo() && Speeds() == "9 9 9" && refused is [{ First: "Named", IsForth: false }]);
        three.Undo();
        Check.True(one.Undo() && Speeds() == "8 8 8");

        // One that did something else instead has the step no more, so that it is not done again in the others alone.
        three.Give("name", "\"run\"");
        Check.True(!one.Redo() && Speeds() == "8 8 8" && refused is [_, { First: null, IsForth: true }]);

        // One that was closed is not asked: what it saved stays.
        foreach (var paper in papers) paper.Give("speed", "9", step: "Faster");
        JoinedSteps.JoinLast(papers);
        two.Dispose();
        Check.True(one.Undo() && three[TextDocument<JsonText>.Own]!.Contains("8"));
        Check.True(!one.Redo(), "it cannot be done again in all");

        // A drag through several is one step in each as long as it goes on.
        Paper[] both = [Named("four"), Named("five")];
        foreach (var speed in (string[])["9", "10", "11"])
        {
            foreach (var paper in both) paper.Give("speed", speed, "drag");
            JoinedSteps.JoinLast(both);
        }
        Check.True(both.All(paper => paper.Done.Count == 1) && both[0].Undo() && both.All(paper => !paper.IsChanged));
    }

    /// <summary>What was taken out of one file and written into another is saved in both.</summary>
    private static void SavedTogether(string folder)
    {
        Paper Named(string name)
        {
            var own = Path.Combine(folder, name);
            Directory.CreateDirectory(own);
            File.WriteAllText(Path.Combine(own, "paper.json"), First);
            return Noted(new(own, new(own) { KeepsAfter = TimeSpan.FromMilliseconds(20) }));
        }

        var (from, to, other) = (Named("from"), Named("to"), Named("other"));
        from.Give("speed", null);
        to.Give("speed", "9");
        JoinedSteps.JoinLast(from, to);
        other.Give("speed", "9");
        from.Save();
        Check.True(!from.IsChanged && !to.IsChanged && other.IsChanged, "those that were changed together, and no other");
        // What is done in one of them later is its own.
        to.Give("speed", "10");
        from.Give("name", "\"run\"");
        from.Save();
        Check.True(!from.IsChanged && to.IsChanged);
        // Taken back, it is one again.
        to.Undo();
        from.Undo();
        Check.True(from.Undo() && from.IsChanged && to.IsChanged);
        to.Save();
        Check.True(!from.IsChanged && !to.IsChanged && Disk(Path.Combine(folder, "from")) == First && Disk(Path.Combine(folder, "to")) == First);
        // What is not saved is kept, and its folder held as long.
        other.Dispose();
    }

    /// <summary>A file that somebody took away while it is worked on is written whole again, though what others write is merged else.</summary>
    private static void OwnGone(string folder)
    {
        File.WriteAllText(Path.Combine(folder, "paper.json"), First);
        var paper = Noted(new(folder, new(Path.Combine(folder, "own")) { KeepsAfter = TimeSpan.FromMilliseconds(20) }) { MergesAll = true });
        paper.Give("speed", "9");
        File.WriteAllText(Path.Combine(folder, "paper.json"), First.Replace("{", "{ \"more\": 1,", StringComparison.Ordinal));
        Check.True(!paper.FollowDisk() && paper[TextDocument<JsonText>.Own]!.Contains("more") && paper[TextDocument<JsonText>.Own]!.Contains("9"), "both changes are in it");
        File.Delete(Path.Combine(folder, "paper.json"));
        paper.FollowDisk();
        var whole = paper[TextDocument<JsonText>.Own]!;
        Check.True(paper.IsChanged && whole.Contains("more") && whole.Contains("9"));
        paper.Save();
        Check.Same(Disk(folder), whole);
    }

    private static void Versions(string folder)
    {
        var none = Open(folder, versions: 0);
        none.Give("speed", "9");
        none.Save();
        Check.True(none.FilesWithVersions.Count == 0 && !Directory.Exists(Path.Combine(folder, "own", "versions")), "none is kept where none is wanted");
        var many = Open(folder, versions: 12);
        for (var speed = 20; speed < 34; speed++)
        {
            many.Give("speed", $"{speed}");
            many.Save();
        }
        Check.Same(many.VersionsOf(many.Path).Count, 12, "as many as are wanted");
        var older = File.ReadAllBytes(many.VersionsOf(many.Path)[1].File);
        var look = many.LookAt(many.Path)(older);
        Check.True(!look.IsSame && look.ComeBack is [var line] && line.Contains("31") && look.Go is [var since] && since.Contains("33"));
        Check.True(many.GoBack(many.Path, older, "Back") && many.NextUndo == "Back" && many[TextDocument<JsonText>.Own]!.Contains("31"));
        Check.True(!many.GoBack(many.Path, older, "Back"));
        many.Undo();
        Check.True(!many.IsChanged);
        // The file beside it that goes away is kept too.
        many.Give("cut", "4", part: Beside);
        many.Save();
        many.Give("cut", null, part: Beside);
        many.Save();
        Check.True(many.FilesWithVersions.Count == 2, "what was in a file that went");
    }

    private static void Followed(string folder)
    {
        var paper = Open(folder);
        paper.Give("speed", "9");
        paper.Give("speed", "8");
        paper.Give("cut", "4", part: Beside);
        paper.Save();
        var other = First.Replace("walk", "run");
        File.WriteAllText(paper.Path, other);
        Check.True(!paper.FollowDisk() && !paper.IsChanged && paper[TextDocument<JsonText>.Own] == other && paper.Done.Count == 4);
        // What the other did is a step, below which are those of before.
        Check.True(paper.Undo() && paper.IsChanged && paper[TextDocument<JsonText>.Own]!.Contains("8") && paper[TextDocument<JsonText>.Own]!.Contains("walk"), "it is taken back");
        Check.True(paper.Undo() && paper[Beside] is null && paper.Undo() && paper[TextDocument<JsonText>.Own]!.Contains("9"), "and so is what was done before it");
        while (paper.Redo()) { }
        Check.True(!paper.IsChanged && paper[TextDocument<JsonText>.Own] == other, "done again it is what is in the file");
        paper.Give("cut", "5", part: Beside);
        File.WriteAllText(Path.Combine(folder, "paper.beside"), "{ \"cut\": 4, \"by\": \"other\" }");
        Check.True(!paper.FollowDisk() && paper[Beside] == "{ \"cut\": 5, \"by\": \"other\" }", "both changes are in it");
        paper.Undo();
        Check.True(paper[Beside] == "{ \"cut\": 4, \"by\": \"other\" }" && !paper.IsChanged, "and only the one here is taken back");
        paper.Give("speed", "9");
        File.WriteAllText(paper.Path, "{ half");
        Check.True(!paper.FollowDisk() && paper.IsChanged, "one that is being written is let be");
        File.WriteAllText(paper.Path, First);
        Check.True(paper.FollowDisk() && paper[TextDocument<JsonText>.Own]!.Contains("9"));
        File.Delete(paper.Path);
        Check.True(!paper.FollowDisk() && paper.IsChanged, "what is here is nowhere else any more");
        paper.Save();
        Check.True(!paper.IsChanged && Disk(folder).Contains("9"));
    }

    /// <summary>What belongs to a file that is gone has nowhere to go: it neither can be saved nor holds the rest up.</summary>
    private static void PartGone(string folder)
    {
        var paper = Open(folder);
        paper.Give("cut", "4", part: Beside);
        paper.IsBesideGone = true;
        paper.FollowDisk();
        Check.True(!paper.IsChanged, "nothing is left that could be saved");
        paper.Give("speed", "9");
        paper.Save();
        Check.True(!paper.IsChanged && Disk(folder).Contains("9") && !File.Exists(Path.Combine(folder, "paper.beside")));
        // It came back, as from the bin.
        paper.IsBesideGone = false;
        paper.FollowDisk();
        Check.True(paper.IsChanged, "and what was changed is there with it");
        paper.Save();
        Check.True(!paper.IsChanged && Disk(folder, "paper.beside").Contains("4"));
    }

    private static string[] KeptFiles(string folder) => Directory.Exists(Path.Combine(folder, "own", "unsaved")) ? Directory.GetFiles(Path.Combine(folder, "own", "unsaved"), "*.json") : [];

    /// <summary>There is no moment at which a program that is ended would take the work with it.</summary>
    private static void KeptWhileMoved(string folder)
    {
        var paper = Open(folder);
        paper.Give("speed", "9");
        WaitFor(() => KeptFiles(folder).Length == 1);
        var to = Path.Combine(folder, "moved.json");
        File.Move(paper.Path, to);
        paper.GoTo!(to);
        Check.True(KeptFiles(folder) is [var kept] && File.ReadAllText(kept).Contains("moved.json"), "it is kept at its new place at once");
        paper.Undo();
        Check.True(KeptFiles(folder).Length == 0, "what was taken back does not come again");
    }

    /// <summary>What another program wrote is not saved over before the person said so.</summary>
    private static void OthersFirst(string folder)
    {
        var paper = Open(folder);
        paper.Give("speed", "9");
        var theirs = First.Replace("walk", "run");
        File.WriteAllText(paper.Path, theirs);
        paper.Save();
        Check.True(Disk(folder) == theirs && paper.IsChanged && paper[TextDocument<JsonText>.Own]!.Contains("9"), "nothing is written, and nothing is lost");
        paper.FollowDisk();
        paper.Save();
        Check.True(Disk(folder) == theirs && paper.IsChanged, "nor once it was heard of");
        // The same was written there as is here: there is nothing to ask.
        File.WriteAllText(paper.Path, paper[TextDocument<JsonText>.Own]);
        paper.Save();
        Check.True(!paper.IsChanged);

        var asked = new List<bool>();
        var answer = OtherChange.NotNow;
        Paper Asking(string text) => Open(folder, text: text, ask: isSaving =>
        {
            asked.Add(isSaving);
            return answer;
        });
        var over = Asking(First);
        over.Give("speed", "9");
        File.WriteAllText(over.Path, theirs);
        over.Save();
        Check.True(asked is [true] && Disk(folder) == theirs);
        answer = OtherChange.SaveOver;
        over.Save();
        Check.True(!over.IsChanged && Disk(folder).Contains("9") && File.ReadAllText(over.VersionsOf(over.Path)[0].File) == theirs, "what the other wrote is kept");

        (answer, asked) = (OtherChange.KeepMine, []);
        var mine = Asking(First);
        mine.Give("speed", "9");
        File.WriteAllText(mine.Path, theirs);
        mine.FollowDisk();
        Check.True(asked is [false] && mine.IsChanged && Disk(folder) == theirs);
        mine.Save();
        Check.True(asked.Count == 1 && !mine.IsChanged && Disk(folder).Contains("9"), "it is asked once");

        answer = OtherChange.TakeTheirs;
        var other = Asking(First);
        other.Give("speed", "9");
        other.Give("cut", "4", part: Beside);
        File.WriteAllText(other.Path, theirs);
        other.FollowDisk();
        Check.True(!other.IsChanged && other[TextDocument<JsonText>.Own] == theirs && other[Beside] is null);
        Check.True(other.Undo() && other[TextDocument<JsonText>.Own]!.Contains("9") && other[Beside]!.Contains("4") && other.Redo() && !other.IsChanged, "what was given up can still be had");
        // One that cannot be read takes nothing from what is here.
        other.Give("speed", "9");
        File.WriteAllText(other.Path, "<<<<<<< half");
        other.Save();
        Check.True(other.IsChanged && other[TextDocument<JsonText>.Own]!.Contains("9") && Disk(folder).StartsWith("<<<"));
        other.Dispose();

        // Where both changes can be in it there is nothing to ask, but for one that cannot be read.
        (answer, asked) = (OtherChange.NotNow, []);
        var both = Asking(First);
        both.Give("cut", "4", part: Beside);
        File.WriteAllText(Path.Combine(folder, "paper.beside"), "{ \"by\": \"other\" }");
        both.Save();
        Check.True(asked.Count == 0 && Disk(folder, "paper.beside").Contains("other") && Disk(folder, "paper.beside").Contains("4"));
        both.Give("cut", "5", part: Beside);
        File.WriteAllText(Path.Combine(folder, "paper.beside"), "<<<<<<< half");
        both.Save();
        Check.True(asked is [true] && both.IsChanged && Disk(folder, "paper.beside").StartsWith("<<<"));
        both.Dispose();
    }

    private static KeptWork Only(string folder) => KeptStore.Find(Path.Combine(folder, "own"), Kind) is [var only] ? only : throw new Exception("there is not one work");

    private static void WaitFor(Func<bool> isSo)
    {
        for (var tries = 0; tries < 200 && !isSo(); tries++) Thread.Sleep(10);
        Check.True(isSo());
    }

    private static void Kept(string folder)
    {
        var own = Path.Combine(folder, "own");
        var paper = Open(folder);
        paper.Give("speed", "9");
        paper.Give("cut", "4", part: Beside);
        WaitFor(() => Directory.Exists(Path.Combine(own, "unsaved")) && Directory.GetFiles(Path.Combine(own, "unsaved"), "*.json").Length == 1);
        Check.Same(KeptStore.Find(own, Kind).Count, 0, "what somebody works on is not lost");
        // Another editor on the same project does not write over it.
        var second = Open(folder, text: null);
        second.Give("speed", "50");
        second.Leave();
        Check.Same(Directory.GetFiles(Path.Combine(own, "unsaved"), "*.json").Length, 2);
        KeptStore.PutAside(Only(folder));
        Check.Same(KeptStore.Find(own, Kind).Count, 0);
        paper.Leave();
        var work = Only(folder);
        Check.True(work.Path == paper.Path && work.Steps == 2 && KeptStore.Find(own, "another.kind").Count == 0);

        var again = Open(folder, text: null);
        Check.Same(again.TakeKept(work, withoutLast: false), 2);
        Check.True(again.NextUndo == "Unsaved changes" && again[Beside]!.Contains("4") && again[TextDocument<JsonText>.Own]!.Contains("9") && Disk(folder) == First);
        Check.True(KeptStore.Find(own, Kind).Count == 0, "it is worked on again");
        again.Leave();
        var third = Open(folder, text: null);
        Check.Same(third.TakeKept(Only(folder), withoutLast: true), 0, "all of it was the last step by then");
        Check.True(!third.IsChanged && Directory.GetFiles(Path.Combine(own, "unsaved"), "*.json").Length == 0);
        third.Give("speed", "9");
        third.Give("speed", "10");
        third.Leave();
        var fourth = Open(folder, text: null);
        Check.True(fourth.TakeKept(Only(folder), withoutLast: true) == 1 && fourth[TextDocument<JsonText>.Own]!.Contains("9"));
        fourth.Save();
        Check.True(KeptStore.Find(own, Kind).Count == 0 && Directory.GetFiles(Path.Combine(own, "unsaved"), "*.json").Length == 0, "what is saved is kept no more");
        // Closed by the person, who gave it up.
        fourth.Give("speed", "12");
        fourth.Dispose();
        Check.Same(KeptStore.Find(own, Kind).Count, 0);
    }

    /// <summary>One in no file yet, and what the person is to be asked about another time.</summary>
    private static void KeptApart(string folder)
    {
        var own = Path.Combine(folder, "own");
        var made = Open(folder, text: null);
        made.New("{ \"speed\": 1 }");
        made.Give("speed", "2");
        made.Leave();
        var work = Only(folder);
        Check.True(!File.Exists(made.Path) && work.Path == made.Path);
        // Asked about later, while the same file is made and changed anew.
        var next = Open(folder);
        next.Give("speed", "3");
        next.Leave();
        Check.Same(KeptStore.Find(own, Kind).Count, 2, "neither is written over the other");
        var again = Open(folder, text: null);
        again.TakeKept(work, withoutLast: false);
        Check.True(again[TextDocument<JsonText>.Own] == "{ \"speed\": 2 }" && again.IsChanged);
        var bytes = File.ReadAllBytes(work.Kept);
        again.Leave();
        // Cut off in the middle, as by a disk that failed.
        File.WriteAllBytes(work.Kept, bytes[..(bytes.Length / 2)]);
        Check.Same(KeptStore.Find(own, Kind).Count, 1);
    }
}
