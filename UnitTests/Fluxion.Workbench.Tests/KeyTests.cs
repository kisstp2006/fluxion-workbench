// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Platform;
using Fluxion.Plugins.Kernel;
using Fluxion.Workbench.Commands;
using Fluxion.Workbench.Interface;
using Fluxion.Workbench.Settings;

namespace Fluxion.Workbench.Tests;

static class KeyTests
{
    public static void Run()
    {
        foreach (var (text, chord) in ((string, Chord)[])[("Ctrl+Shift+P", new(Key.P, Mods.Control | Mods.Shift)), ("F5", new(Key.F5)), ("[", new(Key.LeftBracket)), ("Ctrl+,", new(Key.Comma, Mods.Control)), ("5", new(Key.D5)),
            ("Num5", new(Key.Kp5)), ("Alt+LeftDrag", new(PointerAct.LeftDrag, Mods.Alt)), ("Wheel", new(PointerAct.Wheel)), ("Esc", new(Key.Escape)), ("Ctrl+=", new(Key.Equal, Mods.Control))])
        {
            Check.Same(Chord.Parse(text), chord);
            Check.Same(chord.ToString(), text);
        }
        Check.Same(Chord.Parse("shift + control + p"), Chord.Parse("Ctrl+Shift+P"));
        Check.Same(new Chord(Key.A, Mods.Control | Mods.CapsLock | Mods.NumLock), Chord.Parse("Ctrl+A"));
        foreach (var text in (string[])["", "Ctrl+", "Hyper+A", "Ctrl+Nothing", "+", "Ctrl"]) Check.True(!Chord.TryParse(text, out _), text);

        Command[] commands = [new("save", "Save", () => { }) { Keys = [Chord.Parse("Ctrl+S")] }, new("move", "Move", () => { }) { Keys = [Chord.Parse("W")], In = "view" },
            new("other", "Other", () => { }) { Keys = [Chord.Parse("Ctrl+S"), Chord.Parse("Ctrl+O")] }, new("close", "Close", () => { }) { Keys = [Chord.Parse("W")] }];
        var map = new KeyMap(commands);
        Check.Same(map.Find(Chord.Parse("Ctrl+S"), "view"), "save");
        Check.Same(map.Find(Chord.Parse("W"), "view.tiles", "view"), "move");
        Check.Same(map.Find(Chord.Parse("W"), "tree"), "close");
        Check.Same(map.Find(Chord.Parse("Q")), null);
        Check.Same(map.Clashes.Single(), new("everywhere", Chord.Parse("Ctrl+S"), "save", "other"));
        Check.Same(map.Shown("other"), "Ctrl+O");

        var set = KeySet.Parse("""{ "keys": { "view": { "move": ["G", "M"], "gone": "K" }, "everywhere": { "close": null, "other": "Ctrl+S" } } }""");
        var users = new KeySet(null, []).With("save", "everywhere", Chord.Parse("F2"));
        map = new(commands, set, users);
        Check.Same(map.Find(Chord.Parse("G"), "view"), "move");
        Check.Same(map.Find(Chord.Parse("W"), "view"), null);
        Check.Same(map.Find(Chord.Parse("Ctrl+S")), "other");
        Check.Same(map.Find(Chord.Parse("F2")), "save");
        Check.Same(string.Join(' ', map.Of("move")), "G M");
        Check.Same(map.Clashes.Count, 1);
        Check.Same(KeySet.Parse(set.ToJson()).ToJson(), set.ToJson());
        Check.Same(users.Without("save").Entries.Count, 0);
        // A command that stands twice in a hand-written set, whose first chord another one takes.
        map = new(commands, KeySet.Parse("""{ "keys": { "view": { "move": ["K", "K"] }, "everywhere": { "move": "J" } } }"""), new KeySet(null, [new("view", "move", [Chord.Parse("L")]), new("everywhere", "move", [Chord.Parse("J")]), new("view", "close", [Chord.Parse("L")])]));
        Check.Same(map.Find(Chord.Parse("L"), "view"), "close");
        Check.Same(map.Clashes.Count, 1);
        // What a person gives last is what they get.
        users = new KeySet(null, []).With("save", "everywhere", Chord.Parse("F4")).With("other", "everywhere", Chord.Parse("F4"));
        Check.Same(new KeyMap(commands, KeySet.Parse(users.ToJson())).Find(Chord.Parse("F4")), "other");
        foreach (var text in (string[])["", "[]", """{ "keys": { "view": { "a": "Ctrl+Nix" } } }""", """{ "keys": { "view": 3 } }"""]) Check.Throws<FormatException>(() => KeySet.Parse(text));
        SameActs();
        FormerIds();
        Hints();
        Walks();
        Letters();
    }

    /// <summary>What is the same act in another place has the keys that the chosen set gives the first, unless the set names it.</summary>
    private static void SameActs()
    {
        static Command One(string id, string place, string? like = null, string? key = null) => new(id, id, () => { }) { In = place, SameAs = like, Keys = key is null ? [] : [Chord.Parse(key)] };
        Command[] commands = [One("files.delete", "files", "scene.delete", "Delete"), One("files.copy", "files", "scene.copy", "Ctrl+D"), One("files.up", "files", key: "A"), One("files.lonely", "files", "nobody", "F9"),
            One("scene.delete", "scene", key: "Delete"), One("scene.copy", "scene", key: "Ctrl+D")];
        var usual = new KeyMap(commands);
        Check.Same(usual.Find(Chord.Parse("Delete"), "files"), "files.delete");
        Check.Same(usual.Find(Chord.Parse("F9"), "files"), "files.lonely");
        var set = KeySet.Parse("""{ "keys": { "scene": { "scene.delete": ["X", "A"], "scene.copy": "Shift+D" } } }""");
        var map = new KeyMap(commands, set);
        Check.Same(map.Find(Chord.Parse("X"), "files"), "files.delete");
        Check.Same(map.Find(Chord.Parse("Shift+D"), "files"), "files.copy");
        Check.Same(map.Find(Chord.Parse("Ctrl+D"), "files"), null);
        // A key that another command has there stays its own.
        Check.Same(map.Find(Chord.Parse("A"), "files"), "files.up");
        Check.Same(map.Shown("files.delete"), "X");
        Check.Same(map.Find(Chord.Parse("X"), "scene"), "scene.delete");
        map = new(commands, set, new KeySet(null, []).With("files.delete", "files", Chord.Parse("F8")));
        Check.Same(map.Find(Chord.Parse("X"), "files"), null);
        Check.Same(map.Find(Chord.Parse("F8"), "files"), "files.delete");
    }

    /// <summary>The keys that a person gave a command go along with it to another plugin.</summary>
    private static void FormerIds() => Check.InFolder(folder =>
    {
        var user = Path.Combine(folder, "keys.json");
        File.WriteAllText(user, """{ "keys": { "everywhere": { "old.open": "Ctrl+J", "old.close": "Ctrl+K", "new.close": "Ctrl+L" } } }""");
        var plugin = Directory.CreateDirectory(Path.Combine(folder, "plugins", "new")).FullName;
        File.WriteAllText(Path.Combine(plugin, PluginCard.FileName), """{ "id": "new", "rows": [{ "kind": "command", "id": "open", "formerly": "old.open" }, { "kind": "command", "id": "close", "formerly": "old.close" }] }""");
        using var host = PluginHost.Start(new() { Folders = [new(Path.Combine(folder, "plugins"), FromSource: false, Ours: true)] });
        var keys = new Keys(host.Context, new RowFiles(host), new CommandTable(host.Context, () => host.Words), new SettingStore(null), user);
        Check.Same(keys.Map.Find(Chord.Parse("Ctrl+J")), "new.open", "what was given under the old id counts");
        Check.True(keys.Map.Find(Chord.Parse("Ctrl+K")) is null && keys.Map.Find(Chord.Parse("Ctrl+L")) == "new.close", "what was given under the new one goes before it");
        keys.Give("new.close", KeyMap.Everywhere, Chord.Parse("Ctrl+M"));
        Check.Same(string.Join(", ", KeySet.Parse(File.ReadAllText(user)).Entries.Select(static entry => $"{entry.Command} {entry.Chords[0]}")), "new.close Ctrl+M, new.open Ctrl+J", "what the file has after the next change");
        keys.PutBack("new.open");
        Check.Same(keys.Map.Find(Chord.Parse("Ctrl+J")), null, "it can be taken back as others");
    });

    private static void Hints()
    {
        var map = new KeyMap([new("look", "Look", () => { }) { Keys = [Chord.Parse("Ctrl+Shift+F")] }, new("none", "None", () => { })]);
        Check.Same(string.Join('|', KeyHints.In("Click: pick · {keys:look}: look at it: now · {keys:none}: nothing · {keys:gone}: nothing · no hint", map)), "(Click, pick)|(Ctrl Shift F, look at it: now)");
        Check.Same(KeyHints.Spaced("Ctrl++"), "Ctrl +");
    }

    private static void Walks()
    {
        // Ten tiles, four beside each other: 0-3, 4-7, 8 9.
        foreach (var (key, at, to) in ((Key, int, int?)[])[(Key.Right, 3, 4), (Key.Left, 0, 0), (Key.Down, 1, 5), (Key.Down, 7, 9), (Key.Down, 8, 8), (Key.Up, 2, 2), (Key.Up, 9, 5), (Key.Home, 6, 0), (Key.End, 6, 9), (Key.Down, -1, 0), (Key.End, -1, 9), (Key.A, 3, null)])
            Check.Same(ListWalk.To(key, at, 10, across: 4), to, $"{key} from {at}");
        Check.Same(ListWalk.To(Key.Right, 3, 10), null);
        Check.Same(ListWalk.To(Key.Up, 1, 10, first: 1), 1);
        Check.Same(ListWalk.To(Key.Down, 0, 0), null);
    }

    private static void Letters()
    {
        var clock = new Clock();
        var walk = new LetterWalk(clock);
        string[] names = ["The list", "apple", "Bread", "beer", "beet root", "Cider"];
        int? Type(string letter, int at) => walk.To(letter, at, names.Length, index => names[index], first: 1);

        Check.Same(Type("b", 1), 2);
        Check.Same(Type("e", 2), 3, "two letters are a longer beginning");
        clock.Now += LetterWalk.Forgets;
        Check.Same(Type("b", 3), 4, "after a while it is a new one, that goes on from where one is");
        Check.Same(Type("b", 4), 2, "the same again goes round");
        clock.Now += LetterWalk.Forgets;
        Check.Same(Type("T", 1), null, "what is above the first is not gone to");
        clock.Now += LetterWalk.Forgets;
        foreach (var letter in (string[])["b", "e", "e", "t", " "]) Check.Same(Type(letter, 3), letter is "e" ? 3 : 4, letter);
        clock.Now += LetterWalk.Forgets;
        Check.Same(Type(" ", 1), null);
        Check.Same(Type("a", -1), 1);
        Check.Same(new LetterWalk(clock).To("a", 0, 0, index => names[index]), null);
    }

    private sealed class Clock : TimeProvider
    {
        public TimeSpan Now { get; set; }
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => Now.Ticks;
    }
}
