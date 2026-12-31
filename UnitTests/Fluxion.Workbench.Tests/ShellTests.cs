// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Platform;
using Fluxion.Workbench.Docking;
using Fluxion.Workbench.Interface;

namespace Fluxion.Workbench.Tests;

/// <summary>Drives a window that is not there with a pointer and keys that are made up.</summary>
static class ShellTests
{
    private const string First = "test.first", Second = "test.second";

    /// <summary>Draws a picture as large as it found its room to be.</summary>
    private sealed class PicturePanel : Panel
    {
        public const string Id = "test.picture";
        public Vector2 Seen;

        public override void Draw(PanelUi ui)
        {
            using var room = ui.DropArea("room");
            if (ui.BoxOf("room") is not { Width: > 1, Height: > 1 } box)
            {
                ui.Again();
                return;
            }
            if (Seen != new Vector2(box.Width, box.Height)) ui.Again();
            Seen = new(box.Width, box.Height);
            using (ui.Row(box.Height, width: box.Width)) { }
        }
    }

    private sealed class TestPanel : Panel
    {
        public string Words = "old";
        public double Number = 5;
        public bool On;
        public int Chosen, Clicks, Taken, Drawn;
        public bool Throws;
        /// <summary>How wide it found itself when it was drawn last.</summary>
        public double Limit;
        public bool IsLimitSaid;
        public float WidthSeen;
        public string Dropped = "", Files = "";

        public override void Draw(PanelUi ui)
        {
            Drawn++;
            WidthSeen = ui.BoxOf("all")?.Width ?? 0;
            if (Throws) throw new InvalidOperationException("broken on purpose");
            using (ui.Scroll("all"))
            {
                if (ui.Button("press", "Press")) Clicks++;
                using (ui.Row(width: 200)) ui.TextField("words", ref Words);
                using (ui.Row(width: 200)) ui.Number("number", ref Number);
                using (ui.Row(width: 200)) IsLimitSaid |= ui.Number("limit", ref Limit, new() { Unsaid = IsLimitSaid ? null : "none" });
                ui.Tick("on", ref On);
                using (ui.Row(width: 200)) ui.Choice("choice", ref Chosen, ["One", "Two", "Three"]);
                using (ui.TreeRow("thing", "Thing")) { }
                ui.Drags("thing", () => "thing", "Thing");
                using (ui.Row(width: 200)) ui.Link("link", null);
                if (ui.Drops<string>("link", out var dropped)) Dropped = dropped;
                if (ui.Drops<FilesDropped>("link", out var files)) Files = $"{files.Files.Count} {files.At == ui.Pointer}";
                foreach (var index in ui.Rows("many", 10_000))
                    using (ui.ListRow($"row{index}")) Taken = Math.Max(Taken, index);
            }
        }

        public Vector2 Middle(PanelUi ui, string id)
        {
            using var scope = ui.Scope(Tab.Key);
            if (id is "many") return default;
            var box = ui.BoxOf(id) ?? throw new Exception("there is no " + id);
            return new Vector2(box.X + box.Width / 2, box.Y + box.Height / 2);
        }
    }

    public static void Run() => Check.InFolder(folder =>
    {
        foreach (var (typed, number) in ((string, double?)[])[("9,5 m", 9.5), ("−90°", -90), ("2*(3+1)/4", 2), (" 1 - -2", 3), ("", null), ("1+", null), ("abc", null), ("1/0", null)]) Check.Same(TypedNumber.Read(typed), number, typed);
        // A number that has no room for all its digits is rounded, never cut in the middle of what it is.
        foreach (var (number, room, shown) in ((double, int, string)[])[(12.346, 6, "12.346"), (12.346, 5, "12.35"), (12.346, 3, "12"), (-57.2958, 5, "-57.3"), (123456.75, 3, "123457"), (0.126, 4, "0.13")])
            Check.Same(PanelUi.Rounded(Written(number), number, Written, words => words.Length <= room), shown);
        static string Written(double number) => number.ToString(System.Globalization.CultureInfo.InvariantCulture);
        Check.True(QuickMatch.Score("cot", "Close other tabs") > QuickMatch.Score("cot", "Scooter") && QuickMatch.Score("xy", "Yx") == 0);
        // Letters that are strewn about a name count only where nothing fits better; words may be typed in any order.
        Check.Same(string.Join("; ", QuickMatch.Best(["Show in Explorer", "Save as...", "The saved layout", "Sort by name"], "sa", static name => name)), "Save as...; The saved layout");
        Check.Same(string.Join("; ", QuickMatch.Best(["Show in Explorer", "Sort by name"], "sne", static name => name)), "Show in Explorer; Sort by name");
        Check.Same(string.Join("; ", QuickMatch.Best(["Close other tabs", "Scooter"], "cot", static name => name)), "Close other tabs");
        Check.Same(string.Join("; ", QuickMatch.Best(["Street Lamp", "Lamp"], "lamp street", static name => name)), "Street Lamp");
        // Capitals and accents make no difference, on either side.
        Check.Same(string.Join("; ", QuickMatch.Best(["Bejárat", "Ajtó", "Kis ajtó"], "ajto", static name => name)), "Ajtó; Kis ajtó");
        Check.Same(string.Join("; ", QuickMatch.Best(["Csoport", "Asztal"], "CSÓP", static name => name)), "Csoport");
        Check.Same(string.Join("; ", QuickMatch.Best(["Shadows", "Café door", "Drop here", "Door"], "do", static name => name)), "Door; Café door; Shadows");

        using var shell = new Shell(new ShellOptions { Title = "Test", Offscreen = true, Software = true, Width = 1000, Height = 700, UserFolder = folder });
        var panel = new TestPanel();
        shell.AddPanel(First, "Cube", () => panel);
        shell.AddPanel(Second, "Globe", () => new TestPanel());
        shell.AddPanel(PicturePanel.Id, "Image", () => new PicturePanel());
        var layout = new DockLayout();
        layout.Open(First);
        layout.Open(Second);
        layout.Activate(layout.Find(First)!);
        shell.UseLayout(layout);
        shell.Frame();
        shell.Frame();
        Check.True(panel.Drawn >= 2 && panel.Taken is > 5 and < 100);

        Click("press");
        Check.Same(panel.Clicks, 1);

        // A field takes all that stood in it as marked, and what is typed counts when something else is pressed.
        Click("words");
        Type("new");
        Check.Same(panel.Words, "old");
        Click("press");
        Check.Same(panel.Words, "new");
        Check.Same(panel.Clicks, 2);
        Click("words");
        Type("no");
        Key(Fluxion.Platform.Key.Escape);
        Check.Same(panel.Words, "new");

        // A number is dragged, or typed as a sum.
        Click("number");
        Type("2*3+1");
        Key(Fluxion.Platform.Key.Enter);
        Check.Same(panel.Number, 7);
        Drag(panel.Middle(shell.Ui, "number"), new(60, 0));
        Check.True(panel.Number > 7);
        // One that nobody has said begins empty; to go through it says nothing, and what stood there without being said can be said.
        Click("limit");
        Key(Fluxion.Platform.Key.Enter);
        Check.True(!panel.IsLimitSaid);
        Click("limit");
        Type("0");
        Key(Fluxion.Platform.Key.Enter);
        Check.True(panel is { IsLimitSaid: true, Limit: 0 });

        Click("on");
        Check.True(panel.On);
        Click("choice");
        Click("choice", new(0, 24 * 2));
        Check.Same(panel.Chosen, 1);

        Drag(panel.Middle(shell.Ui, "thing"), panel.Middle(shell.Ui, "link") - panel.Middle(shell.Ui, "thing"));
        Check.Same(panel.Dropped, "thing");

        // Files from outside go to what is under the pointer that takes them; else the program is told.
        FilesDropped? left = null;
        shell.Dropped += files => left = files;
        var link = panel.Middle(shell.Ui, "link");
        shell.PointerMoved(1, 1);
        shell.DropFiles(["one.png", "two.png"], link.X, link.Y);
        Check.True(panel.Files == "2 True" && left is null, panel.Files);
        shell.DropFiles(["one.png"], 500, 690);
        Check.True(panel.Files == "2 True" && left is { Files: ["one.png"], At: { X: 500, Y: 690 } });
        shell.Frame();
        shell.Frame();

        // Where nothing happens nothing is to be drawn.
        Check.True(!shell.WantsFrame);

        // What is carried over a tab for a moment brings its panel to the front.
        var (front, behind) = (shell.Layout.Tabs.First(each => each.IsActive), shell.Layout.Tabs.First(each => !each.IsActive));
        var over = shell.Ui.BoxOf("tab." + behind.Key)!.Value;
        var thing = panel.Middle(shell.Ui, "thing");
        shell.PointerMoved(thing.X, thing.Y);
        shell.PointerButton(MouseButton.Left, true);
        shell.Frame();
        shell.PointerMoved(over.X + over.Width / 2, over.Y + 10);
        shell.Frame();
        shell.Frame();
        Check.True(shell.Drag.Payload is not null && !behind.IsActive, "not at once");
        for (var until = shell.Ui.Now + 0.7; shell.Ui.Now < until; shell.Frame()) Thread.Sleep(20);
        Check.True(behind.IsActive, "after a moment");
        shell.Drag.Cancel();
        shell.PointerButton(MouseButton.Left, false);
        shell.Layout.Activate(front);
        shell.Frame();
        shell.Frame();

        // A tab dropped at the right side of a stack stands beside it.
        var tab = shell.Ui.BoxOf("tab." + Second)!.Value;
        Drag(new(tab.X + tab.Width / 2, tab.Y + 10), new Vector2(900 - tab.X, 300));
        Check.Same(shell.Layout.Stacks.Count(), 2);
        Check.True(shell.Layout.Root is DockSplit { IsRow: true });

        // The gap between them is dragged.
        var share = shell.Layout.Root is DockSplit split ? split.Children[0].Share : 0;
        var gap = shell.Ui.BoxOf("panel." + Second)!.Value;
        Drag(new(gap.X - 2, 300), new(-100, 0));
        Check.True(shell.Layout.Root is DockSplit now && now.Children[0].Share < share - 0.05);

        // A panel that throws shows that, and the rest goes on.
        panel.Throws = true;
        shell.Redraw();
        shell.Frame();
        Check.True(!panel.Throws || shell.Panels.Contains(panel));
        panel.Throws = false;

        // Work that goes on is listed until it ends, says how far it is, and is stopped.
        var began = new TaskCompletionSource();
        var works = shell.Editor.Run("Works", async (progress, stop) =>
        {
            progress.Report(new(0.5f, "half"));
            began.SetResult();
            await Task.Delay(Timeout.Infinite, stop);
        });
        Check.True(began.Task.Wait(1000) && shell.Running.All is [{ Title: "Works", Progress: { Part: 0.5f, What: "half" }, IsStopping: false }]);
        shell.Running.All[0].Stop();
        Check.True(SpinWait.SpinUntil(() => { shell.Turn(); return shell.Running.All.Count == 0; }, 1000) && works.IsCanceled);
        var fails = shell.Editor.Run("Fails", (_, _) => throw new IOException("on purpose"));
        Check.True(SpinWait.SpinUntil(() => { shell.Turn(); return shell.Running.All.Count == 0; }, 1000) && fails.Exception?.InnerException is IOException && !shell.Plugins.Problems.Any(), "what the disk refuses is no fault of the plugin");

        // Only what can be stopped has a mark that stops it.
        foreach (var canStop in (ReadOnlySpan<bool>)[true, false])
        {
            var ends = new TaskCompletionSource();
            _ = shell.Editor.Run("Goes on", (_, _) => ends.Task, canStop);
            for (var until = shell.Now + 0.4; shell.Now < until; shell.Turn()) Thread.Sleep(20);
            shell.Frame();
            Check.Same(shell.Ui.BoxOf("running.stop.0") is not null, canStop, "the mark that stops it");
            ends.SetResult();
            Check.True(SpinWait.SpinUntil(() => { shell.Turn(); return shell.Running.All.Count == 0; }, 1000));
        }

        // What is opened a little each frame has more of it while nobody does anything.
        shell.Answer(new() { Kind = EventKind.Cursor });
        var whileUsed = shell.TurnOfOpening;
        for (var until = shell.Now + 0.6; shell.Now < until;) Thread.Sleep(20);
        Check.True(shell.TurnOfOpening > whileUsed, "a longer turn at rest");

        // A question waits for its answer; Escape is none.
        var answer = shell.Ask(new("Sure?", null, "No", "Yes"));
        shell.Frame();
        Key(Fluxion.Platform.Key.Enter);
        Check.True(answer.Wait(1000) && answer.Result == 1);
        answer = shell.Ask(new("Sure?", null, "No", "Yes"));
        shell.Frame();
        Key(Fluxion.Platform.Key.Escape);
        Check.True(answer.Wait(1000) && answer.Result == Shell.NoAnswer);

        // The list that finds: the settings are opened by their name.
        shell.KeyTurned(Fluxion.Platform.Key.P, KeyAction.Press, Mods.Control);
        shell.KeyTurned(Fluxion.Platform.Key.P, KeyAction.Release, Mods.Control);
        shell.Frame();
        shell.Frame();
        Type("setti");
        // It looks for a short time in each frame, in which a busy computer may not have come to anything yet.
        for (var turn = 0; turn < 100 && !shell.QuickFound.Any(); turn++) shell.Frame();
        Check.Same(shell.QuickFound.FirstOrDefault(), "Settings", "what was typed is what is found");
        Key(Fluxion.Platform.Key.Enter);
        Check.True(shell.Layout.Find(Pages.SettingsPanel.Id) is { IsActive: true });

        MenusByKeys();
        WholeWindow();
        FindsAmongMany();
        SaysWhatItIs();
        CopiesFiles();
        PutsASettingBack();

        // The right button on a setting gives it back what it was before it was chosen.
        void PutsASettingBack()
        {
            const string Corner = "fluxion.look.corner";
            var setting = (Settings.Setting<int>)shell.Settings.Find(Corner)!;
            var before = setting.Value;
            // So wide that what was changed stands beside the page, with what it was.
            shell.Resize(1600, 700);
            setting.Set(before + 2);
            shell.ShowSettings(setting.Page);
            shell.Frame();
            shell.Frame();
            var page = shell.PanelAtFront!;
            Check.Same(page.Hints.Count, 2);
            using var scope = shell.Ui.Scope(page.Tab.Key);
            var box = shell.Ui.BoxOf(Corner)!.Value;
            shell.PointerMoved(box.X + 4, box.Y + box.Height / 2);
            shell.PointerButton(MouseButton.Right, true);
            shell.PointerButton(MouseButton.Right, false);
            shell.Frame();
            Check.True(shell.Ui.IsMenuOpen);
            Type("r");
            Check.Same(setting.Value, before);
            shell.CloseTab(page.Tab);
            shell.Resize(1000, 700);
            shell.Frame();
        }

        // Many thousands of names are gone through bit by bit, and what Enter takes is the best of all of them.
        void FindsAmongMany()
        {
            const int Many = 200_000;
            var taken = "";
            IEnumerable<QuickItem> Things()
            {
                for (var index = 0; index < Many; index++) yield return new("Thing " + index, () => taken = "thing");
                yield return new("Lamp post", () => taken = "lamp");
            }
            shell.QuickSources.Add(Things);
            shell.OpenQuickList("lamp");
            shell.Frame();
            Check.True(shell.WantsFrame && !shell.QuickFound.Contains("Lamp post"), "a frame looks only at some of them");
            Key(Fluxion.Platform.Key.Enter);
            Check.Same(taken, "lamp");
            shell.QuickSources.Remove(Things);
            shell.OpenQuickList("corner rad");
            shell.Frame();
            Check.Same(shell.QuickFound.FirstOrDefault(), "Corner radius", "settings are found by their names");
            Key(Fluxion.Platform.Key.Enter);
            Check.True(shell.PanelAtFront is Pages.SettingsPanel { Sought: "fluxion.look.corner" });
            shell.CloseTab(shell.PanelAtFront!.Tab);
            shell.Frame();
        }

        // Numbers and words are written as the language of the window has them.
        Check.Same(shell.Counted(1234567), "1\u00A0234\u00A0567");
        Check.Same((shell.Counted(12), shell.Written(6.94, 1), shell.Written(0.25), shell.Written(-0.04, 1), shell.Written(-0.0)), ("12", "6.9", "0.25", "0.0", "0"));

        Check.Same(shell.Keys.Map.Shown("fluxion.shell.what-is-this"), "Ctrl+Alt+click", "the mouse is spoken of in words");

        // A click with the keys held does nothing but say what is there.
        void SaysWhatItIs()
        {
            shell.Open(First);
            shell.Frame();
            shell.Frame();
            var (at, before) = (panel.Middle(shell.Ui, "press"), panel.Clicks);
            shell.PointerMoved(at.X, at.Y);
            shell.PointerButton(MouseButton.Left, true, Mods.Control | Mods.Alt);
            shell.PointerButton(MouseButton.Left, false, Mods.Control | Mods.Alt);
            shell.Frame();
            Check.True(shell.Ui.IsMenuOpen && panel.Clicks == before);
            Type("c");
            Check.Same(shell.Clipboard, First);
        }

        // Files are copied as others copy them, and their paths are text for what takes no files. The system reads what it is handed.
        void CopiesFiles()
        {
            string[] paths = [@"C:\Pictures\tree.png", @"C:\Képek\nagy fa"];
            shell.ClipboardFiles = paths;
            Check.True(shell.HasClipboardFiles && shell.ClipboardFiles.SequenceEqual(paths) && shell.Clipboard == string.Join('\n', paths));
            shell.Clipboard = "words";
            Check.True(!shell.HasClipboardFiles && shell.ClipboardFiles.Count == 0);
            var handed = FilesOnClipboard.MemoryOf(paths);
            try { Check.Same(string.Join('|', FilesOnClipboard.PathsIn(handed)), string.Join('|', paths)); }
            finally { FilesOnClipboard.Free(handed); }
        }

        // A menu is gone through with the keys, which are for it alone while it is open.
        void MenusByKeys()
        {
            var did = "";
            IReadOnlyList<MenuItem> entries =
            [
                new("Apple", () => did += "a"), new("Off", null) { Enabled = false }, new("Bread", () => did += "b"),
                new("More", null) { Entries = [new("Inner", () => did += "i"), new("Other", () => did += "o")] }, new("Beer", () => did += "e"),
            ];
            shell.PointerMoved(2, 600);
            Open();
            Key(Fluxion.Platform.Key.Down);
            Key(Fluxion.Platform.Key.Down);
            Key(Fluxion.Platform.Key.Enter);
            Check.True(did == "b" && !shell.Ui.IsMenuOpen, "what cannot be done is stepped over");
            Open();
            Key(Fluxion.Platform.Key.Up);
            Key(Fluxion.Platform.Key.Up);
            Key(Fluxion.Platform.Key.Right);
            Key(Fluxion.Platform.Key.Down);
            Key(Fluxion.Platform.Key.Enter);
            Check.Same(did, "bo", "a menu in a menu");
            Open();
            Type("i");
            Check.True(did == "bo" && shell.Ui.IsMenuOpen, "no entry begins so");
            Type("b");
            Type("b");
            Key(Fluxion.Platform.Key.Enter);
            Check.Same(did, "boe", "several begin so, and are gone through");
            Open();
            Type("a");
            Check.True(did == "boea" && !shell.Ui.IsMenuOpen, "the only one that begins so is done");
            Open();
            Key(Fluxion.Platform.Key.Escape);
            Check.True(did == "boea" && !shell.Ui.IsMenuOpen);

            void Open()
            {
                shell.Ui.ShowMenu(entries);
                shell.Frame();
            }
        }

        // F11 gives one stack the window, and what is opened elsewhere is seen again; a page takes the window while it is in front.
        void WholeWindow()
        {
            shell.CloseTab(shell.Layout.Find(Pages.SettingsPanel.Id)!);
            var layout = new DockLayout();
            layout.Open(First, DockHome.Left);
            layout.Open(Second, DockHome.Middle);
            shell.UseLayout(layout);
            shell.Open(First);
            shell.Frame();
            var narrow = shell.Ui.BoxOf("panel." + First)!.Value.Width;
            Key(Fluxion.Platform.Key.F11);
            Check.True(((TestPanel)shell.PanelAtFront!).WidthSeen > narrow * 1.5f, "a panel of another size knows that before it is shown");
            shell.Frame();
            Check.True(shell.Ui.BoxOf("panel." + First)!.Value.Width > narrow * 1.5f && shell.Ui.BoxOf("panel." + Second) is null, "one panel has the window");
            shell.Open(Second);
            shell.Frame();
            shell.Frame();
            Check.True(shell.Ui.BoxOf("panel." + First) is { } back && back.Width == narrow && shell.Ui.BoxOf("panel." + Second) is not null, "all are seen again");
            shell.ShowSettings("");
            shell.Frame();
            shell.Frame();
            Check.True(shell.Ui.BoxOf("panel." + First) is null && shell.Ui.BoxOf("panel." + Pages.SettingsPanel.Id)!.Value.Width > 900, "the settings are as wide as the window");
            shell.Open(First);
            shell.Frame();
            shell.Frame();
            Check.True(shell.Ui.BoxOf("panel." + First) is not null, "a panel elsewhere is gone to");

            // The only page of its stack stays when another panel is opened, and stands beside it; F11 gives it the window again, and takes it.
            shell.CloseTab(shell.Layout.Find(Second)!);
            shell.ShowSettings("");
            shell.Open(First);
            shell.Frame();
            shell.Frame();
            Check.True(shell.Ui.BoxOf("panel." + First) is not null && shell.Ui.BoxOf("panel." + Pages.SettingsPanel.Id) is not null, "a page that is alone stands beside the others");
            shell.Open(Pages.SettingsPanel.Id);
            shell.Frame();
            shell.Frame();
            Check.True(shell.Ui.BoxOf("panel." + First) is null, "opened again it has the window");
            Key(Fluxion.Platform.Key.F11);
            shell.Frame();
            Check.True(shell.Ui.BoxOf("panel." + First) is not null, "and gives it back");
            Key(Fluxion.Platform.Key.F11);
            shell.Frame();
            shell.Frame();
            Check.True(shell.Ui.BoxOf("panel." + First) is null, "and takes it again");

            // What is drawn as large as it finds its room is smaller again when the room is.
            var picture = (PicturePanel)shell.Open(PicturePanel.Id)!;
            for (var frame = 0; frame < 3; frame++) shell.Frame();
            var small = picture.Seen;
            Key(Fluxion.Platform.Key.F11);
            for (var frame = 0; frame < 3; frame++) shell.Frame();
            Check.True(picture.Seen.X > small.X * 1.2f, "a picture is larger in the whole window");
            Key(Fluxion.Platform.Key.F11);
            for (var frame = 0; frame < 3; frame++) shell.Frame();
            Check.Same(picture.Seen, small, "and as small as it was without it");
            shell.CloseTab(shell.Layout.Find(PicturePanel.Id)!);
            shell.CloseTab(shell.Layout.Find(Pages.SettingsPanel.Id)!);
        }

        void Click(string id, Vector2 beside = default)
        {
            var at = panel.Middle(shell.Ui, id) + beside;
            shell.PointerMoved(at.X, at.Y);
            shell.PointerButton(MouseButton.Left, true);
            shell.PointerButton(MouseButton.Left, false);
            shell.Frame();
        }
        void Drag(Vector2 from, Vector2 by)
        {
            shell.PointerMoved(from.X, from.Y);
            shell.PointerButton(MouseButton.Left, true);
            shell.Frame();
            for (var step = 1; step <= 4; step++)
            {
                shell.PointerMoved(from.X + by.X * step / 4, from.Y + by.Y * step / 4);
                shell.Frame();
            }
            shell.PointerButton(MouseButton.Left, false);
            shell.Frame();
        }
        void Type(string words)
        {
            foreach (var letter in words) shell.Typed(letter.ToString());
            shell.Frame();
        }
        void Key(Key key)
        {
            shell.KeyTurned(key, KeyAction.Press);
            shell.KeyTurned(key, KeyAction.Release);
            shell.Frame();
        }
    });
}
