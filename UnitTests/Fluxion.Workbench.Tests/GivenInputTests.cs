// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Platform;
using Fluxion.RendererCore.UI;
using Fluxion.Workbench.Commands;
using Fluxion.Workbench.Docking;
using Fluxion.Workbench.Interface;
using Event = Fluxion.Platform.Event;

namespace Fluxion.Workbench.Tests;

/// <summary>The mouse and the keys while they are for another program that is worked in within a panel.</summary>
static class GivenInputTests
{
    private const string Game = "test.game", Notes = "test.notes";

    private sealed class PlainPanel : Panel
    {
        public readonly List<PanelInputKind> Heard = [];
        public Action? Pressed;

        public override void Draw(PanelUi ui) => ui.Text("Here");

        public override bool Handle(in PanelInput input)
        {
            Heard.Add(input.Kind);
            if (input.Kind != PanelInputKind.Pressed || Pressed is null) return false;
            Pressed();
            return true;
        }
    }

    private sealed class Taker : IInputTaker
    {
        public readonly List<EventKind> Heard = [];
        public bool Throws;
        public int TimesLetGo;
        public CursorMode Pointer { get; set; }
        public Box? Typing => null;
        /// <summary>What lies to the right of it is not its own.</summary>
        public float Width = float.MaxValue;

        public bool Take(in Event happened)
        {
            if (Throws) throw new InvalidOperationException("broken on purpose");
            if (happened.Kind == EventKind.MouseButton && happened.Button.X > Width) return false;
            Heard.Add(happened.Kind);
            return true;
        }

        public void LetGo() => TimesLetGo++;
    }

    public static void Run()
    {
        using var shell = new Shell(new ShellOptions { Title = "Test", Offscreen = true, Software = true, Width = 1000, Height = 600 });
        var (panel, notes) = (new PlainPanel(), new PlainPanel());
        shell.AddPanel(Game, "Cube", () => panel);
        shell.AddPanel(Notes, "Pen", () => notes);
        var layout = new DockLayout();
        layout.Open(Game);
        layout.Open(Notes, DockHome.Right);
        shell.UseLayout(layout);
        var (kept, other) = (0, 0);
        shell.Commands.AddAll(
        [
            new("test.stop", "Stop", () => kept++) { Keys = [Chord.Parse("Ctrl+Shift+F8")], IsKept = true },
            new("test.leave", "Leave", shell.TakeInputBack) { Keys = [Chord.Parse("Ctrl+Shift+F9")], IsKept = true },
            new("test.save", "Save", () => other++) { Keys = [Chord.Parse("Ctrl+Shift+F10")] },
        ]);
        shell.Frame();
        shell.Frame();
        var taker = new Taker();

        // Before that all is the window's own.
        KeyDown(Key.F10, Mods.Control | Mods.Shift);
        Check.Same(other, 1);
        Check.Same(shell.IsInputGiven, false);

        // The press by which it is given goes to the panel, and the release to the other one already.
        panel.Pressed = () => shell.GiveInput(panel, taker);
        Press(100, 200, isDown: true);
        Check.True(shell.IsInputGiven);
        Press(100, 200, isDown: false);
        AreSame(taker.Heard, [EventKind.MouseButton]);

        // Keys, letters and the wheel are not the window's any more, but for those of commands that it keeps.
        panel.Heard.Clear();
        taker.Heard.Clear();
        KeyDown(Key.F10, Mods.Control | Mods.Shift);
        shell.Answer(new() { Kind = EventKind.Char, Character = new() { Codepoint = 's' } });
        shell.Answer(new() { Kind = EventKind.Scroll, Scroll = new() { Y = 1 } });
        KeyDown(Key.F8, Mods.Control | Mods.Shift);
        AreSame(taker.Heard, [EventKind.Key, EventKind.Key, EventKind.Char, EventKind.Scroll, EventKind.Key]);
        Check.Same((kept, other), (1, 1));
        Check.True(panel.Heard.TrueForAll(heard => heard == PanelInputKind.Key), "only the kept key is told to the panel in front");

        // A free pointer is over what it is over in the window too; a locked one is not.
        taker.Heard.Clear();
        notes.Heard.Clear();
        Move(900, 300);
        AreSame(taker.Heard, [EventKind.Cursor]);
        AreSame(notes.Heard, [PanelInputKind.Moved]);
        taker.Pointer = CursorMode.Disabled;
        Move(910, 300);
        AreSame(notes.Heard, [PanelInputKind.Moved]);
        // Wherever a locked pointer stands, its buttons are the other one's.
        Press(910, 300, isDown: true);
        Press(910, 300, isDown: false);
        Check.True(shell.IsInputGiven);
        AreSame(notes.Heard, [PanelInputKind.Moved]);

        // By a command, a press elsewhere, a question, another program in front or another panel the window has all of it back.
        KeyDown(Key.F9, Mods.Control | Mods.Shift);
        Check.Same((shell.IsInputGiven, taker.TimesLetGo), (false, 1));
        taker.Pointer = CursorMode.Normal;
        shell.GiveInput(panel, taker);
        Press(900, 300, isDown: true);
        Press(900, 300, isDown: false);
        Check.Same((shell.IsInputGiven, taker.TimesLetGo), (false, 2));
        Check.True(notes.Heard.Contains(PanelInputKind.Pressed), "the press is the other panel's");
        shell.GiveInput(panel, taker);
        taker.Width = 50;
        Press(100, 200, isDown: true);
        Press(100, 200, isDown: false);
        Check.Same(taker.TimesLetGo, 3, "a press in the panel that is not for it");
        // That press gave it again, by what this panel does.
        Check.True(shell.IsInputGiven);
        shell.Answer(new() { Kind = EventKind.Focus });
        Check.Same((shell.IsInputGiven, taker.TimesLetGo), (false, 4));
        shell.GiveInput(panel, taker);
        _ = shell.Ask(new("Sure?", "Really?", "Yes"));
        shell.Frame();
        Check.Same((shell.IsInputGiven, taker.TimesLetGo), (false, 5));
        KeyDown(Key.Escape, Mods.None);
        shell.Frame();
        shell.GiveInput(panel, taker);
        shell.Open(Notes);
        shell.Frame();
        Check.Same((shell.IsInputGiven, taker.TimesLetGo), (false, 6));

        // What is held down as it is given comes up for the window, which would wait for that for ever.
        notes.Heard.Clear();
        shell.Answer(new() { Kind = EventKind.Key, Key = new() { Key = Key.W, Action = KeyAction.Press } });
        shell.GiveInput(panel, taker);
        AreSame(notes.Heard, [PanelInputKind.Key, PanelInputKind.KeyUp]);

        // One that throws has it no longer.
        taker.Throws = true;
        Check.Throws<InvalidOperationException>(() => KeyDown(Key.A, Mods.None));
        shell.TakeInputBack();
        Check.Same(shell.IsInputGiven, false);

        static void AreSame<T>(List<T> heard, T[] wanted) => Check.Same(string.Join(' ', heard), string.Join(' ', wanted));
        void Move(float x, float y) => shell.Answer(new() { Kind = EventKind.Cursor, Cursor = new() { X = x, Y = y } });
        void Press(float x, float y, bool isDown)
        {
            shell.Answer(new() { Kind = EventKind.MouseButton, Button = new() { Button = MouseButton.Left, Action = isDown ? KeyAction.Press : KeyAction.Release, X = x, Y = y } });
            shell.Frame();
        }
        void KeyDown(Key key, Mods held)
        {
            foreach (var action in (ReadOnlySpan<KeyAction>)[KeyAction.Press, KeyAction.Release]) shell.Answer(new() { Kind = EventKind.Key, Key = new() { Key = key, Action = action, Mods = held } });
        }
    }
}
