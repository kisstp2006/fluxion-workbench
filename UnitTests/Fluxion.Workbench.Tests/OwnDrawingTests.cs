// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.RendererCore.UI;
using Fluxion.Workbench.Docking;
using Fluxion.Workbench.Interface;

namespace Fluxion.Workbench.Tests;

/// <summary>What a panel draws by itself: shapes that are turned, and drawing again without laying the window out.</summary>
static class OwnDrawingTests
{
    private const string Id = "test.own";
    private const float Reach = 20, Step = 50;

    /// <summary>White shapes on black, each in the middle of a square.</summary>
    private sealed class Shapes : Panel, IOwnDrawing
    {
        public static readonly Action<OwnPass, Vector2>[] All =
        [
            static (pass, middle) => pass.Diamond(middle, 12, Color.White),
            static (pass, middle) => pass.Diamond(middle, 7, Color.White),
            static (pass, middle) => pass.Line(middle - new Vector2(15, 9), middle + new Vector2(15, 9), 2, Color.White),
            static (pass, middle) => pass.Line(middle - new Vector2(-4, 16), middle + new Vector2(-4, 16), 1, Color.White),
            static (pass, middle) => pass.Line(middle - new Vector2(15, 0.3f), middle + new Vector2(15, -0.3f), 1, Color.White),
            static (pass, middle) => pass.Line(middle, middle, 2, Color.White),
        ];

        public override void Draw(PanelUi ui) { using (ui.Own("own", this)) { } }

        void IOwnDrawing.Draw(OwnPass pass)
        {
            pass.Fill(new Box { Width = pass.Size.X, Height = pass.Size.Y }, Color.Black);
            for (var shape = 0; shape < All.Length; shape++) All[shape](pass, MiddleOf(shape));
        }

        public static Vector2 MiddleOf(int shape) => new(Step * (shape + 1), Step);
    }

    public static void Run() => Check.InFolder(folder =>
    {
        foreach (var scale in (float[])[1, 1.5f, 2])
        {
            using var shell = new Shell(new ShellOptions { Title = "Test", Offscreen = true, Software = true, Width = 500, Height = 300, Scale = scale, UserFolder = folder });
            var panel = new Shapes();
            shell.AddPanel(Id, "Eye", () => panel);
            var layout = new DockLayout();
            layout.Open(Id);
            shell.UseLayout(layout);
            for (var frame = 0; frame < 3; frame++) shell.Frame();
            AreSmooth(shell, panel, scale);
        }
        GoesOnAlone(folder);
        OneOfSeveralGoesOnAlone(folder);
        FailsAlone(folder);
    });

    private static void AreSmooth(Shell shell, Panel panel, float scale)
    {
        var picture = Picture.Of(shell, $"own-shapes-{scale}");
        var corner = PlaceOf(shell, panel);

        // How many pixels a shape covers, each by its share, is how large it is; at its edge it covers a part of them.
        Covers(0, 12 * 12 / 2, "a diamond of 12");
        Covers(1, 7 * 7 / 2f, "a diamond of 7");
        Covers(2, 2 * new Vector2(30, 18).Length(), "a slanted line");
        Covers(3, new Vector2(8, 32).Length(), "a thin steep one");
        Covers(4, 30 * MathF.Round(scale) / scale, "one that is nearly level, in whole pixels");
        Covers(5, 0, "one that goes nowhere");
        // A diamond is the same on all sides, and its corners are where they are to be.
        var (middleX, middleY, half) = ((int)MathF.Round((corner.X + Step) * scale), (int)MathF.Round((corner.Y + Step) * scale), (int)(6 * scale));
        for (var away = 0; away < half; away++)
            for (var down = 0; down < half; down++)
            {
                var here = picture[middleX + away, middleY + down].X;
                Check.True(MathF.Abs(here - picture[middleX - 1 - away, middleY + down].X) < 0.05f && MathF.Abs(here - picture[middleX + down, middleY - 1 - away].X) < 0.05f, $"the same on all sides at {away}, {down}");
                Check.True(away + down + 1 > half - 2 || here > 0.95f, $"full inside at {away}, {down}: {here}");
                Check.True(away + down + 1 < half + 2 || here < 0.05f, $"nothing outside at {away}, {down}: {here}");
            }

        void Covers(int shape, float wanted, string what)
        {
            var middle = (corner + Shapes.MiddleOf(shape)) * scale;
            var (covered, isPartly) = (0f, 0);
            for (var y = (int)(middle.Y - Reach * scale); y < middle.Y + Reach * scale; y++)
                for (var x = (int)(middle.X - Reach * scale); x < middle.X + Reach * scale; x++)
                {
                    var share = picture[x, y].X;
                    covered += share;
                    if (share is > 0.05f and < 0.95f) isPartly++;
                }
            covered /= scale * scale;
            Check.True(MathF.Abs(covered - wanted) <= MathF.Max(1.5f, wanted * 0.1f), $"{what} covers {covered:0.0} of {wanted:0.0} at a scale of {scale}");
            Check.True(wanted == 0 || shape == 4 || isPartly > 8, $"{what} has soft edges at a scale of {scale}: {isPartly}");
        }
    }

    /// <summary>A line that goes to the right while it plays, with the time beside it, over something that stands still.</summary>
    private sealed class Playing : Panel, IOwnDrawing
    {
        public int LaidOut, Drawn, Left;
        public bool Fails;
        public float Place = 10;

        public override void Draw(PanelUi ui)
        {
            LaidOut++;
            using (ui.Own("own", this)) { }
        }

        public override void DrawPicture()
        {
            Place += Step;
            DrawOwnAgain();
            if (--Left > 0) WakePicture(0);
        }

        public void Play(int frames)
        {
            Left = frames;
            WakePicture(0);
        }

        void IOwnDrawing.Draw(OwnPass pass)
        {
            Drawn++;
            if (Fails) throw new InvalidOperationException("it cannot be drawn");
            pass.Fill(new Box { Width = pass.Size.X, Height = pass.Size.Y }, Color.Black);
            pass.Fill(new Box { X = Place, Width = 4, Height = pass.Size.Y }, Color.White);
            pass.Say($"{Place:0.00}", Place + 10, 20, Color.White, 12);
        }
    }

    /// <summary>Another panel that stands still, with something that has a pass of its own.</summary>
    private sealed class Standing : Panel, IOwnDrawing, IOwnShading
    {
        public const string Id = "test.standing";
        public int Drawn, Shaded;
        public override void Draw(PanelUi ui) { using (ui.Own("own", this)) { } }

        void IOwnDrawing.Draw(OwnPass pass)
        {
            Drawn++;
            pass.Fill(new Box { Width = pass.Size.X, Height = pass.Size.Y }, Color.White);
            pass.Shade(this);
        }

        void IOwnShading.Draw(Core.Graphics.GraphicsDevice graphics, in OwnPlace place) => Shaded++;
    }

    private static Shell WithPlaying(string folder, out Playing panel) => WithPlaying(folder, out panel, out _);

    private static Shell WithPlaying(string folder, out Playing panel, out Standing standing)
    {
        var shell = new Shell(new ShellOptions { Title = "Test", Offscreen = true, Software = true, Width = 500, Height = 300, UserFolder = folder });
        var (made, still) = (panel = new Playing(), standing = new Standing());
        shell.AddPanel(Id, "Eye", () => made);
        shell.AddPanel(Standing.Id, "Eye", () => still);
        var layout = new DockLayout();
        layout.Open(Standing.Id, DockHome.Left);
        layout.Open(Id);
        shell.UseLayout(layout);
        shell.Frame();
        Rest(shell);
        return shell;
    }

    private static void Rest(Shell shell)
    {
        for (var turn = 0; turn < 50 && shell.WantsFrame; turn++) shell.Turn();
        Check.True(!shell.WantsFrame, "it comes to rest");
    }

    private static void GoesOnAlone(string folder)
    {
        using var shell = WithPlaying(folder, out var panel, out var standing);
        const int Frames = 4;
        var (laidOut, drawn, frames) = (panel.LaidOut, panel.Drawn, shell.FramesDrawn);
        (standing.Drawn, standing.Shaded) = (0, 0);
        panel.Play(Frames);
        Rest(shell);
        Check.Same((panel.LaidOut - laidOut, panel.Drawn - drawn, shell.FramesDrawn - frames), (0, Frames, (long)Frames), "laid out, drawn, and frames");
        Check.Same((standing.Drawn, standing.Shaded), (0, Frames), "what another panel drew stands there as it was");
        var last = shell.Times.Last()!;
        Check.Same(last.Passes, 0, "nothing was laid out");
        Check.True(last.Parts.Any(static part => part is { Kind: Timing.TimedKind.Own, Id: Id, Seconds: > 0, Times: 1 }), "what it draws has a time of its own");

        var (picture, place) = (Picture.Of(shell, "own-playing"), PlaceOf(shell, panel));
        Check.True(picture[(int)(place.X + panel.Place + 1), (int)place.Y + 60].X > 0.95f && picture[(int)place.X + 11, (int)place.Y + 60].X < 0.05f, "the line is where it went to, and nowhere else");
        var other = PlaceOf(shell, standing);
        Check.True(picture[(int)other.X + 20, (int)other.Y + 20].X > 0.95f, "and is seen");
        // The window about it is as it was, and is laid out again when something in it changes.
        shell.Redraw();
        shell.Turn();
        Check.True(panel.LaidOut > laidOut);
        Rest(shell);
        frames = shell.FramesDrawn;
        for (var turn = 0; turn < 10; turn++) shell.Turn();
        Check.Same(shell.FramesDrawn, frames, "nothing is drawn at rest");
    }

    /// <summary>A sheet that stands still, with something over it that is drawn as often as it is asked for.</summary>
    private sealed class Layered : Panel, IOwnDrawing
    {
        public readonly Lying Over = new();
        public int LaidOut, Drawn;
        public bool HasOver = true;

        public override void Draw(PanelUi ui)
        {
            LaidOut++;
            using (ui.Own("own", this))
                if (HasOver)
                    using (ui.Own("over", Over)) { }
        }

        void IOwnDrawing.Draw(OwnPass pass)
        {
            Drawn++;
            pass.Fill(new Box { Width = pass.Size.X, Height = pass.Size.Y }, Color.White);
        }

        public sealed class Lying : IOwnDrawing
        {
            public int Drawn;
            public Color Color = Color.Black;

            void IOwnDrawing.Draw(OwnPass pass)
            {
                Drawn++;
                pass.Fill(new Box { X = 20, Y = 20, Width = 20, Height = 20 }, Color);
            }
        }
    }

    private static void OneOfSeveralGoesOnAlone(string folder)
    {
        using var shell = new Shell(new ShellOptions { Title = "Test", Offscreen = true, Software = true, Width = 300, Height = 200, UserFolder = folder });
        var panel = new Layered();
        shell.AddPanel(Id, "Eye", () => panel);
        var layout = new DockLayout();
        layout.Open(Id);
        shell.UseLayout(layout);
        shell.Frame();
        Rest(shell);
        var (laidOut, drawn, over, frames) = (panel.LaidOut, panel.Drawn, panel.Over.Drawn, shell.FramesDrawn);
        panel.Over.Color = new Color(1, 0, 0, 1);
        shell.DrawAgain(panel.Over);
        shell.DrawAgain(panel.Over, 100);
        Rest(shell);
        Check.Same((panel.LaidOut - laidOut, panel.Drawn - drawn, panel.Over.Drawn - over, shell.FramesDrawn - frames), (0, 0, 1, 1L), "laid out, drawn, drawn over it, and frames");
        var (picture, place) = (Picture.Of(shell, "own-over"), PlaceOf(shell, panel));
        Check.True(picture[(int)place.X + 30, (int)place.Y + 30] is { X: > 0.95f, Y: < 0.05f } && picture[(int)place.X + 60, (int)place.Y + 30].Y > 0.95f, "it is another over the same");
        // Later is later, and what is not in sight is not drawn.
        shell.DrawAgain(panel.Over, 0.02);
        shell.Turn();
        Check.Same(panel.Over.Drawn - over, 1);
        Thread.Sleep(30);
        Rest(shell);
        Check.Same(panel.Over.Drawn - over, 2);
        panel.HasOver = false;
        shell.Redraw();
        Rest(shell);
        frames = shell.FramesDrawn;
        shell.DrawAgain(panel.Over);
        Check.True(shell.IsStill, "nothing is asked of the window");
        shell.Turn();
        Check.Same(shell.FramesDrawn, frames);
    }

    /// <summary>What cannot draw itself is told of in its place, and the window goes on.</summary>
    private static void FailsAlone(string folder)
    {
        using var shell = WithPlaying(folder, out var panel);
        panel.Fails = true;
        shell.Redraw();
        Rest(shell);
        var drawn = panel.Drawn;
        shell.Redraw();
        Rest(shell);
        Check.Same(panel.Drawn, drawn, "it is not asked again and again");
        using var scope = shell.Ui.Scope(panel.Tab.Key);
        Check.True(shell.Ui.BoxOf("own") is null && shell.Ui.BoxOf("again") is not null, "it can be tried again in its place");
    }

    public static Vector2 PlaceOf(Shell shell, Panel panel)
    {
        using var scope = shell.Ui.Scope(panel.Tab.Key);
        return shell.Ui.BoxOf("own") is { } box ? new(box.X, box.Y) : throw new Exception("nothing was drawn");
    }
}
