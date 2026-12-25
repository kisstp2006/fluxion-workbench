// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Workbench.Docking;
using Fluxion.Workbench.Interface;
using Fluxion.Workbench.Timing;

namespace Fluxion.Workbench.Tests;

/// <summary>Who takes the time of a frame, and when there is no frame, or not a whole one.</summary>
static class TimeTests
{
    private const string Still = "test.still", Follows = "test.follows";
    private const double Nearly = 1e-6;

    private sealed class StillPanel : Panel
    {
        public int Drawn, Pictures, Works;
        public bool AsksForPicture;

        public override void Draw(PanelUi ui)
        {
            Drawn++;
            if (Works > 0) Work(ui);
            using (ui.Scope("inner")) ui.Button("press", "Press");
            if (AsksForPicture) WakePicture(0);
        }

        /// <summary>Something long that is named, done for two in one frame.</summary>
        private void Work(PanelUi ui)
        {
            using (Shell.Times.Of("test.inner")) Thread.Sleep(Works);
            Works = 0;
            ui.Again();
        }

        public override void DrawPicture()
        {
            Pictures++;
            if (Pictures < 3) WakePicture(0);
        }
    }

    private sealed class FollowingPanel : Panel
    {
        public int Drawn;
        public override void Draw(PanelUi ui)
        {
            Drawn++;
            ui.Text($"{ui.Pointer.X}");
        }
    }

    public static void Run() => Check.InFolder(folder =>
    {
        using var shell = new Shell(new ShellOptions { Title = "Test", Offscreen = true, Software = true, Width = 1000, Height = 700, UserFolder = folder });
        var (still, follows) = (new StillPanel(), new FollowingPanel());
        shell.AddPanel(Still, "Cube", () => still);
        shell.AddPanel(Follows, "Globe", () => follows);
        var layout = new DockLayout();
        layout.Open(Still);
        layout.Open(Follows);
        layout.Activate(layout.Find(Still)!);
        shell.UseLayout(layout);
        shell.Frame();
        Rest();

        // What was in the frame adds up to it, and each part has only its own.
        Check.True(shell.Times.Start.Parts.Any(part => part.Id == WindowTimes.Device) && shell.Times.Start.Seconds > 0);
        still.Works = 30;
        shell.Times.Forget();
        shell.Redraw();
        shell.Frame();
        var frame = shell.Times.Last()!;
        Check.True(Math.Abs(frame.Parts.Sum(part => part.Seconds) - frame.Seconds) < Nearly);
        Check.True(frame.Parts[0] is { Kind: TimedKind.Inner, Id: "test.inner", Times: 1, Seconds: > 0.02 }, "the longest is first");
        Check.True(PartOf(frame, TimedKind.Panel, Still) is { Seconds: < 0.02, Times: >= 2, AskedAgain: 1 }, "what is within a panel is not its own");
        Check.True(frame.Passes >= 2 && shell.Times.Longest.Seconds == frame.Seconds && shell.Times.Summed == 1);
        Check.True(WindowTimes.Written(frame).Contains("test.inner"));

        // Work handed to the window's thread has the name of the method, also where it goes on after it waited.
        shell.Post(PostedWork);
        shell.Turn();
        Check.True(PartOf(shell.Times.Last()!, TimedKind.Posted, "TimeTests.PostedWork") is { Seconds: > 0.002 });
        WithinAnother(shell);
        shell.Turn();
        Check.True(PartOf(shell.Times.Last()!, TimedKind.Posted, "TimeTests.Inner") is not null);
        var waits = WaitedWork();
        Check.True(SpinWait.SpinUntil(() => { shell.Turn(); return waits.IsCompleted; }, 1000));
        Check.True(Enumerable.Range(0, 5).Any(before => shell.Times.Last(before) is { } last && PartOf(last, TimedKind.Posted, "TimeTests.WaitedWork") is not null));

        // The pointer moves within the same thing, and the window rests; it is drawn where the pointer comes to a button.
        Rest();
        var drawn = still.Drawn;
        shell.PointerMoved(500, 400);
        Rest();
        drawn = still.Drawn;
        for (var step = 0; step < 10; step++) shell.PointerMoved(510 + step, 420);
        Check.True(!shell.WantsFrame && still.Drawn == drawn, "nothing changed under the pointer");
        using (shell.Ui.Scope(still.Tab.Key))
        using (shell.Ui.Scope("inner"))
        {
            var button = shell.Ui.BoxOf("press")!.Value;
            shell.PointerMoved(button.X + 4, button.Y + 4);
        }
        Check.True(shell.WantsFrame, "a button lights up");
        Rest();
        shell.PointerMoved(500, 400);
        Check.True(shell.WantsFrame, "and goes out");
        shell.Layout.Activate(layout.Find(Follows)!);
        Rest();
        shell.PointerMoved(501, 400);
        Check.True(shell.WantsFrame, "what is drawn where the pointer is follows it");
        shell.Layout.Activate(layout.Find(Still)!);
        Rest();

        // A picture that goes on by itself has nothing else drawn.
        still.AsksForPicture = true;
        shell.Redraw();
        shell.Frame();
        still.AsksForPicture = false;
        drawn = still.Drawn;
        var frames = shell.FramesDrawn;
        Rest();
        Check.True(still.Pictures == 3 && still.Drawn == drawn && shell.FramesDrawn == frames + 3);
        Check.Same(shell.Times.Last()!.Passes, 0);

        // All that is found in a frame has the time of one frame.
        using (var first = shell.Ui.Spare())
        {
            Check.True(first.IsLeft);
            Thread.Sleep(10);
            Check.True(!first.IsLeft);
        }
        using (var second = shell.Ui.Spare()) Check.True(!second.IsLeft, "what one used up the next one has not");
        shell.Frame();
        using (var next = shell.Ui.Spare()) Check.True(next.IsLeft);

        void Rest()
        {
            for (var turn = 0; turn < 50 && shell.WantsFrame; turn++) shell.Turn();
        }
    });

    private static TimedPart? PartOf(FrameTime frame, TimedKind kind, string id) => frame.Parts.Where(part => part.Kind == kind && part.Id == id).Select(part => (TimedPart?)part).FirstOrDefault();

    private static void PostedWork() => Thread.Sleep(4);

    private static void WithinAnother(Shell shell)
    {
        void Inner() => Thread.Sleep(3);
        shell.Post(Inner);
    }

    private static async Task WaitedWork()
    {
        await Task.Delay(1);
        Thread.Sleep(3);
    }
}
