// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics;
using System.Numerics;
using Fluxion.Platform;
using Fluxion.RendererCore.UI;
using Fluxion.Workbench.Curves;
using Fluxion.Workbench.Docking;
using Fluxion.Workbench.Interface;
using Fluxion.Workbench.Look;
using Fluxion.Workbench.Settings;
using Fluxion.Workbench.Timing;

namespace Fluxion.Workbench.Tests;

/// <summary>Curves in a window: how they look, and what a hand does to them.</summary>
static class CurveTests
{
    private const string Id = "test.curves";

    /// <summary>A panel with curves of its own, which notes what it is asked.</summary>
    private sealed class TrialCurves : Panel, ICurveHost
    {
        private CurveView? _view;

        public TrialCurves() => Curves = Usual();

        public CurveView View => _view ??= new(Shell, this, AxisSight.OfTime(), AxisSight.OfValues()) { IsSmall = IsSmall };
        public bool IsSmall { get; init; }
        public IReadOnlyList<ValueCurve> Curves { get; set; }
        public List<IReadOnlyList<CurveChange>> Steps { get; } = [];
        public List<IReadOnlyList<CurveChange>> Held { get; } = [];
        public IReadOnlyList<CurveWay> Ways => CurveMathTests.Ways;
        public float Rate { get; set; } = 30;
        public double? Now { get; set; } = 4.2;

        public static ValueCurve[] Usual() =>
        [
            new("x", "Across", new Color(1, 0.49f, 0.49f), [new(0, 0), new(2, 40) { In = new(-0.7f, 0), Out = new(0.7f, 0) }, new(5, -20) { Way = "quad_in" }, new(8, 10) { Way = "quad_out" }]),
            new("y", "Up", new Color(0.76f, 0.92f, 0.42f), [new(1, 60), new(3, 20), new(6, 70) { In = new(-1, -30), Out = new(0.5f, 15) }, new(9, 50)]),
            new("on", "Waits", new Color(0.5f, 0.7f, 1), [new(0.5f, -40), new(4, -30), new(7, -45)]) { Steps = true },
        ];

        public override IReadOnlyList<string> KeyPlaces => [CurveView.KeyPlace];

        /// <summary>The time runs on by itself.</summary>
        public void Play() => WakePicture(0);

        public override void DrawPicture()
        {
            Now += 1;
            DrawOwnAgain();
        }

        public override void Draw(PanelUi ui)
        {
            if (!IsSmall)
            {
                View.Draw(ui);
                return;
            }
            using (ui.Column(gap: 8, padding: 12)) View.Draw(ui, "small", 316, 180);
        }

        /// <summary>The keys that the view had no use for, which may be those of commands.</summary>
        public List<Key> Passed { get; } = [];

        public override bool Handle(in PanelInput input)
        {
            var isTaken = View.Handle(input);
            if (!isTaken && input.Kind == PanelInputKind.Key) Passed.Add(input.Key);
            return isTaken;
        }

        public void GoTo(double seconds) => Now = seconds;
        public void InHand(IReadOnlyList<CurveChange> changes) => Held.Add(changes);

        public void Do(IReadOnlyList<CurveChange> changes)
        {
            Steps.Add(changes);
            Curves = CurveChange.After(Curves, changes);
        }

        public ValueCurve Of(string id) => Curves.First(curve => curve.Id == id);
    }

    /// <summary>A hand on the curves: places are seconds and values.</summary>
    private sealed class HandOn(Shell shell, TrialCurves trial)
    {
        public Shell Shell => shell;

        public void Frames(int count = 3)
        {
            for (var frame = 0; frame < count; frame++) shell.Frame();
        }

        public void To(Vector2 place, Vector2 beside = default)
        {
            var at = trial.View.InWindow(place.X, place.Y) + beside;
            shell.PointerMoved(at.X, at.Y);
            Frames(1);
        }

        public void Turn(bool down, Mods held = 0, MouseButton button = MouseButton.Left, bool isDouble = false)
        {
            shell._madeUpHeld = held;
            shell.PointerButton(button, down, held, isDouble);
            Frames(1);
        }

        public void Click(Vector2 place, Mods held = 0, MouseButton button = MouseButton.Left, bool isDouble = false)
        {
            To(place);
            Turn(true, held, button, isDouble);
            Turn(false, held, button);
            shell._madeUpHeld = 0;
            Frames();
        }

        /// <summary>Drags and does not let go.</summary>
        public void Hold(Vector2 from, Vector2 to, Mods held = 0, MouseButton button = MouseButton.Left)
        {
            var (first, last) = (trial.View.InWindow(from.X, from.Y), trial.View.InWindow(to.X, to.Y));
            To(from);
            Turn(true, held, button);
            const int Parts = 4;
            for (var step = 1; step <= Parts; step++)
            {
                var at = Vector2.Lerp(first, last, (float)step / Parts);
                shell.PointerMoved(at.X, at.Y);
                Frames(1);
            }
        }

        public void Drag(Vector2 from, Vector2 to, Mods held = 0, MouseButton button = MouseButton.Left)
        {
            Hold(from, to, held, button);
            Turn(false, held, button);
            shell._madeUpHeld = 0;
            Frames();
        }

        public void Key(Key key)
        {
            shell.KeyTurned(key, KeyAction.Press, 0);
            shell.KeyTurned(key, KeyAction.Release, 0);
            Frames();
        }

        public void Wheel(float notches, Mods held = 0)
        {
            shell.Wheel(0, notches, held);
            Frames();
        }

        /// <summary>Goes through the menu that is open by the first letters of its entries, which nothing else in it begins with.</summary>
        public void Choose(string letters)
        {
            foreach (var letter in letters)
            {
                Check.True(shell.Ui.IsMenuOpen, "a menu is open for " + letter);
                shell.Typed(letter.ToString());
                Frames();
            }
            Check.True(!shell.Ui.IsMenuOpen, "the entry was done");
        }
    }

    public static void Run()
    {
        foreach (var (scale, theme) in ((float, string)[])[(1, "fluxion.dark"), (1.5f, "fluxion.dark"), (2, "fluxion.dark"), (1, "fluxion.light"), (1.5f, "fluxion.light"), (2, "fluxion.light"), (1, "fluxion.high-contrast")])
        {
            On(scale, theme, small: false, (trial, hand) => IsDrawn(trial, hand, $"{scale}-{theme[8..]}", scale));
            On(scale, theme, small: true, (trial, hand) => IsDrawnSmall(trial, hand, $"{scale}-{theme[8..]}", scale));
        }
        foreach (var test in (Action<TrialCurves, HandOn>[])[PicksAndMoves, SnapsAndStretches, Bends, HasMenus, GoesAbout, FollowsItsHost, HoldsOneThing, IsQuickWithMany]) On(1, "fluxion.dark", small: false, test);
        On(1, "fluxion.dark", small: true, BendsSmall);
        On(1, "fluxion.dark", small: true, ShowsAllNumbers);
    }

    private static bool Near(double one, double other, double apart = 1e-3) => Math.Abs(one - other) <= apart;

    private static string PickedOf(TrialCurves trial) => string.Join(' ', trial.View.Picked.Select(static pick => pick.Curve + pick.Key).Order(StringComparer.Ordinal));

    /// <summary>All as it was at first, with everything in sight.</summary>
    private static void Anew(TrialCurves trial, HandOn hand)
    {
        trial.Curves = TrialCurves.Usual();
        trial.Steps.Clear();
        trial.Held.Clear();
        trial.Now = 4.2;
        trial.View.Snaps = true;
        trial.View.PickNone();
        trial.View.Frame(all: true);
        hand.Frames();
        hand.To(new(4.6f, 80));
    }

    /// <summary>The pixel that a place on the curves is in.</summary>
    private static (int X, int Y) PixelOf(TrialCurves trial, double seconds, double value, float scale)
    {
        var at = trial.View.InWindow(seconds, value) * scale;
        return ((int)MathF.Floor(at.X), (int)MathF.Floor(at.Y));
    }

    private static void IsDrawn(TrialCurves trial, HandOn hand, string name, float scale)
    {
        hand.To(new(4.6f, 80));
        trial.View.Pick([new("x", 1), new("y", 2)]);
        hand.Frames();
        var picture = Picture.Of(hand.Shell, "curves-" + name);
        // Each curve is seen wherever it goes, in its colour, and as wide where it is steep.
        foreach (var curve in trial.Curves)
            for (var seconds = 0.31; seconds < 9; seconds += 0.173)
            {
                if (seconds < curve.Keys[0].Time || seconds > curve.Keys[^1].Time || curve.Keys.Any(key => Math.Abs(key.Time - seconds) < 0.15) || Math.Abs(seconds - trial.Now!.Value) < 0.1) continue;
                var value = curve.ValueAt(seconds, trial.Ways);
                if (trial.Curves.Any(other => other != curve && Math.Abs(other.ValueAt(seconds, trial.Ways) - value) < 6)) continue;
                var (x, y) = PixelOf(trial, seconds, value, scale);
                var nearest = Enumerable.Range(-2, 5).SelectMany(across => Enumerable.Range(-2, 5).Select(down => Vector3.Distance(picture[x + across, y + down], new(curve.Color.R, curve.Color.G, curve.Color.B)))).Min();
                Check.True(nearest < 0.25f, $"{curve.Id} at {seconds:0.00} is {nearest} away from its colour in {name}");
            }
        // A picked key is of the accent, and both of its handles too.
        var accent = trial.View.Look!.Picked;
        foreach (var (seconds, value) in ((double, double)[])[(2, 40), (1.3, 40), (2.7, 40), (6, 70), (5, 40), (6.5, 85)])
        {
            var (x, y) = PixelOf(trial, seconds, value, scale);
            Check.True(Vector3.Distance(picture[x, y], new(accent.R, accent.G, accent.B)) < 0.1f, $"the accent at {seconds}, {value} in {name} is {picture[x, y]}");
        }
    }

    private static void IsDrawnSmall(TrialCurves trial, HandOn hand, string name, float scale)
    {
        var picture = Picture.Of(hand.Shell, "curve-small-" + name);
        var accent = trial.View.Look!.Picked;
        foreach (var (seconds, value) in ((double, double)[])[(6, 70), (5, 40), (6.5, 85)])
        {
            var (x, y) = PixelOf(trial, seconds, value, scale);
            Check.True(Vector3.Distance(picture[x, y], new(accent.R, accent.G, accent.B)) < 0.1f, $"the accent at {seconds}, {value} in {name} is {picture[x, y]}");
        }
        // From the key before to the key after, whole in sight.
        var (first, last) = (trial.View.InWindow(3, 20), trial.View.InWindow(9, 50));
        Check.True(last.X - first.X is > 270 and < 316, $"{last.X - first.X} wide");
    }

    private static void PicksAndMoves(TrialCurves trial, HandOn hand)
    {
        Anew(trial, hand);
        hand.Click(new(2, 40));
        Check.Same(PickedOf(trial), "x1");
        hand.Click(new(5, -20), Mods.Shift);
        Check.Same(PickedOf(trial), "x1 x2");
        hand.Click(new(5, -20), Mods.Shift);
        Check.Same(PickedOf(trial), "x1");
        // On a line all of its keys are picked, on the ground none.
        hand.Click(new(1.5f, trial.Of("y").ValueAt(1.5, trial.Ways)));
        Check.Same(PickedOf(trial), "y0 y1 y2 y3");
        hand.Click(new(4.5f, 85));
        Check.Same(PickedOf(trial), "");
        // A box takes what is in it; with Shift it adds, with Alt it takes away.
        hand.Drag(new(0.8f, 85), new(3.4f, 10));
        Check.Same(PickedOf(trial), "x1 y0 y1");
        hand.Drag(new(5.5f, 85), new(6.5f, 60), Mods.Shift);
        Check.Same(PickedOf(trial), "x1 y0 y1 y2");
        hand.Drag(new(0.8f, 85), new(3.4f, 30), Mods.Alt);
        Check.Same(PickedOf(trial), "y1 y2");
        Check.True(trial.Steps.Count == 0 && trial.Held.Count == 0, "picking changes nothing");

        // All that are picked go along, in one step; what it would be is told all the while, and at last that nothing is in the hand.
        Anew(trial, hand);
        hand.Click(new(2, 40));
        hand.Click(new(1, 60), Mods.Shift);
        hand.Hold(new(2, 40), new(2.4f, 55), Mods.Control);
        Check.True(trial.Steps.Count == 0 && trial.Held.Count > 0 && trial.Held[^1].Count == 2, "nothing is done while it is held");
        Picture.Of(hand.Shell, "curves-in-hand");
        hand.Turn(false, Mods.Control);
        hand.Frames();
        Check.True(trial.Steps.Count == 1 && trial.Held[^1].Count == 0);
        Check.True(Near(trial.Of("x").Keys[1].Time, 2.4, 0.02) && Near(trial.Of("x").Keys[1].Value, 55, 0.5) && Near(trial.Of("y").Keys[0].Time, 1.4, 0.02) && Near(trial.Of("y").Keys[0].Value, 75, 0.5), trial.Of("y").Keys[0].ToString());
        Check.Same(PickedOf(trial), "x1 y0");
        // A curve that nothing was done to is the same object.
        Check.True(trial.Of("on").Steps && trial.Of("x").Keys[1].Out == new CurveHandle(0.7f, 0), "handles go along with their key");

        // Past another key: it changes its place among them, and is still the one that is picked.
        Anew(trial, hand);
        hand.Drag(new(2, 40), new(6, 40));
        Check.Same(string.Join(' ', trial.Of("x").Keys.Select(static key => key.Time)), "0 5 6 8");
        Check.Same(PickedOf(trial), "x2");
        // Laid on another it takes the place of that.
        hand.Drag(new(6, 40), new(8, 40));
        Check.True(trial.Of("x").Keys.Count == 3 && trial.Of("x").Keys[2] is { Time: 8, Value: 40 }, string.Join(' ', trial.Of("x").Keys));
        // And not before the first second there is.
        hand.Drag(new(1, 60), new(-0.1f, 60));
        Check.Same(trial.Of("y").Keys[0].Time, 0f);

        // Escape puts back what is in the hand, and so does the other button.
        Anew(trial, hand);
        hand.Hold(new(2, 40), new(3, 60));
        hand.Key(Key.Escape);
        hand.Turn(false);
        Check.True(trial.Steps.Count == 0 && trial.Held[^1].Count == 0 && trial.Held.Count > 1 && PickedOf(trial) == "x1", "nothing was done");
        hand.Hold(new(2, 40), new(3, 60));
        hand.Turn(true, button: MouseButton.Right);
        hand.Turn(false, button: MouseButton.Right);
        hand.Turn(false);
        Check.True(trial.Steps.Count == 0 && !hand.Shell.Ui.IsMenuOpen);
        // Dragged and brought back it is no step either.
        hand.Hold(new(2, 40), new(3, 60), Mods.Control);
        hand.To(new(2, 40));
        hand.Turn(false, Mods.Control);
        Check.Same(trial.Steps.Count, 0);

        // A curve that is only shown stays as it is.
        trial.Curves = [.. trial.Curves.Select(static curve => curve with { ReadOnly = true })];
        hand.Frames();
        hand.Drag(new(2, 40), new(3, 60));
        hand.Click(new(3.5f, trial.Of("y").ValueAt(3.5, trial.Ways)), isDouble: true);
        trial.View.Delete();
        Check.Same(trial.Steps.Count, 0);
    }

    private static void SnapsAndStretches(TrialCurves trial, HandOn hand)
    {
        // To the nearest frame, and to a line of values or the value of another key where one is near.
        Anew(trial, hand);
        hand.Drag(new(2, 40), new(2.518f, 58.9f));
        Check.True(Near(trial.Of("x").Keys[1].Time, 76 / 30d, 1e-5) && trial.Of("x").Keys[1].Value == 60, trial.Of("x").Keys[1].ToString());
        // To the time that is shown and to that of another key, though these are at no frame.
        trial.Now = 4.217;
        hand.Drag(new(5, -20), new(4.219f, -10.5f));
        Check.True(Near(trial.Of("x").Keys[2].Time, 4.217, 1e-5), trial.Of("x").Keys[2].ToString());
        // Without it, it goes wherever the pointer does: with Ctrl, or where it is switched off, and then with Ctrl it is on.
        Anew(trial, hand);
        hand.Drag(new(2, 40), new(2.518f, 57.2f), Mods.Control);
        Check.True(Near(trial.Of("x").Keys[1].Time, 2.518, 0.004) && Math.Abs(trial.Of("x").Keys[1].Time * 30 - 76) > 0.2, trial.Of("x").Keys[1].ToString());
        Anew(trial, hand);
        trial.View.Snaps = false;
        hand.Drag(new(2, 40), new(2.518f, 57.2f));
        Check.True(Math.Abs(trial.Of("x").Keys[1].Time * 30 - 76) > 0.2);
        Anew(trial, hand);
        trial.View.Snaps = false;
        hand.Drag(new(2, 40), new(2.518f, 57.2f), Mods.Control);
        Check.True(Near(trial.Of("x").Keys[1].Time * 30, 76, 1e-3));
        // Shift keeps one key to one way.
        Anew(trial, hand);
        hand.Drag(new(2, 40), new(2.5f, 42), Mods.Shift);
        Check.True(trial.Of("x").Keys[1] is { Time: 2.5f, Value: 40 }, trial.Of("x").Keys[1].ToString());

        // Several are stretched, about the one that is farthest from the hand; their handles go along.
        Anew(trial, hand);
        trial.View.Pick([new("y", 0), new("y", 1), new("y", 2)]);
        hand.Frames();
        hand.Drag(new(6, 70), new(8.5f, 70), Mods.Shift);
        var keys = trial.Of("y").Keys;
        Check.True(keys[0].Time == 1 && Near(keys[1].Time, 4) && Near(keys[2].Time, 8.5) && keys[1].Value == 20 && Near(keys[2].In!.Value.Time, -1.5) && keys[2].In!.Value.Value == -30, string.Join(' ', keys));
        Check.Same(trial.Steps.Count, 1);
    }

    private static void Bends(TrialCurves trial, HandOn hand)
    {
        // Of a smooth key both handles turn together, each as long as it was; Alt parts them.
        Anew(trial, hand);
        trial.View.Pick([new("x", 1)]);
        hand.Frames();
        hand.Drag(new(2.7f, 40), new(2.7f, 60), Mods.Control);
        var key = trial.Of("x").Keys[1];
        Check.True(Near(key.Out!.Value.Value, 20, 0.5) && key.In!.Value.Value < -10 && trial.Of("x").TurnOf(1, CurveSides.In, trial.Ways) == CurveTurn.Smooth && trial.Steps.Count == 1, key.ToString());
        hand.Drag(new(2.7f, 60), new(2.5f, 25), Mods.Alt);
        var parted = trial.Of("x").Keys[1];
        Check.True(parted.In == key.In && Near(parted.Out!.Value.Value, -15, 0.5) && trial.Of("x").TurnOf(1, CurveSides.In, trial.Ways) == CurveTurn.Free, parted.ToString());
        // Now the other stays by itself.
        hand.Drag(new(2.5f, 25), new(2.6f, 30), Mods.Control);
        Check.Same(trial.Of("x").Keys[1].In, key.In);
        // It stays on its side of the key.
        hand.Drag(new(2.6f, 30), new(1, 30), Mods.Control);
        Check.True(trial.Of("x").Keys[1].Out is { Time: 0 }, trial.Of("x").Keys[1].ToString());

        // Twice on a key: smooth, and straight again.
        Anew(trial, hand);
        hand.Click(new(3, 20));
        hand.Click(new(3, 20), isDouble: true);
        Check.True(trial.Of("y").Keys[1] is { In.Value: 0, Out.Value: 0 }, trial.Of("y").Keys[1].ToString());
        hand.Click(new(3, 20), isDouble: true);
        Check.True(trial.Of("y").Keys[1] is { In: null, Out: null } && trial.Steps.Count == 2);

        // Twice on a curve: a key there, and the curve goes on as it did.
        foreach (var (id, seconds) in ((string, float)[])[("y", 4.5f), ("x", 1), ("x", 6.3f), ("on", 2)])
        {
            Anew(trial, hand);
            var before = trial.Of(id);
            hand.Click(new(seconds, before.ValueAt(seconds, trial.Ways)), isDouble: true);
            Check.True(trial.Of(id).Keys.Count == before.Keys.Count + 1 && trial.Steps.Count == 1, $"a key on {id}");
            for (var at = 0.05; at < 9; at += 0.1) Check.True(Near(trial.Of(id).ValueAt(at, trial.Ways), before.ValueAt(at, trial.Ways), 0.3), $"{id} at {at:0.00}: {trial.Of(id).ValueAt(at, trial.Ways)}, was {before.ValueAt(at, trial.Ways)}");
            Check.True(trial.View.Picked.Count == 1 && trial.Of(id).Keys[trial.View.Picked.First().Key].Time is var made && Near(made, seconds, 0.02) && Near(made * 30, Math.Round(made * 30), 1e-3), "it is picked, and at a whole frame");
        }
        // At the time that is shown, on all curves; where one is already it is only picked.
        Anew(trial, hand);
        trial.View.AddAt(2);
        Check.True(trial.Steps.Count == 1 && trial.Steps[0].OfType<CurveChange.Add>().Count() == 2, "x has one there");
        trial.View.PickNone();
        trial.View.AddAt(2);
        Check.True(trial.Steps.Count == 1 && trial.View.Picked.Count == 3, PickedOf(trial));

        trial.View.Delete();
        Check.True(trial.Steps.Count == 2 && trial.View.Picked.Count == 0 && trial.Of("x").Keys.Count == 3);
        Anew(trial, hand);
        trial.View.Pick([new("x", 1)]);
        trial.View.Nudge(new(1, 0));
        trial.View.Nudge(new(0, 1));
        Check.True(Near(trial.Of("x").Keys[1].Time * 30, 61) && trial.Of("x").Keys[1].Value > 40 && PickedOf(trial) == "x1");
    }

    private static void HasMenus(TrialCurves trial, HandOn hand)
    {
        Anew(trial, hand);
        hand.Click(new(3, 20), button: MouseButton.Right);
        Check.True(hand.Shell.Ui.IsMenuOpen && PickedOf(trial) == "y1", "what is clicked is what the menu is about");
        Picture.Of(hand.Shell, "curves-menu");
        hand.Choose("F");
        Check.True(trial.Of("y").Keys[1] is { In: not null, Out: not null } && trial.View.TurnOf(CurveSides.In) == CurveTurn.Free);
        // One side alone, and by a way that has a name and stands in a menu of its own. Both sides begin with one letter, which marks the first.
        hand.Click(new(3, 20), button: MouseButton.Right);
        hand.Shell.Typed("T");
        hand.Key(Key.Enter);
        hand.Choose("ES");
        hand.Frames();
        Check.True(trial.View.TurnWords(CurveSides.In) == "Slow at last" && trial.View.TurnWords(CurveSides.Out) == "Free", trial.View.TurnWords(CurveSides.In));
        hand.Click(new(3, 20), button: MouseButton.Right);
        hand.Choose("D");
        Check.True(trial.Of("y").Keys.Count == 3 && trial.View.Picked.Count == 0);
        hand.Click(new(4.5f, 85), button: MouseButton.Right);
        hand.Choose("A");
        Check.True(trial.Of("x").Keys.Count == 5 && trial.Of("x").Keys[2].Time == 4.5f);
        // What the picked keys have in common.
        Anew(trial, hand);
        trial.View.Pick([new("x", 3)]);
        Check.True(trial.View.TurnWords(CurveSides.In) == "Slow at last" && trial.View.TurnMenu(CurveSides.In).Any(static item => item.Entries.Any(static way => way.Ticked && way.Title == "Slow at last")));
        trial.View.Pick([new("x", 2), new("x", 3)]);
        Check.Same(trial.View.TurnWords(CurveSides.In), "—");
        trial.View.Go(CurveSides.In, null);
        Check.True(trial.Of("x").Keys[2].Way is null && trial.Of("x").Keys[3].Way is null && trial.View.TurnWords(CurveSides.In) == "Linear" && trial.Steps.Count == 1);
        trial.View.Turn(CurveSides.Both, CurveTurn.Steps);
        Check.True(trial.Of("x").Steps && trial.View.TurnOf(CurveSides.In) == CurveTurn.Steps);
    }

    private static void GoesAbout(TrialCurves trial, HandOn hand)
    {
        Anew(trial, hand);
        var (time, values) = (trial.View.Time, trial.View.Values);
        // Near and far about the pointer: in time and in value apart.
        hand.To(new(5, 30));
        var (unit, one, place) = (time.Unit, values.Unit, trial.View.InWindow(5, 30));
        hand.Wheel(2, Mods.Control);
        Check.True(time.Unit > unit && values.Unit == one && Vector2.Distance(trial.View.InWindow(5, 30), place) < 0.1f);
        unit = time.Unit;
        hand.Wheel(-1, Mods.Alt);
        Check.True(time.Unit == unit && values.Unit < one && Vector2.Distance(trial.View.InWindow(5, 30), place) < 0.1f);
        // Along and up.
        var (from, low) = (time.From, values.From);
        hand.Wheel(-1, Mods.Shift);
        Check.True(time.From > from && values.From == low);
        hand.Wheel(1);
        Check.True(values.From > low);
        // The middle button takes hold of it.
        hand.Hold(new(5, 30), new(4, 40), button: MouseButton.Middle);
        Check.True(Vector2.Distance(trial.View.InWindow(5, 30), trial.View.InWindow(4, 40)) > 20 && trial.Steps.Count == 0);
        hand.Turn(false, button: MouseButton.Middle);
        // The picked in sight, or all.
        trial.View.Pick([new("y", 1), new("y", 2)]);
        trial.View.Frame(all: false);
        hand.Frames();
        Check.True(time.At(0) is > 2 and < 3 && time.PlaceOf(6) < 1000, $"{time.At(0)}");
        trial.View.Frame(all: true);
        hand.Frames();
        Check.True(time.PlaceOf(0) > 0 && time.PlaceOf(9) < 1000 && values.PlaceOf(-45) > 0);
        // The ruler goes to a time, at a whole frame.
        hand.To(new(3.111f, 0));
        hand.Shell.PointerMoved(trial.View.InWindow(3.111f, 0).X, trial.View.Corner.Y + 10);
        hand.Frames(1);
        hand.Turn(true);
        hand.Turn(false);
        Check.True(Near(trial.Now!.Value, 93 / 30d, 1e-5), trial.Now.ToString()!);
        // The time runs, and the line at it goes along though nothing is laid out.
        Anew(trial, hand);
        trial.Play();
        hand.Shell.Turn();
        var picture = Picture.Of(hand.Shell, "curves-running");
        var (was, isNow, accent) = (PixelOf(trial, 4.2, 85, 1), PixelOf(trial, 5.2, 85, 1), trial.View.Look!.Now);
        Check.True(Vector3.Distance(picture[isNow.X, isNow.Y], new(accent.R, accent.G, accent.B)) < 0.1f && Vector3.Distance(picture[was.X, was.Y], new(accent.R, accent.G, accent.B)) > 0.3f, "the line is where the time is");
        // Nothing is drawn while nothing happens.
        hand.Frames(4);
        Check.True(!hand.Shell.Turn(), "it is still");
    }

    private static void FollowsItsHost(TrialCurves trial, HandOn hand)
    {
        Anew(trial, hand);
        trial.View.Pick([new("x", 2), new("y", 1)]);
        // Others add a key before it: it is found again by its time. A curve that is gone takes its picks along.
        trial.Curves = [trial.Of("x") with { Keys = [.. trial.Of("x").Keys.Take(1), new(1, 3), .. trial.Of("x").Keys.Skip(1)] }];
        hand.Shell.Redraw();
        hand.Frames();
        Check.Same(PickedOf(trial), "x3");
        // Changed while something is in the hand, that is let go of.
        hand.Hold(new(5, -20), new(5.5f, 0));
        trial.Curves = [trial.Of("x") with { Keys = [new(0, 0), new(5, 50)] }];
        hand.Shell.Redraw();
        hand.Frames();
        hand.Turn(false);
        Check.True(trial.Steps.Count == 0 && trial.Held[^1].Count == 0 && PickedOf(trial) == "x1", PickedOf(trial));
        trial.Curves = [];
        hand.Shell.Redraw();
        hand.Frames();
        Check.Same(PickedOf(trial), "");
        trial.View.AddAt(1);
        trial.View.Frame(all: true);
        hand.Frames();
        trial.Curves = [new("e", "Empty", Color.White, [])];
        hand.Shell.Redraw();
        hand.Frames();
        // On the ground of the only curve a key is made where it is clicked.
        var place = new Vector2((float)trial.View.Time.At(300), (float)trial.View.Values.At(200));
        hand.Click(place, isDouble: true);
        Check.True(trial.Of("e").Keys.Count == 1 && Near(trial.Of("e").Keys[0].Value, place.Y, 0.05), string.Join(' ', trial.Of("e").Keys));
    }

    /// <summary>While a key of a curve is in the hand those of the keyboard do nothing, and whoever shows the curves can have it let go.</summary>
    private static void HoldsOneThing(TrialCurves trial, HandOn hand)
    {
        Anew(trial, hand);
        var before = trial.Of("x").Keys.ToArray();
        hand.Hold(new(5, -20), new(5.5f, 0));
        trial.Passed.Clear();
        foreach (var key in (Key[])[Key.Delete, Key.C]) hand.Key(key);
        Check.Same(string.Join(' ', trial.Passed), "");
        hand.Turn(false);
        hand.Key(Key.C);
        Check.Same(string.Join(' ', trial.Passed), "C");
        Check.True(!trial.View.IsPressed && trial.Steps.Count == 1 && Near(trial.Of("x").Keys[2].Time, 5.5, 0.1), $"{string.Join(' ', trial.Steps)} {trial.Of("x").Keys[2]}");

        Anew(trial, hand);
        hand.Hold(new(5, -20), new(5.5f, 0));
        trial.View.GiveUp();
        Check.True(!trial.View.IsPressed && trial.Held[^1].Count == 0);
        hand.To(new(6, 30));
        hand.Turn(false);
        Check.True(trial.Steps.Count == 0 && trial.Of("x").Keys.SequenceEqual(before), string.Join(' ', trial.Steps));
    }

    /// <summary>The key of a vector is on the curve of each of its numbers, and all of them are in sight, and one that is dragged takes only its time to the others.</summary>
    private static void ShowsAllNumbers(TrialCurves trial, HandOn hand)
    {
        trial.Curves = [new("a", "X", new Color(0, 0, 1), [new(0, 0), new(1, 1), new(2, 0)]), new("b", "Y", new Color(1, 0, 0), [new(0, 500), new(1, 900), new(2, -300)])];
        hand.Shell.Redraw();
        hand.Frames();
        trial.View.Pick([new("a", 1), new("b", 1)]);
        hand.Frames();
        var (low, high) = (trial.View.InWindow(0, -300), trial.View.InWindow(2, 900));
        var (from, to) = (trial.View.InWindow(trial.View.Time.At(0), trial.View.Values.At(0)), trial.View.InWindow(trial.View.Time.At(316), trial.View.Values.At(180)));
        Check.True(low.X >= from.X && high.X <= to.X && low.Y <= from.Y && high.Y >= to.Y && low.Y - high.Y > 90, $"{low} {high} within {from} {to}");
        var picture = Picture.Of(hand.Shell, "curve-small-vector");
        foreach (var (seconds, value, color) in ((double, double, Vector3)[])[(0.5, 0.5, Vector3.UnitZ), (0.5, 700, Vector3.UnitX), (1.5, 300, Vector3.UnitX)])
        {
            var at = trial.View.InWindow(seconds, value);
            var seen = picture[(int)at.X, (int)at.Y];
            Check.True(Vector3.Distance(seen, color) < 0.3f, $"the line at {seconds} s and {value} is {seen}");
        }
        hand.Drag(new(1, 900), new(1.5f, 500));
        var (x, y) = (trial.Of("a").Keys[1], trial.Of("b").Keys[1]);
        Check.True(Near(y.Time, 1.5, 0.05) && Near(y.Value, 500, 20) && x == new CurveKey(y.Time, 1) && trial.Steps.Count == 1, $"{y} beside {x}");
    }

    private static void BendsSmall(TrialCurves trial, HandOn hand)
    {
        Check.Same(PickedOf(trial), "y2");
        // The view stands still under the hand, and fits itself again after it.
        var before = trial.View.InWindow(3, 20);
        hand.Hold(new(6.5f, 85), new(6.8f, 60), Mods.Control);
        Check.Same(trial.View.InWindow(3, 20), before);
        hand.Turn(false, Mods.Control);
        hand.Frames();
        Check.True(trial.Steps.Count == 1 && Near(trial.Of("y").Keys[2].Out!.Value.Value, -10, 0.8), trial.Of("y").Keys[2].ToString());
        // The key itself too; nothing else can be taken, and the wheel is for the list it is in.
        hand.Drag(new(6, 70), new(6.5f, 40));
        Check.True(trial.Of("y").Keys[2].Time == 6.5f && PickedOf(trial) == "y2" && trial.Steps.Count == 2, trial.Of("y").Keys[2].ToString());
        hand.Click(new(3, 20));
        hand.Click(new(4, 60));
        Check.Same(PickedOf(trial), "y2");
        var unit = trial.View.Time.Unit;
        hand.Wheel(2, Mods.Control);
        Check.Same(trial.View.Time.Unit, unit);
        Picture.Of(hand.Shell, "curve-small-bent");
    }

    private static void IsQuickWithMany(TrialCurves trial, HandOn hand)
    {
        // As a figure that was filmed: some of its curves at once, each with a key at every other frame.
        const int Curves = 20, Keys = 500, Rounds = 40;
        trial.Now = null;
        trial.Curves = [.. Enumerable.Range(0, Curves).Select(curve => new ValueCurve("c" + curve, "", new Color(0.5f + curve % 3 * 0.2f, 0.6f, 0.9f), [.. Enumerable.Range(0, Keys).Select(key => new CurveKey(key / 15f, curve * 10 + 20 * MathF.Sin(key * 0.13f + curve)) { Way = key % 9 == 0 ? "quad_in" : null })]))];
        hand.Shell.Redraw();
        hand.Frames();
        trial.View.Frame(all: true);
        hand.Frames();
        Picture.Of(hand.Shell, "curves-many");
        // Other programs that work at the same time disturb most of the rounds, but not all.
        double Undisturbed(double[] times)
        {
            Array.Sort(times);
            return times[Rounds / 10];
        }
        double TimeOf(Action act)
        {
            var times = new double[Rounds];
            for (var round = 0; round < Rounds; round++)
            {
                act();
                hand.Shell.Redraw();
                hand.Frames(1);
                times[round] = OwnTimeOf(hand.Shell);
            }
            return Undisturbed(times);
        }
        var (scrolled, zoomed) = (TimeOf(() => trial.View.Time.Slide(7)), TimeOf(() => trial.View.Time.Zoom(0.5f, 400)));
        trial.View.PickAll();
        hand.Frames();
        trial.View.Frame(all: true);
        hand.Frames();
        var lead = trial.Curves[10].Keys[250];
        hand.Hold(new(lead.Time, lead.Value), new(lead.Time + 1, lead.Value + 5));
        // What the hand does, and what is drawn by the panel for it: the rest of a frame is the same whatever is in it.
        var moves = new double[Rounds];
        for (var move = 0; move < Rounds; move++)
        {
            var at = trial.View.InWindow(lead.Time + 1 + move * 0.1f, lead.Value);
            var clock = Stopwatch.StartNew();
            hand.Shell.PointerMoved(at.X, at.Y);
            moves[move] = clock.Elapsed.TotalMilliseconds;
            hand.Frames(1);
            if (Environment.GetEnvironmentVariable("FLUXION_TEST_TIMES") is not null) Console.WriteLine($"moved {moves[move]:0.0}, whole frame {clock.Elapsed.TotalMilliseconds:0.0}, own {OwnTimeOf(hand.Shell):0.0}");
            moves[move] += OwnTimeOf(hand.Shell);
        }
        var dragged = Undisturbed(moves);
        hand.Turn(false);
        Check.Same(trial.Steps.Count, 1);
        Console.WriteLine($"  {Curves * Keys} keys on {Curves} curves, ms of the drawing: scrolled {scrolled:0.00}, zoomed {zoomed:0.00}; with all keys in the hand {dragged:0.0}");
        Check.True(scrolled < 2 && zoomed < 2, $"scrolled {scrolled:0.00} ms, zoomed {zoomed:0.00} ms");
        Check.True(dragged < 16, $"dragged {dragged:0.0} ms");
    }

    /// <summary>What the last frame spent on what the panel draws by itself, in milliseconds.</summary>
    internal static double OwnTimeOf(Shell shell) => shell.Times.Last()!.Parts.Where(static part => part.Kind == TimedKind.Own).Sum(static part => part.Seconds) * 1000;

    private static void On(float scale, string theme, bool small, Action<TrialCurves, HandOn> test) => Check.InFolder(folder =>
    {
        using var shell = new Shell(new ShellOptions { Title = "Test", Offscreen = true, Software = true, Width = (int)(1000 * scale), Height = (int)(560 * scale), Scale = scale, UserFolder = folder });
        shell.Settings.Set(shell.Settings.Of<string>(Looks.ThemeSetting), theme, SettingPlace.User);
        var trial = new TrialCurves { IsSmall = small };
        shell.AddPanel(Id, "Curve", () => trial);
        var layout = new DockLayout();
        layout.Open(Id);
        shell.UseLayout(layout);
        var hand = new HandOn(shell, trial);
        hand.Frames(6);
        if (small)
        {
            trial.View.PickAt("y", 6);
            hand.Frames();
        }
        test(trial, hand);
        trial.View.Dispose();
    });
}
