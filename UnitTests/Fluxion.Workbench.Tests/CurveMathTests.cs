// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Workbench.Curves;
using Fluxion.Workbench.Interface;
using Fluxion.Workbench.Look;

namespace Fluxion.Workbench.Tests;

/// <summary>What a curve is between its keys, what is in sight of it, and the ruler of a line of time: all without a window.</summary>
static class CurveMathTests
{
    internal static readonly CurveWay[] Ways =
    [
        new("quad_in", "At first slow", static share => share * share) { Group = "Eased" },
        new("quad_out", "Slow at last", static share => 1 - (1 - share) * (1 - share)) { Group = "Eased" },
        new("hold", "Waits", null),
    ];

    public static void Run()
    {
        GoesThroughItsKeys();
        TurnsAtItsKeys();
        IsChangedInOneStep();
        KeepsItsSight();
        TellsTimes();
        RulesInWholeFrames();
        RulesInSeconds();
        IsSeenInEveryTheme();
    }

    internal static ValueCurve Of(params CurveKey[] keys) => new("a", "Height", Color.White, keys);

    private static bool Near(double one, double other, double apart = 1e-4) => Math.Abs(one - other) <= apart;

    private static void GoesThroughItsKeys()
    {
        var straight = Of(new(1, 10), new(3, 20), new(4, 0));
        foreach (var (time, value) in ((double, float)[])[(0, 10), (1, 10), (2, 15), (3, 20), (3.5, 10), (4, 0), (9, 0)]) Check.True(Near(straight.ValueAt(time, Ways), value), $"{straight.ValueAt(time, Ways)} at {time}");
        var waits = straight with { Steps = true };
        foreach (var (time, value) in ((double, float)[])[(0, 10), (2.9, 10), (3, 20), (3.9, 20), (4, 0)]) Check.Same(waits.ValueAt(time, Ways), value, $"held at {time}");

        // A way that has a name, and one that waits until its time is over.
        var named = Of(new(0, 0), new(2, 8) { Way = "quad_in" }, new(4, 0) { Way = "hold" }, new(6, 4) { Way = "nobody knows" });
        Check.True(Near(named.ValueAt(1, Ways), 2) && Near(named.ValueAt(3.99, Ways), 8) && Near(named.ValueAt(4, Ways), 0) && Near(named.ValueAt(5, Ways), 2));

        // Handles at a third of the way are a cubic of the time; a missing one lies on the straight line. A handle counts for more than a way.
        var bent = Of(new(0, 0) { Out = new(1, 0) }, new(3, 9) { In = new(-1, 0), Way = "quad_in" });
        foreach (var time in (double[])[0, 0.3, 1, 1.5, 2.2, 3])
        {
            var share = time / 3;
            Check.True(Near(bent.ValueAt(time, Ways), 9 * (3 * share * share - 2 * share * share * share)), $"{bent.ValueAt(time, Ways)} at {time}");
        }
        var one = Of(new(0, 0), new(3, 9) { In = new(-1, -6) });
        Check.True(Near(one.ValueAt(1.5, Ways), 3.0 * 0.125 * 3 + 3 * 0.125 * 3 + 9 * 0.125), $"{one.ValueAt(1.5, Ways)}");
        // No handle reaches beyond the other key: time never runs back.
        var wild = Of(new(0, 0) { Out = new(50, 1) }, new(1, 1) { In = new(-50, -1) });
        var last = -1f;
        for (var step = 0; step <= 100; step++)
        {
            var now = wild.ValueAt(step / 100d, Ways);
            Check.True(now >= last - 1e-5f && now is >= 0 and <= 1, $"{now} after {last}");
            last = now;
        }
        Check.True(CurveBend.Between(bent.Keys[0], bent.Keys[1]).Reach == (0, 9));
        var beyond = CurveBend.Between(new CurveKey(0, 0) { Out = new(1, 6) }, new CurveKey(3, 0) { In = new(-1, 6) }).Reach;
        Check.True(beyond.Least == 0 && Near(beyond.Most, 4.5), beyond.ToString());

        // What is drawn is what it is.
        foreach (var curve in (ValueCurve[])[straight, waits, named, bent, one, wild])
        {
            var pieces = new List<CurveBend>();
            for (var key = 0; key + 1 < curve.Keys.Count; key++) curve.Pieces(key, Ways, pieces);
            for (var step = 0; step < 300; step++)
            {
                var time = curve.Keys[^1].Time * (step + 0.5) / 300;
                if (time < curve.Keys[0].Time) continue;
                var piece = pieces.First(piece => piece.From.X <= time && piece.To.X >= time && piece.To.X > piece.From.X);
                Check.True(Near(piece.ValueAt(time), curve.ValueAt(time, Ways), 0.002), $"drawn {piece.ValueAt(time)}, is {curve.ValueAt(time, Ways)} at {time}");
            }
        }
        Check.Same(Of().ValueAt(1, Ways), 0f);
    }

    private static ValueCurve Turned(ValueCurve curve, int key, CurveSides sides, CurveTurn turn) => CurveChange.After([curve], curve.Turn([key], sides, turn, Ways))[0];

    private static string TurnsOf(ValueCurve curve) => string.Join(' ', Enumerable.Range(0, curve.Keys.Count).Select(key => $"{curve.TurnOf(key, CurveSides.In, Ways)?.ToString() ?? "-"}/{curve.TurnOf(key, CurveSides.Out, Ways)?.ToString() ?? "-"}"));

    private static void TurnsAtItsKeys()
    {
        var curve = Of(new(0, 0), new(2, 10), new(3, 12), new(5, 0) { Way = "quad_in" });
        Check.Same(TurnsOf(curve), "-/Straight Straight/Straight Straight/Way Way/-");

        // Free handles leave the curve where it goes.
        var free = Turned(curve, 1, CurveSides.Both, CurveTurn.Free);
        Check.Same(TurnsOf(free), "-/Free Free/Free Free/Way Way/-");
        foreach (var time in (double[])[0.5, 1, 1.9, 2.5]) Check.True(Near(free.ValueAt(time, Ways), curve.ValueAt(time, Ways)), $"at {time}");
        var loosened = Turned(curve, 3, CurveSides.In, CurveTurn.Free);
        foreach (var time in (double[])[3, 3.5, 4, 4.9]) Check.True(Near(loosened.ValueAt(time, Ways), curve.ValueAt(time, Ways), 0.02), $"{loosened.ValueAt(time, Ways)}, was {curve.ValueAt(time, Ways)} at {time}");
        Check.True(loosened.Keys[3].Way is null && loosened.Keys[2].Out is not null && loosened.Keys[3].In is not null);

        // Smooth on both sides has no corner, and does not go beyond the keys beside it; at a peak it is level.
        var smooth = Turned(curve, 1, CurveSides.Both, CurveTurn.Smooth);
        Check.Same(TurnsOf(smooth), "-/Free Smooth/Smooth Free/Way Way/-");
        var (back, away) = (smooth.Keys[1].In!.Value, smooth.Keys[1].Out!.Value);
        Check.True(back.Time < 0 && away.Time > 0 && Near(back.Value / back.Time, away.Value / away.Time) && Near(away.Value / away.Time, 4), $"{back} {away}");
        var peak = Turned(curve, 2, CurveSides.Both, CurveTurn.Smooth);
        Check.True(peak.Keys[2].In!.Value.Value == 0 && peak.Keys[2].Out!.Value.Value == 0);
        // One side goes on as the other comes, and an end is level.
        var side = Turned(curve, 1, CurveSides.In, CurveTurn.Smooth);
        Check.True(Near(side.Keys[1].In!.Value.Value / side.Keys[1].In!.Value.Time, 2) && side.TurnOf(1, CurveSides.In, Ways) == CurveTurn.Smooth, TurnsOf(side));
        var ends = CurveChange.After([curve], curve.Turn([0, 3], CurveSides.Both, CurveTurn.Smooth, Ways))[0];
        Check.True(ends.Keys[0].Out!.Value.Value == 0 && ends.Keys[3].In!.Value.Value == 0 && ends.TurnOf(0, CurveSides.Out, Ways) == CurveTurn.Smooth && ends.TurnOf(3, CurveSides.In, Ways) == CurveTurn.Smooth, TurnsOf(ends));

        // Straight again, on one side alone or on both.
        Check.Same(TurnsOf(Turned(smooth, 1, CurveSides.In, CurveTurn.Straight)), "-/Free Straight/Free Free/Way Way/-");
        // The other ends keep the handles they were given.
        Check.Same(TurnsOf(Turned(Turned(curve, 3, CurveSides.In, CurveTurn.Straight), 0, CurveSides.Out, CurveTurn.Straight)), "-/Straight Straight/Straight Straight/Straight Straight/-");
        Check.Same(TurnsOf(CurveChange.After([smooth], smooth.Turn([0, 1, 2], CurveSides.Both, CurveTurn.Straight, Ways))[0]), "-/Straight Straight/Straight Straight/Straight Straight/-");

        // By a way with a name, for which the handles go, and holding each value.
        var gone = CurveChange.After([smooth], smooth.Go([1], CurveSides.Both, "quad_out"))[0];
        Check.Same(TurnsOf(gone), "-/Way Way/Way Way/Way Way/-");
        Check.True(Near(gone.ValueAt(1, Ways), 7.5) && gone.Keys.All(static key => key.In is null && key.Out is null));
        var steps = Turned(curve, 1, CurveSides.In, CurveTurn.Steps);
        Check.True(steps.Steps && TurnsOf(steps) == "-/Steps Steps/Steps Steps/Steps Steps/-" && steps.ValueAt(1.9, Ways) == 0);
        Check.True(Turned(steps, 1, CurveSides.In, CurveTurn.Smooth) is { Steps: false });
        // A handle that stands upright is no fault.
        var upright = Of(new(0, 0), new(1, 1) { Out = new(0, 2) }, new(2, 0));
        Check.True(upright.TurnOf(1, CurveSides.Out, Ways) == CurveTurn.Free && Turned(upright, 1, CurveSides.In, CurveTurn.Smooth).Keys[1].In is { } kept && float.IsFinite(kept.Value));
        Check.Same((curve with { ReadOnly = true }).Turn([1], CurveSides.Both, CurveTurn.Smooth, Ways).Count, 0);
    }

    private static void IsChangedInOneStep()
    {
        var (first, second) = (Of(new(0, 0), new(1, 1), new(2, 2)), Of(new CurveKey(0, 5)) with { Id = "b" });
        var after = CurveChange.After([first, second], [new CurveChange.Set("a", 0, new(1.5f, 7)), new CurveChange.Remove("a", 2), new CurveChange.Add("a", new(0.5f, 3))]);
        Check.Same(string.Join(' ', after[0].Keys.Select(static key => $"{key.Time}:{key.Value}")), "0.5:3 1:1 1.5:7".Replace(".", System.Globalization.CultureInfo.CurrentCulture.NumberFormat.NumberDecimalSeparator));
        Check.True(ReferenceEquals(after[1], second), "a curve that nothing is done to is the same object");
    }

    private static void KeepsItsSight()
    {
        var sight = AxisSight.OfTime();
        Check.True(sight.At(0) == 0 && sight.PlaceOf(1) == 88);
        // What the pointer is on stays under it.
        var about = 300f;
        sight.From = 40;
        var before = sight.At(about);
        foreach (var by in (float[])[1, 1, 5, -4, 30, -20, 12.5f]) sight.Zoom(by, about);
        Check.True(Near(sight.At(about), before, 1e-3), $"{sight.At(about)}, was {before}");
        // Nothing before the start is shown, but for a little to take the key there by.
        sight.From = -100;
        Check.True(sight.PlaceOf(0) is > 10 and < 40, sight.PlaceOf(0).ToString());
        while (sight.Zoom(-3, 0)) { }
        Check.True(sight.At(1000) > 24 * 60 * 60, "a day is seen at once");
        while (sight.Zoom(3, 0)) { }
        Check.True(sight.PlaceOf(0.001) - sight.PlaceOf(0) > 30, "and a thousandth of a second");

        sight.Frame(2, 6, 500, 50, 1);
        Check.True(Near(sight.PlaceOf(2), 50, 0.01) && Near(sight.PlaceOf(6), 450, 0.01));
        sight.Frame(3, 3, 500, 50, 2);
        Check.True(Near(sight.PlaceOf(3), 250, 0.01) && Near(sight.PlaceOf(4), 450, 0.01), "a stretch of no length has the usual one");
        sight.Show(10, 500, 50);
        Check.True(Near(sight.PlaceOf(10), 450, 0.01));

        var again = AxisSight.OfTime();
        again.Take(sight.ToString());
        Check.True(again.From == sight.From && again.Unit == sight.Unit && again.IsKnown);
        foreach (var text in (string?[])[null, "", "{}", "[1]", "{\"Unit\":-1}", "{\"Unit\":0}", "nothing"])
        {
            var kept = AxisSight.OfTime();
            kept.Take(text);
            Check.True(!kept.IsKnown && kept.Unit == 88, text ?? "null");
        }
    }

    private static void TellsTimes()
    {
        Check.Same(TimeText.Of(4 + 20 / 30d, 30), "0:04.20");
        Check.Same(TimeText.Of(0, 30), "0:00.00");
        Check.Same(TimeText.Of(75.5, 0), "1:15.50");
        Check.Same(TimeText.Of(75.5, 0, 0), "1:16");
        Check.Same(TimeText.Of(3600 + 65, 24), "1:01:05.00");
        Check.Same(TimeText.Of(-1.5, 30), "-0:01.15");
        Check.Same(TimeText.Of(1, 8), "0:01.0");
        foreach (var (typed, rate, seconds) in ((string, float, double)[])[("0:04.20", 30, 4 + 20 / 30d), ("4.20", 30, 4 + 20 / 30d), ("4", 30, 4), ("1:15,5", 0, 75.5), (" 1:00:00 ", 0, 3600), (".15", 30, 0.5), ("-0:01.15", 30, -1.5), ("4.5", 0, 4.5), ("1,5", 30, 1.5), ("0:01,25", 24, 1.25), ("-2,5", 30, -2.5)])
            Check.True(TimeText.Read(typed, rate) is { } read && Near(read, seconds, 1e-9), $"{typed} is {TimeText.Read(typed, rate)}");
        foreach (var typed in (string[])["", "x", "1:x", "1:2:3:4", "1.2.3", ".", "1e5", "+4", "1::2"]) Check.Same(TimeText.Read(typed, 30), null, typed);
        for (var frame = 0; frame < 5000; frame += 7) Check.True(Near(TimeText.Read(TimeText.Of(frame / 23.976, 23.976f), 23.976f)!.Value, frame / 23.976, 1e-3), $"frame {frame}");
    }

    /// <summary>The labels of a ruler, and that they are never too near one another.</summary>
    private static string Labels(TimeRuler ruler, float width = 600)
    {
        var lines = ruler.LinesIn(width);
        var labelled = lines.Where(static line => line.Label is not null).ToArray();
        for (var line = 1; line < labelled.Length; line++) Check.True(labelled[line].Place - labelled[line - 1].Place >= 59.99f, $"{labelled[line - 1]} and {labelled[line]}");
        for (var line = 1; line < lines.Count; line++) Check.True(lines[line].Place - lines[line - 1].Place >= 13.99f, "no two lines are too near");
        Check.True(lines.Count < 2 * width / 14, lines.Count.ToString());
        return string.Join(' ', labelled.Where(static line => line.Place >= -0.01f).Take(4).Select(static line => line.Label));
    }

    private static void Look(AxisSight sight, double from, double unit)
    {
        sight.Frame(from, from + 600 / unit, 600, 0, 1);
        sight.From = from;
    }

    private static void RulesInWholeFrames()
    {
        var ruler = new TimeRuler(AxisSight.OfTime()) { Rate = 30 };
        Check.Same(Labels(ruler), "0:00 0:01 0:02 0:03", "as near as it is at first");
        foreach (var (unit, labels) in ((double, string)[])[(6000, "0:00.00 0:00.01 0:00.02 0:00.03"), (900, "0:00.00 0:00.02 0:00.04 0:00.06"), (400, "0:00.00 0:00.05 0:00.10 0:00.15"), (130, "0:00.00 0:00.15 0:01.00 0:01.15"), (33, "0:00 0:02 0:04 0:06"), (13, "0:00 0:05 0:10 0:15"), (2.5, "0:00 0:30 1:00 1:30"), (0.1, "0:00 15:00 30:00 45:00")])
        {
            Look(ruler.Sight, 0, unit);
            Check.Same(Labels(ruler), labels, $"at {unit} to a second");
        }
        // Each second has a line, whatever its frames can be divided by.
        foreach (var rate in (float[])[1, 7, 23.976f, 24, 25, 29.97f, 30, 50, 60, 120, 240])
        {
            ruler.Rate = rate;
            for (var unit = 0.01; unit < 40000; unit *= 1.37)
            {
                Look(ruler.Sight, 100, unit);
                Labels(ruler);
                var ofSecond = MathF.Round(rate);
                foreach (var line in ruler.LinesIn(600)) Check.True(Near(line.Seconds * rate, Math.Round(line.Seconds * rate), 1e-3), "each line is at a whole frame");
                if (unit > 60) Check.True(ruler.LinesIn(600).Any(line => line.Label is not null && Math.Round(line.Seconds * rate) % ofSecond == 0) || unit > 550, $"a second has a line at {unit}, {rate}");
            }
        }
        Check.True(ReferenceEquals(ruler.LinesIn(600), ruler.LinesIn(600)));
    }

    private static void RulesInSeconds()
    {
        var ruler = new TimeRuler(AxisSight.OfTime());
        foreach (var (unit, labels) in ((double, string)[])[(88, "0:00 0:01 0:02 0:03"), (130, "0:00.0 0:00.5 0:01.0 0:01.5"), (400, "0:00.0 0:00.2 0:00.4 0:00.6"), (1500, "0:00.00 0:00.05 0:00.10 0:00.15"), (40000, "0:00.000 0:00.002 0:00.004 0:00.006"), (0.012, "0:00 2:00:00 4:00:00 6:00:00")])
        {
            Look(ruler.Sight, 0, unit);
            Check.Same(Labels(ruler), labels, $"at {unit} to a second");
        }
        Look(ruler.Sight, 3600, 70);
        Check.Same(Labels(ruler), "1:00:00 1:00:02 1:00:04 1:00:06", "with hours the labels need more room");
    }

    private static void IsSeenInEveryTheme()
    {
        const float Words = 4.5f, Marks = 3f, Joins = 2f, Seen = 1.05f;
        string[] kinds = ["clip", "sprite", "sound", "switch", "timeline", "other", "of-a-plugin"];
        foreach (var id in (string[])["fluxion.dark", "fluxion.light", "fluxion.high-contrast", "fluxion.colour-safe"])
        {
            var theme = Theme.Of(id, ThemeTests.File_);
            var look = new TimeLook(new Shades(theme));
            void Holds(Color mark, Color ground, float needed, string what) => Check.True(OkLab.Contrast(mark, ground) >= needed, $"{what} in {id}: {OkLab.Contrast(mark, ground):0.00}");
            foreach (var kind in kinds)
                foreach (var isNext in (bool[])[false, true])
                    Holds(look.OnBlock, look.OfKind(kind, isNext), Words, $"the words on {kind}, next {isNext}");
            Holds(look.Wave, look.OfKind("sound"), Joins, "a sound's wave on its block");
            Holds(look.Usual, look.Ground, Words, "a key");
            Holds(look.Picked, look.Ground, Marks, "a picked key");
            Holds(look.OfKind("event"), look.Ground, Marks, "an event");
            Holds(look.Joins, look.Ground, Joins, "what joins two keys");
            Holds(look.Shades.Quiet, look.Ground, Words, "quiet words");
            // The lines are seen, and are weaker than what lies on them.
            foreach (var line in (Color[])[look.Line, look.Second]) Holds(line, look.Ground, Seen, "a line");
            Check.True(OkLab.Contrast(look.Second, look.Ground) < OkLab.Contrast(look.Joins, look.Ground), $"a second's line is weaker than what joins keys in {id}");
            foreach (var part in (Color[])[look.Shades.X, look.Shades.Y, look.Shades.Z, look.Shades.W]) Holds(part, look.Ground, Marks, "the curve of a part");
            Check.True(OkLab.Distance(look.OfKind("clip"), look.OfKind("clip", isNext: true)) > 0.03f, "two clips that touch are told apart");
        }
    }
}
