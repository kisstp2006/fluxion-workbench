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
        protected override string? FileOf(Guid part) => part == Own ? Path : BesideFile;
        protected override Guid? PartOf(string file) => file == Path ? Own : file == BesideFile ? TextTests.Beside : null;
        protected override bool Merges(Guid part) => part != Own;
        public void New(string text) => Take(Own, JsonText.Read(Encoding.UTF8.GetBytes(text), "new"), isSaved: false);
        public string? this[Guid part] => TextOf(part)?.ToString();
        public bool Give(string path, string? json, string? goesOnWith = null, Guid part = default, string? step = null) =>
            Change(step ?? path, draft => draft[part] = JsonTexts.With(draft[part], [new(path, json)], ""), goesOnWith);
    }

    private static Paper Open(string folder, int versions = 10, string? text = First)
    {
        if (text is not null) File.WriteAllText(Path.Combine(folder, "paper.json"), text);
        var own = Path.Combine(folder, "own");
        return new(folder, new(own) { Versions = new(own, () => versions), KeepsAfter = TimeSpan.FromMilliseconds(20) });
    }

    private static string Disk(string folder, string file = "paper.json") => File.ReadAllText(Path.Combine(folder, file));

    public static void Run()
    {
        Check.InFolder(Names);
        Check.InFolder(Steps);
        Check.InFolder(Drags);
        Check.InFolder(Versions);
        Check.InFolder(Followed);
        Check.InFolder(Kept);
        Check.InFolder(KeptApart);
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
        Check.True(!paper.FollowDisk() && !paper.IsChanged && paper[TextDocument<JsonText>.Own] == other && paper.Done.Count == 0);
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
        paper.Save();
        Check.Same(File.ReadAllText(paper.VersionsOf(paper.Path)[0].File), First, "what the other wrote");
        File.Delete(paper.Path);
        Check.True(!paper.FollowDisk() && paper.IsChanged, "what is here is nowhere else any more");
        paper.Save();
        Check.True(!paper.IsChanged && Disk(folder).Contains("9"));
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
        Check.Same(again.TakeKept(work, withoutLast: false, "Unsaved"), 2);
        Check.True(again.NextUndo == "Unsaved" && again[Beside]!.Contains("4") && again[TextDocument<JsonText>.Own]!.Contains("9") && Disk(folder) == First);
        Check.True(KeptStore.Find(own, Kind).Count == 0, "it is worked on again");
        again.Leave();
        var third = Open(folder, text: null);
        Check.Same(third.TakeKept(Only(folder), withoutLast: true, "Unsaved"), 0, "all of it was the last step by then");
        Check.True(!third.IsChanged && Directory.GetFiles(Path.Combine(own, "unsaved"), "*.json").Length == 0);
        third.Give("speed", "9");
        third.Give("speed", "10");
        third.Leave();
        var fourth = Open(folder, text: null);
        Check.True(fourth.TakeKept(Only(folder), withoutLast: true, "Unsaved") == 1 && fourth[TextDocument<JsonText>.Own]!.Contains("9"));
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
        again.TakeKept(work, withoutLast: false, "Unsaved");
        Check.True(again[TextDocument<JsonText>.Own] == "{ \"speed\": 2 }" && again.IsChanged);
        var bytes = File.ReadAllBytes(work.Kept);
        again.Leave();
        // Cut off in the middle, as by a disk that failed.
        File.WriteAllBytes(work.Kept, bytes[..(bytes.Length / 2)]);
        Check.Same(KeptStore.Find(own, Kind).Count, 1);
    }
}
