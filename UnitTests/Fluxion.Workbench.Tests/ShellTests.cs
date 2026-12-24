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

    private sealed class TestPanel : Panel
    {
        public string Words = "old";
        public double Number = 5;
        public bool On;
        public int Chosen, Clicks, Taken, Drawn;
        public bool Throws;
        public string Dropped = "", Files = "";

        public override void Draw(PanelUi ui)
        {
            Drawn++;
            if (Throws) throw new InvalidOperationException("broken on purpose");
            using (ui.Scroll("all"))
            {
                if (ui.Button("press", "Press")) Clicks++;
                using (ui.Row(width: 200)) ui.TextField("words", ref Words);
                using (ui.Row(width: 200)) ui.Number("number", ref Number);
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
        Check.True(QuickMatch.Score("cot", "Close other tabs") > QuickMatch.Score("cot", "Scooter") && QuickMatch.Score("xy", "Yx") == 0);

        using var shell = new Shell(new ShellOptions { Title = "Test", Offscreen = true, Software = true, Width = 1000, Height = 700, UserFolder = folder });
        var panel = new TestPanel();
        shell.AddPanel(First, "Cube", () => panel);
        shell.AddPanel(Second, "Globe", () => new TestPanel());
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
        Check.True(SpinWait.SpinUntil(() => { shell.Turn(); return shell.Running.All.Count == 0; }, 1000) && fails.Exception?.InnerException is IOException);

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
        Check.Same(shell.QuickFound.FirstOrDefault(), "Settings", "what was typed is what is found");
        Key(Fluxion.Platform.Key.Enter);
        Check.True(shell.Layout.Find(Pages.SettingsPanel.Id) is { IsActive: true });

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
