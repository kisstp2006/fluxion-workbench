// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Platform;
using Fluxion.Rhi;
using Fluxion.Workbench.Commands;
using Fluxion.Workbench.Docking;
using Fluxion.Workbench.Interface;

namespace Fluxion.Workbench.Tests;

/// <summary>What must not lose anything or stop the window: panels that throw or open others while they are drawn, typing
/// that is cut short, buttons and keys held while something else happens, files that cannot be read or written.</summary>
static class ShellFaultTests
{
    private const string Main = "test.main", Side = "test.side", Bottom = "test.bottom", Behind = "test.behind";
    private const int Size = 4;

    private sealed class Maothers : Panel
    {
        public string Name = "old";
        public float Broken = float.NaN;
        public int Changes, TilesDrawn;
        public Action<PanelUi>? Also;
        public Func<PanelInput, bool>? Takes;
        public bool HintsThrow;
        public PictureId Picture;
        public string Kept = "";

        public override IReadOnlyList<(string Keys, string Does)> Hints => HintsThrow ? throw new InvalidOperationException("no hints") : [("Drag", "move")];
        public override bool Handle(in PanelInput input) => Takes?.Invoke(input) == true;
        public override string? Save() => Kept.Length > 0 ? Kept : null;

        public override void Draw(PanelUi ui)
        {
            using (ui.Row(width: 200)) ui.TextField("name", ref Name);
            using (ui.Row(width: 200))
                if (ui.Number("broken", ref Broken)) Changes++;
            if (ui.Button("open", "Open")) Shell.Open(Side);
            Also?.Invoke(ui);
            if (!Picture.IsNone)
                using (ui.Row(100, width: 100)) ui.Picture(Picture, 100, 100);
            TilesDrawn = 0;
            foreach (var index in ui.Tiles("tiles", 1000))
            {
                TilesDrawn++;
                using (ui.Tile($"tile{index}", "Tile")) { }
            }
        }
    }

    private sealed class SidePanel : Panel
    {
        public override void Draw(PanelUi ui) => ui.Text("Side");
    }

    /// <summary>One with something that may not be saved, which it asks about before it is closed.</summary>
    private sealed class UnsavedPanel : Panel
    {
        public bool Is;
        public int Asked;
        public override bool IsChanged => Is;
        public override bool MayClose() => Asked++ > 0;
        public override void Draw(PanelUi ui) => ui.Text("Behind");
    }

    public static void Run() => Check.InFolder(folder =>
    {
        var layoutFile = Path.Combine(folder, "layout.json");
        File.WriteAllText(layoutFile, "{ \"root\": ");
        using (var shell = Opened(folder))
        {
            Check.True(File.Exists(layoutFile + ".broken"), "a layout that cannot be read is put aside");
            var main = new Maothers();
            shell.AddPanel(Main, "Cube", () => main);
            shell.AddPanel(Side, "Globe", () => new SidePanel());
            shell.AddPanel(Bottom, "Globe", () => throw new InvalidOperationException("cannot be made"));
            var layout = new DockLayout();
            layout.Open(Main);
            layout.Add(Bottom, layout.Root, DockSide.Below);
            shell.UseLayout(layout);
            Frames(shell);
            TypingCounts(shell, main);
            Check.Same(main.Changes, 0, "a number that is none does not change by being drawn");
            FaultsAreTold(shell, main);
            KeysFollowTheTab(shell, main);
            Unfolds(shell, main);
            ButtonsAndKeys(shell, main);
            GoesOn(shell, main);
            FieldMenu(shell, main);
            SearchEntered(shell, main);
            Pictures(shell, main, Path.Combine(folder, "picture.png"));
            Lists(shell, main);

            // A panel that opens another, in a part of the window that was not there.
            Click(shell, main, "open");
            Check.True(shell.Layout.Find(Side) is { IsActive: true } && shell.PanelAtFront is SidePanel);
            main.Also = ui => shell.UseLayout(With(Main, Side));
            shell.Redraw();
            shell.Frame();
            main.Also = null;
            Frames(shell);

            // What was closed is found again among the commands, which say whether it is open.
            Check.True(shell.UseLayout("fluxion.paint") && !shell.UseLayout("fluxion.nowhere"));
            Check.True(shell.Commands.Find(Shell.LayoutCommand + "fluxion.build") is { } build && build.Menus.Contains(Shell.WindowMenu) && shell.Commands.Run(build.Id));
            Check.True(shell.MenuOf(Shell.WindowMenu).Count >= 2 && shell.Layout.Find(Main) is null);

            // The line between two groups stands where the first of its group is hidden too, and never above all.
            const string SomeMenu = "test.menu";
            var isShown = true;
            shell.Commands.Add(new("test.above", "Above", () => { }) { Menus = [SomeMenu], Group = "1", Asked = () => isShown ? CommandState.CanRun : CommandState.Hidden });
            shell.Commands.Add(new("test.hidden", "Hidden", () => { }) { Menus = [SomeMenu], Group = "2", Order = 1, Asked = () => CommandState.Hidden });
            shell.Commands.Add(new("test.below", "Below", () => { }) { Menus = [SomeMenu], Group = "2", Order = 2 });
            Check.Same(string.Join(' ', shell.MenuOf(SomeMenu).Select(item => (item.Title, item.StartsGroup))), "(Above, False) (Below, True)");
            isShown = false;
            Check.Same(string.Join(' ', shell.MenuOf(SomeMenu).Select(item => (item.Title, item.StartsGroup))), "(Below, False)");

            // What went wrong stays at the foot until it is put away, by whoever knows that it is true no longer.
            shell.Notify("It went wrong.", NoticeKind.Fault);
            shell.Notify("It is done.");
            shell.PutAway("It went wrong.");
            Check.True(shell.Notices.Contains("It is done.") && !shell.Notices.Contains("It went wrong."));
            shell.UseLayout(With(Main, Side));
            Frames(shell);

            main.Kept = "where it was";
            shell.CloseTab(shell.Layout.Find(Main)!);
            main.Kept = "";
            Check.Same(shell.Open(Main)!.Tab.State, "where it was");
            shell.Frame();
        }
        Check.True(File.ReadAllText(layoutFile).Contains("where it was"), "the layout is kept with what its panels said");

        // What cannot be written is told and ends nothing.
        File.SetAttributes(layoutFile, FileAttributes.ReadOnly);
        using (var shell = Opened(folder))
        {
            shell.AddPanel(Side, "Globe", () => new SidePanel());
            shell.Open(Side);
            shell.Frame();
        }
        File.SetAttributes(layoutFile, FileAttributes.Normal);
        EndsWithItsCard(folder);
    });

    /// <summary>A tab that is clicked has the keys, also one whose panel was never seen; one that opens by itself has them not.</summary>
    private static void KeysFollowTheTab(Shell shell, Maothers main)
    {
        var before = shell.Layout;
        Begin();
        Click(shell, main, "name");
        shell.Open(Side, goesThere: false);
        Frames(shell);
        Check.True(shell.Layout.Find(Side) is { IsActive: true } && shell.PanelAtFront == main, "it is seen, and the keys stay where they were");
        shell.GoTo(shell.Layout.Find(Side)!);
        Frames(shell);
        Check.True(shell.PanelAtFront is SidePanel, "whoever goes to it has the keys there, though it was seen already");
        var seen = shell.Layout.Stacks.Select(static stack => stack.Active).ToArray();
        shell.AddPanel(Behind, "Globe", () => new UnsavedPanel());
        var behind = shell.OpenBehind(Behind, "its state");
        Frames(shell);
        Check.True(behind is { IsActive: false, State: "its state" } && shell.Layout.Stacks.Select(static stack => stack.Active).SequenceEqual(seen) && shell.PanelAtFront is SidePanel, "what opens behind changes nothing that is seen");
        var unsaved = shell.Panels.OfType<UnsavedPanel>().Single();
        var saved = LightIn(shell, behind);
        unsaved.Is = true;
        Check.True(LightIn(shell, behind) > saved, "its tab has a dot while it is not saved, though nobody looked at it yet");
        shell.CloseTab(behind);
        Check.True(unsaved.Asked == 1 && shell.Layout.Tabs.Contains(behind), "it is asked before it is closed");
        shell.CloseTab(behind);
        Check.True(!shell.Layout.Tabs.Contains(behind), "it is closed after that");

        Begin();
        var tab = shell.Ui.BoxOf("tab." + Side)!.Value;
        shell.PointerMoved(tab.X + tab.Width / 2, tab.Y + tab.Height / 2);
        Press(shell);
        shell.Frame();
        Check.True(shell.PanelAtFront is SidePanel, $"{shell.PanelAtFront} has the keys");
        shell.UseLayout(before);
        Frames(shell);

        void Begin()
        {
            var layout = With(Main, Side);
            layout.Add(Bottom, layout.Find(Side)!.Stack);
            shell.UseLayout(layout);
            Frames(shell);
        }
    }

    /// <summary>What stands in a section that is folded in is brought into sight from outside: a thing by its id, and a field by its name.</summary>
    private static void Unfolds(Shell shell, Maothers main)
    {
        Unfolds(shell, main, static (ui, sought) => ui.Button(sought, "Sought"), static (ui, sought) => ui.NumberOf(sought));
        Unfolds(shell, main, static (ui, sought) => ui.Field(sought).Dispose(), static (ui, sought) => ui.NumberOfField(sought));
    }

    private static void Unfolds(Shell shell, Maothers main, Action<PanelUi, string> draw, Func<PanelUi, string, ulong> numberOf)
    {
        const string List = "long", Card = "card", Sought = "sought";
        const int Above = 60;
        var (isSought, isShown) = (false, false);
        main.Also = ui =>
        {
            using (ui.Column(width: 200, height: 100))
            using (ui.Scroll(List))
            {
                for (var row = 0; row < Above; row++) ui.Text("above");
                using (ui.Scope("inner"))
                {
                    if (isSought) ui.Unfold(Card);
                    if (ui.Section(Card, "Card", opens: false).IsOpen) draw(ui, Sought);
                }
            }
            ulong number;
            using (ui.Scope("inner")) number = numberOf(ui, Sought);
            if (isSought) isShown = ui.Reveal(List, number);
        };
        Frames(shell);
        isSought = true;
        Frames(shell);
        Frames(shell);
        Check.True(isShown, "it is open, and within what is seen of the list");
        main.Also = null;
        Frames(shell);
    }

    private static void TypingCounts(Shell shell, Maothers main)
    {
        // Keys that do something, and questions, count what was typed first.
        var seen = "";
        using var saving = shell.Commands.Add(new("test.save", "Save", () => seen = main.Name) { Keys = [Chord.Parse("Ctrl+Shift+F9")] });
        Click(shell, main, "name");
        Type(shell, "typed");
        shell.KeyTurned(Key.F9, KeyAction.Press, Mods.Control | Mods.Shift);
        shell.KeyTurned(Key.F9, KeyAction.Release, Mods.Control | Mods.Shift);
        Check.Same(seen, "typed");

        Click(shell, main, "name");
        Type(shell, "again");
        var (name, begins) = ("", true);
        var asked = shell.Ask(new("Name it", null, "Cancel", "Name")
        {
            Body = ui =>
            {
                ui.TextField("called", ref name);
                if (begins) ui.TypeInto("called");
                begins = false;
            },
        });
        Check.Same(main.Name, "again");
        Frames(shell);
        Type(shell, "Lamp");
        shell.KeyTurned(Key.Enter, KeyAction.Press);
        shell.Frame();
        Check.True(asked.Wait(1000) && asked.Result == 1 && name == "Lamp", $"Enter in a field answers: {name}");

        // Who types on at once after the key that opens a field does not have to wait for it.
        (name, begins) = ("", true);
        using var opening = shell.Commands.Add(new("test.open", "Open", () => asked = shell.Ask(new("Name it", null, "Cancel", "Name")
        {
            Body = ui =>
            {
                ui.TextField("quickly", ref name);
                if (begins) ui.TypeInto("quickly");
                begins = false;
            },
        })) { Keys = [Chord.Parse("Ctrl+Shift+F8")] });
        shell.KeyTurned(Key.F8, KeyAction.Press, Mods.Control | Mods.Shift);
        shell.KeyTurned(Key.F8, KeyAction.Release, Mods.Control | Mods.Shift);
        foreach (var (key, letter) in new[] { (Key.O, "O"), (Key.A, "a"), (Key.K, "k") })
        {
            shell.KeyTurned(key, KeyAction.Press);
            shell.Typed(letter);
            shell.KeyTurned(key, KeyAction.Release);
        }
        shell.KeyTurned(Key.Enter, KeyAction.Press);
        shell.Frame();
        Check.True(asked.Wait(1000) && asked.Result == 1 && name == "Oak", $"no letter is lost: {name}");

        // Lines go on with Enter.
        var lines = "";
        main.Also = ui => ui.TextField("lines", ref lines, new() { Lines = true, Height = 60 });
        Frames(shell);
        Click(shell, main, "lines");
        Type(shell, "a");
        shell.KeyTurned(Key.Enter, KeyAction.Press);
        Type(shell, "b");
        shell.KeyTurned(Key.F9, KeyAction.Press, Mods.Control | Mods.Shift);
        shell.KeyTurned(Key.F9, KeyAction.Release, Mods.Control | Mods.Shift);
        Check.Same(lines, "a\nb");
        main.Also = null;
        Frames(shell);
    }

    private static void FaultsAreTold(Shell shell, Maothers main)
    {
        main.HintsThrow = true;
        shell.Redraw();
        Frames(shell);
        main.HintsThrow = false;
        // It says what failed, and is made anew when asked.
        var again = Middle(shell, main, "again");
        shell.PointerMoved(again.X, again.Y);
        Press(shell);
        Frames(shell);
        Check.True(shell.Ui.BoxOf("panel." + Main) is not null && Middle(shell, main, "name") != default);

        main.Also = ui =>
        {
            main.Also = null;
            ui.ShowMenu([new("Fails", () => throw new InvalidOperationException("the entry failed"))]);
        };
        shell.PointerMoved(300, 300);
        shell.Redraw();
        Frames(shell);
        shell.PointerMoved(320, 314);
        Press(shell);
        Frames(shell);
        Check.True(!shell.Ui.IsMenuOpen);
        var question = shell.Ask(new("Broken", null, "Good") { Body = _ => throw new InvalidOperationException("the body failed") });
        Frames(shell);
        shell.KeyTurned(Key.Escape, KeyAction.Press);
        Frames(shell);
        Check.True(question.Wait(1000) && question.Result == Shell.NoAnswer, "a question whose fields fail can be left");
    }

    /// <summary>A panel that has the mouse itself is in the midst of something for all of the window, and keys can count wherever the work is.</summary>
    private static void GoesOn(Shell shell, Maothers main)
    {
        const string Going = "test.going";
        var (isEditing, ended, others) = (false, 0, 0);
        main.Also = ui => isEditing = ui.IsEditing;
        main.Takes = static input => input.Kind == PanelInputKind.Pressed;
        var at = Middle(shell, main, "tiles");
        shell.PointerMoved(at.X, at.Y);
        foreach (var isDown in (bool[])[true, false])
        {
            shell.PointerButton(MouseButton.Left, isDown);
            shell.Frame();
            Check.Same(isEditing, isDown, "a drag of its own");
        }
        (main.Also, main.Takes) = (null, null);

        using var end = shell.Commands.Add(new("test.end", "End", () => ended++) { Keys = [Chord.Parse("Esc")], In = Going });
        using var everywhere = shell.Commands.Add(new("test.others", "Others", () => others++) { Keys = [Chord.Parse("Esc")] });
        void Press()
        {
            shell.KeyTurned(Key.Escape, KeyAction.Press);
            shell.KeyTurned(Key.Escape, KeyAction.Release);
            shell.Frame();
        }
        Press();
        using (shell.CountKeysFirst(Going))
        {
            Check.Same(shell.KeyPlacesNow[0], Going);
            Press();
        }
        Press();
        Check.Same((ended, others), (1, 2), "the key ends what goes on, and is that of others before and after");
    }

    private static void ButtonsAndKeys(Shell shell, Maothers main)
    {
        var told = new List<string>();
        main.Takes = input =>
        {
            if (input.Kind is PanelInputKind.Pressed or PanelInputKind.Released) told.Add($"{input.Kind} {input.Button}");
            else if (input.Kind is PanelInputKind.Key or PanelInputKind.KeyUp) told.Add($"{input.Kind} {input.Key}");
            else if (input.Kind == PanelInputKind.Moved && input.Pointer.X < 0) told.Add("outside");
            return input.Kind is PanelInputKind.Pressed or PanelInputKind.Key;
        };
        var at = Middle(shell, main, "tiles");
        shell.PointerMoved(at.X, at.Y);
        // The right button is held while the left one comes and goes, and still belongs to the panel.
        shell.PointerButton(MouseButton.Right, true);
        shell.PointerButton(MouseButton.Left, true);
        shell.PointerButton(MouseButton.Left, false);
        shell.PointerMoved(-5, 10);
        shell.PointerButton(MouseButton.Right, false);
        shell.PointerMoved(-6, 10);
        Check.Same(string.Join(", ", told), "Pressed Right, Pressed Left, Released Left, outside, Released Right");
        told.Clear();
        // A key comes up where it went down, though a question was asked meanwhile.
        shell.KeyTurned(Key.W, KeyAction.Press);
        var question = shell.Ask(new("?", null, "Good"));
        shell.KeyTurned(Key.W, KeyAction.Release);
        Check.Same(string.Join(", ", told), "Key W, KeyUp W");
        shell.Frame();
        shell.KeyTurned(Key.Enter, KeyAction.Press);
        shell.Frame();
        Check.True(question.Wait(1000));
        main.Takes = null;
        shell.Frame();
    }

    private static void FieldMenu(Shell shell, Maothers main)
    {
        var (asked, name) = (0, "Door");
        main.Also = ui =>
        {
            using (ui.Row(width: 200))
            using (ui.Field("Speed")) ui.TextField("speed", ref name);
            if (ui.RightClicked("Speed")) asked++;
        };
        shell.Redraw();
        Frames(shell);
        var at = Middle(shell, main, "speed");
        shell.PointerMoved(at.X, at.Y);
        shell.PointerButton(MouseButton.Right, true);
        Frames(shell);
        shell.PointerButton(MouseButton.Right, false);
        Frames(shell);
        main.Also = null;
        Check.Same(asked, 1);
    }

    /// <summary>Enter in a field that looks for something is told once, with all that was typed.</summary>
    private static void SearchEntered(Shell shell, Maothers main)
    {
        var (wanted, taken, isNew) = ("", new List<string>(), true);
        main.Also = ui =>
        {
            using (ui.Row(width: 200))
            {
                ui.Search("find", ref wanted, "", out var isEntered);
                if (isNew) ui.TypeInto("find");
                isNew = false;
                if (isEntered) taken.Add(wanted);
            }
        };
        shell.Redraw();
        Frames(shell);
        foreach (var letter in "sway") shell.Typed(letter.ToString());
        Frames(shell);
        Check.Same(taken.Count, 0, "before Enter");
        shell.KeyTurned(Key.Enter, KeyAction.Press);
        Frames(shell);
        shell.KeyTurned(Key.Enter, KeyAction.Release);
        Frames(shell);
        main.Also = null;
        Check.Same(string.Join(' ', taken), "sway", "what Enter took");
    }

    private const float PartSize = 20;

    /// <summary>The upper half of a picture.</summary>
    private sealed class Half(PictureId picture) : IOwnDrawing
    {
        public void Draw(OwnPass pass) => pass.Picture(picture, new() { Width = PartSize, Height = PartSize }, new() { Width = 1, Height = 0.5f });
    }

    private static void Pictures(Shell shell, Maothers main, string file)
    {
        // A texture of the device is shown without its alpha, in its place and nowhere else.
        var pixels = new byte[Size * Size * 4];
        for (var pixel = 0; pixel < Size * Size; pixel++) (pixels[pixel * 4], pixels[pixel * 4 + 1]) = (pixel < Size * Size / 2 ? (byte)255 : (byte)0, pixel < Size * Size / 2 ? (byte)0 : (byte)255);
        var texture = shell.Graphics.Device.CreateTexture(new TextureDesc { Width = Size, Height = Size, Format = Format.Rgba8Unorm, Usage = Usage.Sampled }, pixels, "a test's picture");
        main.Picture = shell.Pictures.Add(texture, Size, Size);
        shell.PointerMoved(1, 1);
        Frames(shell);
        shell.SavePicture(file);
        var shown = Fluxion.Image.Image.Decode(File.ReadAllBytes(file));
        var top = shell.Ui.BoxOf("panel." + Main)!.Value;
        var button = Box(shell, main, "open");
        var (x, y) = ((int)top.X + 50, (int)(button.Y + button.Height));
        Check.Same((At(x, y + 10), At(x, y + 90)), ((255, 0, 0), (0, 255, 0)), "the picture");
        Check.True(At(x + 60, y + 10) is var beside && beside.Item1 < 60 && beside.Item2 < 60, "beside the picture");

        // Given another texture it is that which an own drawing shows a part of, and the older one may go.
        for (var pixel = 0; pixel < Size * Size; pixel++) (pixels[pixel * 4], pixels[pixel * 4 + 1], pixels[pixel * 4 + 2], pixels[pixel * 4 + 3]) = (0, 0, 255, 255);
        var next = shell.Graphics.Device.CreateTexture(new TextureDesc { Width = Size, Height = Size, Format = Format.Rgba8Unorm, Usage = Usage.Sampled }, pixels, "a test's next picture");
        main.Also = ui => { using (ui.Own("part", new Half(main.Picture), PartSize, PartSize)) { } };
        Frames(shell);
        shell.Pictures.Replace(main.Picture, next, Size, Size);
        shell.Graphics.Device.Destroy(texture);
        Frames(shell);
        shell.SavePicture(file);
        shown = Fluxion.Image.Image.Decode(File.ReadAllBytes(file));
        var part = Box(shell, main, "part");
        Check.Same(At((int)(part.X + part.Width / 2), (int)(part.Y + part.Height / 2)), (0, 0, 255), "a part of the next picture");
        main.Also = null;

        shell.Pictures.Remove(main.Picture);
        shell.Pictures.Remove(main.Picture);
        var (one, two) = (shell.Pictures.Add(pixels, Size, Size), shell.Pictures.Add(pixels, Size, Size));
        Check.True(one.Number != two.Number, "two pictures have two numbers");
        main.Picture = default;
        shell.Graphics.Device.Destroy(next);
        Frames(shell);

        (int, int, int) At(int column, int row)
        {
            var first = (row * shown.Width + column) * 4;
            return (shown.Pixels[first], shown.Pixels[first + 1], shown.Pixels[first + 2]);
        }
    }

    private static void Lists(Shell shell, Maothers main)
    {
        // One frame after the window has another size, the tiles are as many as fit there.
        var before = main.TilesDrawn;
        shell.Resize(1900, 1000);
        shell.Frame();
        var after = main.TilesDrawn;
        shell.Redraw();
        shell.Frame();
        Check.True(after > before && main.TilesDrawn == after, $"{before} tiles, then {after}, then {main.TilesDrawn}");
        shell.Resize(1000, 700);
        Frames(shell);
    }

    /// <summary>The window ends with its card, whoever meets it first, and what does not come of that is told as ever.</summary>
    private static void EndsWithItsCard(string folder)
    {
        using var shell = Opened(folder);
        shell.Post(static () => throw new InvalidOperationException("something else"));
        shell.Turn();
        Check.True(shell.CardStopped is null, "another fault does not end the window");
        var stopped = new InvalidOperationException("no picture", new RhiException(Result.DeviceLost, ""));
        shell.Post(() => throw stopped);
        shell.Turn();
        Check.True(shell.CardStopped == stopped, "a card that stopped does, also where that is only what a fault came of");
    }

    private static Shell Opened(string folder) => new(new ShellOptions { Title = "Test", Offscreen = true, Software = true, Width = 1000, Height = 700, UserFolder = folder });

    private static DockLayout With(string first, string beside)
    {
        var layout = new DockLayout();
        layout.Open(first);
        layout.Open(beside, DockHome.Right);
        return layout;
    }


    private static Fluxion.RendererCore.UI.Box Box(Shell shell, Panel panel, string id)
    {
        using var scope = shell.Ui.Scope(panel.Tab.Key);
        return shell.Ui.BoxOf(id) ?? throw new Exception("there is no " + id);
    }

    private static Vector2 Middle(Shell shell, Panel panel, string id) => Box(shell, panel, id) is var box ? new Vector2(box.X + box.Width / 2, box.Y + box.Height / 2) : default;

    private static void Click(Shell shell, Panel panel, string id)
    {
        var at = Middle(shell, panel, id);
        shell.PointerMoved(at.X, at.Y);
        Press(shell);
        shell.Frame();
    }

    private static void Press(Shell shell)
    {
        shell.PointerButton(MouseButton.Left, true);
        shell.PointerButton(MouseButton.Left, false);
        shell.Frame();
    }

    private static void Type(Shell shell, string words)
    {
        foreach (var letter in words) shell.Typed(letter.ToString());
        shell.Frame();
    }

    /// <summary>How many pixels of a tab are bright, as its letters and its dot are.</summary>
    private static int LightIn(Shell shell, DockTab tab)
    {
        const float Bright = 0.6f;
        shell.Redraw();
        Frames(shell);
        var (box, picture, count) = (shell.Ui.BoxOf("tab." + tab.Key)!.Value, Picture.Of(shell, "tab-behind"), 0);
        for (var y = (int)box.Y; y < box.Y + box.Height; y++)
            for (var x = (int)box.X; x < box.X + box.Width; x++)
                if (picture[x, y].X > Bright) count++;
        return count;
    }

    private static void Frames(Shell shell)
    {
        shell.Frame();
        shell.Frame();
    }
}
