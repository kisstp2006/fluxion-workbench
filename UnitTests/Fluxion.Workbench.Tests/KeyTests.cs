// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Platform;
using Fluxion.Workbench.Commands;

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
    }
}
