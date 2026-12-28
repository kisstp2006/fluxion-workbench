// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Core.Graphics;
using Fluxion.RendererCore.UI;
using Fluxion.Workbench.Curves;
using Fluxion.Workbench.Docking;
using Fluxion.Workbench.Interface;
using Fluxion.Workbench.Look;
using Fluxion.Workbench.Settings;

namespace Fluxion.Workbench.Tests;

/// <summary>Rows of keys under a ruler, as a panel with a line of time has them: how the marks look, and that thousands of them cost next to nothing.</summary>
static class KeyLaneTests
{
    private const string Id = "test.lanes";
    private const float LaneHeight = 28;

    private readonly record struct Key(float Time, bool IsPicked = false, bool Waits = false);
    private readonly record struct Block(float From, float To, string Kind, string Name, bool IsNext = false);
    private sealed record Lane(Key[] Keys, Block[] Blocks);

    /// <summary>A panel that is only rows of keys.</summary>
    private sealed class TrialLanes : Panel, IOwnDrawing
    {
        private const string Part = "lanes";
        private readonly TimeRuler _ruler = new(AxisSight.OfTime()) { Rate = 30 };
        private TimeLook? _look;
        private bool _isOld = true;

        public KeyMarks Marks { get; } = new();
        public Lane[] Lanes { get; set; } = Few();
        public AxisSight Time => _ruler.Sight;
        public TimeLook Look => _look!;
        public double Down { get; set; }
        public Vector2 Corner { get; private set; }
        /// <summary>The time that is shown.</summary>
        public double Now { get; private set; } = 4.3;
        public int LaidOut { get; private set; }
        private int _framesLeft;
        /// <summary>Icons to look at, large.</summary>
        public string[] Icons { get; set; } = [];

        public static Lane[] Few() =>
        [
            new([new(0.5f), new(1.5f, IsPicked: true), new(4), new(4.2f)], []),
            new([new(0, Waits: true), new(2, Waits: true), new(3, IsPicked: true, Waits: true)], []),
            new([], [new(0.5f, 3, "clip", "Walk"), new(3, 5.5f, "clip", "Run", IsNext: true), new(6, 9, "sprite", "Blink")]),
            new([], [new(1, 6, "sound", "Steps"), new(7, 8, "timeline", "Door")]),
            new([], [new(0, 2, "switch", ""), new(4, 7, "switch", ""), new(8, 10, "event", ""), new(10, 12, "a.kind.of.a.plugin", "Else")]),
            new([.. Enumerable.Range(0, 60).Select(static key => new Key(key / 30f + 1))], []),
        ];

        public static Lane[] Many(int lanes, int keys) =>
            [.. Enumerable.Range(0, lanes).Select(lane => new Lane([.. Enumerable.Range(0, keys / lanes).Select(key => new Key(key * 0.37f + lane % 7 * 0.1f, key % 11 == 0, lane % 5 == 0))], []))];

        public Vector2 InWindow(double seconds, int lane) => Corner + new Vector2(Time.PlaceOf(seconds), TimeRuler.Height + (lane + 0.5f) * LaneHeight - (float)Down);

        public void Changed() => _isOld = true;

        /// <summary>Lets the time run for so many frames.</summary>
        public void Play(int frames)
        {
            _framesLeft = frames;
            WakePicture(0);
        }

        public override void DrawPicture()
        {
            Now += 1 / 60d;
            DrawOwnAgain();
            if (--_framesLeft > 0) WakePicture(0);
        }

        public override void Draw(PanelUi ui)
        {
            LaidOut++;
            if (_look?.Shades != ui.Shades) (_look, _isOld) = (new(ui.Shades), true);
            using (ui.Own(Part, this))
                if (ui.BoxOf(Part) is { } box) Corner = new(box.X, box.Y);
        }

        void IOwnDrawing.Draw(OwnPass pass)
        {
            var (look, all) = (_look!, new Box { Width = pass.Size.X, Height = pass.Size.Y });
            pass.Fill(all, look.Ground);
            _ruler.DrawLines(pass, all, look);
            var first = Math.Max(0, (int)(Down / LaneHeight));
            var last = Math.Min(Lanes.Length, (int)((Down + pass.Size.Y) / LaneHeight) + 1);
            for (var lane = first; lane < last; lane++)
            {
                var top = TimeRuler.Height + lane * LaneHeight - (float)Down;
                pass.Fill(new Box { Y = top + LaneHeight - 1, Width = all.Width, Height = 1 }, look.Line);
                foreach (var block in Lanes[lane].Blocks) DrawBlock(pass, look, block, top);
            }
            if (_isOld) Tell(look);
            Marks.See(Time, Down - TimeRuler.Height);
            pass.Shade(Marks);
            for (var icon = 0; icon < Icons.Length; icon++) pass.Icon(Icons[icon], new(700 + icon * 120, 300), look.Usual, 96);
            _ruler.Draw(pass, all with { Height = TimeRuler.Height }, look);
            _ruler.DrawNow(pass, all, Now, look);
        }

        private void DrawBlock(OwnPass pass, TimeLook look, Block block, float top)
        {
            const float Inset = 3, Round = 4, WordsInset = 8, WordsSize = 11;
            var (from, to) = (Time.PlaceOf(block.From), Time.PlaceOf(block.To));
            pass.Fill(new Box { X = from, Y = top + Inset, Width = to - from, Height = LaneHeight - 2 * Inset }, look.OfKind(block.Kind, block.IsNext), Round);
            pass.Say(block.Name, from + WordsInset, top + LaneHeight / 2, look.OnBlock, WordsSize);
        }

        private void Tell(TimeLook look)
        {
            _isOld = false;
            Marks.Clear();
            for (var lane = 0; lane < Lanes.Length; lane++)
            {
                var (keys, middle) = (Lanes[lane].Keys, (lane + 0.5f) * LaneHeight);
                if (keys.Length > 1) Marks.Join(keys[0].Time, keys[^1].Time, middle, look.Joins);
                foreach (var key in keys) Marks.Add(key.Time, middle, key.IsPicked ? look.Picked : look.Usual, key.Waits ? KeyShape.Step : KeyShape.Usual);
            }
        }
    }

    public static void Run()
    {
        foreach (var (scale, theme) in ((float, string)[])[(1, "dark"), (1.5f, "dark"), (2, "dark"), (1, "light"), (1.5f, "light"), (2, "light"), (1, "high-contrast"), (1, "colour-safe")])
            On(scale, "fluxion." + theme, (trial, shell) => IsDrawn(trial, shell, $"{scale}-{theme}", scale));
        On(1, "fluxion.dark", IsQuickWithMany);
    }

    private static void IsDrawn(TrialLanes trial, Shell shell, string name, float scale)
    {
        trial.Icons = [Icons.Magnet, Icons.Curve];
        Frames(shell);
        var (picture, look) = (Picture.Of(shell, "lanes-" + name), trial.Look);
        Check.True(IsOf(At(0.5, 0), look.Usual) && IsOf(At(1.5, 0), look.Picked) && IsOf(At(2, 1), look.Usual) && IsOf(At(3, 1), look.Picked), "marks have their colours in " + name);
        Check.True(IsOf(At(1, 0), look.Joins) && IsOf(At(1, 1), look.Joins), "what joins them is seen in " + name);
        // Near the corner of its square one that waits is full, and any other is not.
        const float Corner = 3.6f;
        Check.True(IsOf(At(2, 1, new(Corner, Corner)), look.Usual) && !IsOf(At(0.5, 0, new(Corner, Corner)), look.Usual), "two shapes in " + name);
        // A mark is as far to the left as to the right, and stands on whole pixels.
        var middle = trial.InWindow(1.5, 0) * scale;
        int Reach(int way) => Enumerable.Range(1, 20).First(step => !IsOf(picture[(int)MathF.Floor(middle.X) + way * step, (int)MathF.Round(middle.Y)], look.Picked, 0.5f));
        Check.True(Math.Abs(Reach(1) - Reach(-1)) <= 1 && Reach(1) >= TimeLook.Key * scale / 2 - 2, $"{Reach(-1)} to the left and {Reach(1)} to the right in {name}");
        Check.True(IsOf(At(1.7, 2, new(0, 9)), look.OfKind("clip")) && IsOf(At(3.3, 2, new(0, 9)), look.OfKind("clip", isNext: true)) && IsOf(At(11, 4, new(0, 9)), look.OfKind("other")), "blocks have the colours of their kinds in " + name);

        Vector3 At(double seconds, int lane, Vector2 beside = default)
        {
            var at = (trial.InWindow(seconds, lane) + beside) * scale;
            return picture[(int)MathF.Floor(at.X), (int)MathF.Floor(at.Y)];
        }
    }

    private static bool IsOf(Vector3 seen, Color color, float apart = 0.06f) => Vector3.Distance(seen, new(color.R, color.G, color.B)) < apart;

    private static void IsQuickWithMany(TrialLanes trial, Shell shell)
    {
        const int Lanes = 200, Keys = 10_000, Rounds = 30;
        trial.Lanes = TrialLanes.Many(Lanes, Keys);
        trial.Changed();
        shell.Redraw();
        Frames(shell);
        Check.Same(trial.Marks.Count, Keys + Lanes);
        Picture.Of(shell, "lanes-many");
        double Middle(Action<int> act)
        {
            var times = new double[Rounds];
            for (var round = 0; round < Rounds; round++)
            {
                act(round);
                shell.Redraw();
                shell.Frame();
                times[round] = CurveTests.OwnTimeOf(shell);
            }
            Array.Sort(times);
            return times[Rounds / 2];
        }
        var still = Middle(static _ => { });
        var scrolled = Middle(_ =>
        {
            trial.Down += 40;
            trial.Time.Slide(12);
        });
        var zoomed = Middle(round => trial.Time.Zoom(round % 20 < 10 ? 0.4f : -0.4f, 500));
        var changed = Middle(_ => trial.Changed());
        // While the time runs, nothing about it is laid out.
        Frames(shell);
        var (laidOut, from, times) = (trial.LaidOut, trial.Now, new double[Rounds]);
        trial.Play(Rounds);
        for (var frame = 0; frame < Rounds; frame++)
        {
            shell.Turn();
            times[frame] = CurveTests.OwnTimeOf(shell);
        }
        Array.Sort(times);
        var played = times[Rounds / 2];
        Check.True(trial.LaidOut == laidOut && Math.Abs(trial.Now - from - Rounds / 60d) < 1e-6, $"laid out {trial.LaidOut - laidOut} times, and it is {trial.Now}");
        Picture.Of(shell, "lanes-many-zoomed");
        Console.WriteLine($"  {Keys} keys in {Lanes} rows, ms of the drawing: still {still:0.00}, scrolled {scrolled:0.00}, zoomed {zoomed:0.00}, all keys told anew {changed:0.00}, with the time running {played:0.00}");
        Check.True(still < 2 && scrolled < 2 && zoomed < 2 && changed < 2 && played < 2, $"still {still:0.00} ms, scrolled {scrolled:0.00} ms, zoomed {zoomed:0.00} ms, told anew {changed:0.00} ms, running {played:0.00} ms");
        Frames(shell);
        Check.True(!shell.Turn(), "nothing is drawn while nothing happens");
    }

    private static void Frames(Shell shell)
    {
        for (var frame = 0; frame < 4; frame++) shell.Frame();
    }

    private static void On(float scale, string theme, Action<TrialLanes, Shell> test) => Check.InFolder(folder =>
    {
        using var shell = new Shell(new ShellOptions { Title = "Test", Offscreen = true, Software = true, Width = (int)(1000 * scale), Height = (int)(560 * scale), Scale = scale, UserFolder = folder });
        shell.Settings.Set(shell.Settings.Of<string>(Looks.ThemeSetting), theme, SettingPlace.User);
        var trial = new TrialLanes();
        shell.AddPanel(Id, "Curve", () => trial);
        var layout = new DockLayout();
        layout.Open(Id);
        shell.UseLayout(layout);
        Frames(shell);
        test(trial, shell);
        trial.Marks.Dispose();
    });
}
