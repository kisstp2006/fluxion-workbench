// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.RendererCore.UI;
using Fluxion.Workbench.Interface;

namespace Fluxion.Workbench.Curves;

/// <summary>A line of a <see cref="TimeRuler"/>.</summary>
/// <param name="Place">In units of the window from the left.</param>
/// <param name="Label">Its time in words; none for a line between two that have one.</param>
public readonly record struct RulerLine(float Place, double Seconds, string? Label);

/// <summary>The ruler of a line of time. Its lines go by whole frames, by fractions of a second or by whole seconds and minutes, as near as their words have room, and each second begins on one.</summary>
public sealed class TimeRuler(AxisSight sight)
{
    /// <summary>How high it is, and how wide the head of the line at the time that is shown.</summary>
    public const float Height = 24, NowWidth = 2, NowHead = 12;
    private const float LabelsApart = 60, HourLabelsApart = 84, LinesApart = 14, WordsInset = 4, WordsSize = 11, TickHeight = 5;
    private const int SecondsOfHour = 3600, MostKeptLabels = 1000;
    private const int Thousand = 1000;

    /// <summary>Of a second, in thousandths.</summary>
    private static readonly long[] PartsOfSecond = [1, 2, 5, 10, 20, 50, 100, 200, 500];
    private static readonly long[] WholeSeconds = [1, 2, 5, 10, 15, 30, 60, 120, 300, 600, 900, 1800, SecondsOfHour, 2 * SecondsOfHour, 6 * SecondsOfHour, 12 * SecondsOfHour, 24 * SecondsOfHour];

    private readonly List<RulerLine> _lines = [];
    private (double From, double Unit, float Width, float Rate) _madeFor;
    private readonly Dictionary<(long Count, long OfSecond, bool TellsParts), string> _labels = [];
    /// <summary>The steps that the lines can have, in frames or in thousandths, and what they were made for.</summary>
    private long[] _steps = [];
    private long _stepsOfSecond;

    public AxisSight Sight => sight;

    /// <summary>The frames of a second; 0 for a ruler that tells parts of a second as a decimal number.</summary>
    public float Rate { get; set; }

    /// <summary>The lines in sight, in order. The same list is given until something is another.</summary>
    public IReadOnlyList<RulerLine> LinesIn(float width)
    {
        var wanted = (sight.From, sight.Unit, width, Rate);
        if (_madeFor == wanted) return _lines;
        _madeFor = wanted;
        _lines.Clear();
        // A count is of frames, or of thousandths of a second.
        var ofSecond = Rate > 0 ? TimeText.FramesOf(Rate) : Thousand;
        double exact = Rate > 0 ? Rate : Thousand;
        var steps = StepsOf(ofSecond);
        var room = sight.Unit / exact;
        var apart = Math.Abs(sight.At(width)) >= SecondsOfHour ? HourLabelsApart : LabelsApart;
        var step = steps.FirstOrDefault(step => step * room >= apart, steps[^1]);
        var between = steps.FirstOrDefault(part => step % part == 0 && part * room >= LinesApart, step);
        var last = (long)Math.Floor(sight.At(width) * exact);
        // The label of a line that is a little out of sight at the left still shows.
        for (var count = Before(sight.At(-apart) * exact, between); count <= last; count += between)
        {
            var seconds = count / exact;
            _lines.Add(new(sight.PlaceOf(seconds), seconds, count % step == 0 ? LabelOf(count, ofSecond, step) : null));
        }
        return _lines;

        static long Before(double count, long step) => (long)Math.Floor(count / step) * step;
    }

    /// <summary>What a frame, or the finest part there is a line for, is long: what a key is drawn to.</summary>
    public double Finest => Rate > 0 ? 1 / Rate : 0;

    private long[] StepsOf(long ofSecond)
    {
        if (_stepsOfSecond == ofSecond) return _steps;
        _stepsOfSecond = ofSecond;
        // Only what divides a second has a line at each of them.
        IEnumerable<long> parts = Rate > 0 ? Enumerable.Range(1, (int)ofSecond / 2).Select(static part => (long)part).Where(part => ofSecond % part == 0) : PartsOfSecond;
        return _steps = [.. parts, .. WholeSeconds.Select(seconds => seconds * ofSecond)];
    }

    private string LabelOf(long count, long ofSecond, long step)
    {
        var (parts, tells) = (ofSecond, step % ofSecond != 0);
        // As many digits as the step needs: "0:04.5" for halves.
        if (Rate <= 0)
            while (tells && step % 10 == 0) (step, parts, count) = (step / 10, parts / 10, count / 10);
        if (_labels.TryGetValue((count, parts, tells), out var label)) return label;
        if (_labels.Count >= MostKeptLabels) _labels.Clear();
        return _labels[(count, parts, tells)] = TimeText.OfParts(count, parts, tells);
    }

    // ---- Drawing

    public void Draw(OwnPass pass, in Box box, TimeLook look)
    {
        pass.Fill(box, look.Shades.Panel);
        pass.Cut(box);
        foreach (var line in LinesIn(box.Width))
        {
            var height = line.Label is null ? TickHeight : box.Height;
            pass.Line(new(box.X + line.Place, box.Y + box.Height - height), new(box.X + line.Place, box.Y + box.Height), 1 / pass.Scale, look.Second);
            if (line.Label is { } label) pass.Say(label, box.X + line.Place + WordsInset, box.Y + box.Height / 2, look.Shades.Quiet, WordsSize);
        }
        pass.EndCut();
    }

    /// <summary>The upright lines at the labels of the ruler, over what lies under it.</summary>
    public void DrawLines(OwnPass pass, in Box box, TimeLook look)
    {
        foreach (var line in LinesIn(box.Width))
            if (line.Label is not null && line.Place >= 0) pass.Line(new(box.X + line.Place, box.Y), new(box.X + line.Place, box.Y + box.Height), 1 / pass.Scale, look.Second);
    }

    /// <summary>The line at the time that is shown, with its head in the ruler. It is to lie over everything.</summary>
    /// <param name="box">The ruler and all that is under it.</param>
    /// <param name="hasHead">Whether the ruler is there to have one.</param>
    public void DrawNow(OwnPass pass, in Box box, double seconds, TimeLook look, bool hasHead = true)
    {
        const float HeadRound = 3, Tip = 4;
        var place = box.X + sight.PlaceOf(seconds);
        if (place < box.X - NowHead || place > box.X + box.Width + NowHead) return;
        // The line and its head have one middle, on a whole pixel.
        place = MathF.Round(place * pass.Scale) / pass.Scale;
        pass.Cut(box);
        if (hasHead)
        {
            pass.Fill(new Box { X = place - NowHead / 2, Y = box.Y, Width = NowHead, Height = NowHead - Tip }, look.Now, HeadRound);
            pass.Diamond(new(place, box.Y + NowHead - Tip - 1), NowHead - 2, look.Now);
        }
        pass.Line(new Vector2(place, box.Y), new Vector2(place, box.Y + box.Height), NowWidth, look.Now);
        pass.EndCut();
    }
}
