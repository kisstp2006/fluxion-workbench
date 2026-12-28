// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics;
using System.Runtime;
using Fluxion.Plugins.Kernel;
using Fluxion.Workbench.Commands;

namespace Fluxion.Workbench.Timing;

/// <summary>What kind of thing took time: by it a part is named and looked up.</summary>
public enum TimedKind
{
    /// <summary>Something the window does itself, whose word is <c>fluxion.time.</c> and its id.</summary>
    Window,
    /// <summary>The drawing of a panel, by the id of its row.</summary>
    Panel,
    /// <summary>A command that was done, by its id.</summary>
    Command,
    /// <summary>The code of a plugin that was loaded and started, or something that was made of one of its rows, by that id.</summary>
    Plugin,
    /// <summary>What goes on in the window's thread after something was waited for, or was handed to it by another, by the method in the code.</summary>
    Posted,
    /// <summary>What a panel draws by itself with an <see cref="Interface.IOwnDrawing"/>, by the id of the panel's row.</summary>
    Own,
    /// <summary>Something within any of these, which whoever does it gave a name: a word of theirs is said for it.</summary>
    Inner,
}

/// <summary>What one part of the window's work took in a frame, without the parts that were within it.</summary>
/// <param name="Times">How often it was done, as a panel once in each pass.</param>
/// <param name="Bytes">What it had the memory give it.</param>
/// <param name="AskedAgain">How often it had the frame laid out once more.</param>
public readonly record struct TimedPart(TimedKind Kind, string Id, double Seconds, int Times, long Bytes, int AskedAgain);

/// <summary>One frame of the window with all that was done for it since the one before, as the command that led to it.</summary>
public sealed class FrameTime
{
    internal readonly List<TimedPart> Taken = [];

    public long Number { get; internal set; }
    /// <summary>All of the work: how long the window could answer nothing else. Waiting for the screen is not in it.</summary>
    public double Seconds { get; internal set; }
    /// <summary>What the graphics card and the screen had it wait at the end.</summary>
    public double Waited { get; internal set; }
    /// <summary>How often the window was laid out until nothing in it changed any more; 0 where it was drawn again as it was.</summary>
    public int Passes { get; internal set; }
    public long Bytes { get; internal set; }
    /// <summary>How long memory was tidied up meanwhile, by all threads together with this one.</summary>
    public double Tidying { get; internal set; }
    /// <summary>What .NET took to make this thread's code runnable, and of how many methods.</summary>
    public double Compiling { get; internal set; }
    public long Compiled { get; internal set; }
    /// <summary>The longest first, once the frame is over.</summary>
    public IReadOnlyList<TimedPart> Parts => Taken;

    /// <summary>The same as it is now, with the longest part first: the last frames are written over by new ones after a while, and a sum goes on.</summary>
    public FrameTime Copy()
    {
        var copy = new FrameTime();
        copy.Take(this);
        copy.Sort();
        return copy;
    }

    internal void Take(FrameTime other)
    {
        (Number, Seconds, Waited, Passes, Bytes, Tidying, Compiling, Compiled) = (other.Number, other.Seconds, other.Waited, other.Passes, other.Bytes, other.Tidying, other.Compiling, other.Compiled);
        Taken.Clear();
        Taken.AddRange(other.Taken);
    }

    internal void Add(FrameTime other)
    {
        Number = other.Number;
        (Seconds, Waited, Passes) = (Seconds + other.Seconds, Waited + other.Waited, Passes + other.Passes);
        (Bytes, Tidying, Compiling, Compiled) = (Bytes + other.Bytes, Tidying + other.Tidying, Compiling + other.Compiling, Compiled + other.Compiled);
        foreach (var part in other.Taken) Add(part);
    }

    internal void Add(in TimedPart part)
    {
        var at = Find(part.Kind, part.Id);
        var before = Taken[at];
        Taken[at] = before with { Seconds = before.Seconds + part.Seconds, Times = before.Times + part.Times, Bytes = before.Bytes + part.Bytes, AskedAgain = before.AskedAgain + part.AskedAgain };
    }

    /// <summary>Where a part stands in the list, which has a few dozen: it is put there where it is new.</summary>
    internal int Find(TimedKind kind, string id)
    {
        for (var at = 0; at < Taken.Count; at++)
            if (Taken[at].Kind == kind && Taken[at].Id == id) return at;
        Taken.Add(new(kind, id, 0, 0, 0, 0));
        return Taken.Count - 1;
    }

    internal void Clear()
    {
        (Seconds, Waited, Passes, Bytes, Tidying, Compiling, Compiled) = (0, 0, 0, 0, 0, 0, 0);
        Taken.Clear();
    }

    internal void Sort() => Taken.Sort(static (one, other) => other.Seconds.CompareTo(one.Seconds));
}

/// <summary>Who takes the time of the window's thread, frame by frame: each moment of its work counts for the innermost part that is
/// open, so the parts add up to the whole. It is always on, as it costs a few millionths of a second in a frame.
/// <code>using (Shell.Times.Of("fluxion.maps.paths")) FindPaths();</code></summary>
public sealed class WindowTimes
{
    /// <summary>How many of the last frames are kept.</summary>
    public const int Kept = 240;
    /// <summary>The parts of the window's own work.</summary>
    internal const string Runtime = "runtime", Opening = "opening", Device = "device", InterfaceDrawing = "interface", Rows = "rows", Settings = "settings", Window = "window", Title = "title", Foot = "foot", Over = "over", Tabs = "tabs",
        Laying = "laying", Drawing = "drawing", Events = "events", Keeping = "keeping";

    private readonly int _thread = Environment.CurrentManagedThreadId;
    private readonly FrameTime[] _frames = [.. Enumerable.Range(0, Kept).Select(_ => new FrameTime())];
    /// <summary>What is open, by its place in the list of the frame that is being counted.</summary>
    private readonly Stack<int> _open = [];
    private FrameTime _now;
    private long _since, _bytesSince, _compiledBefore;
    private TimeSpan _tidiedBefore, _compilingBefore;

    internal WindowTimes()
    {
        _now = _frames[0];
        (_tidiedBefore, _compilingBefore, _compiledBefore) = (TimeSpan.Zero, TimeSpan.Zero, 0);
        // What came before there was anybody to look at the clock: .NET itself, and the program's first steps.
        _now.Add(new TimedPart(TimedKind.Window, Runtime, SinceStart, 1, GC.GetAllocatedBytesForCurrentThread(), 0));
    }

    /// <summary>In seconds since the program was started: when a window was there to be seen, and when it showed its first picture. 0 for one that
    /// is never shown.</summary>
    public double Seen { get; private set; }
    public double Pictured { get; private set; }

    internal void SeeWindow() => Seen = Seen > 0 ? Seen : SinceStart;
    internal void SeePicture() => Pictured = SinceStart;

    private static double SinceStart
    {
        get
        {
            using var program = Process.GetCurrentProcess();
            return (DateTime.Now - program.StartTime).TotalSeconds;
        }
    }

    /// <summary>How many frames there were.</summary>
    public long Count { get; private set; }

    /// <summary>One of the last frames, 0 the newest: null where there were not that many.</summary>
    public FrameTime? Last(int before = 0) => before < Math.Min(Count, Kept - 1) ? _frames[(int)((Count - 1 - before) % Kept)] : null;

    /// <summary>All until the first picture of the window, from the moment that the program was started.</summary>
    public FrameTime Start { get; } = new();
    /// <summary>The longest frame after the first one, or since <see cref="Forget"/>.</summary>
    public FrameTime Longest { get; } = new();
    /// <summary>All frames together after the first one, or since <see cref="Forget"/>, and how many those were.</summary>
    public FrameTime Sum { get; } = new();
    public int Summed { get; private set; }

    /// <summary>Begins to look for the longest frame anew.</summary>
    public void Forget()
    {
        Longest.Clear();
        Sum.Clear();
        Summed = 0;
    }

    /// <summary>Counts the time until what is returned is disposed for something within a panel or a command: it is shown by the word of that id.</summary>
    public Timed Of(string id) => Of(TimedKind.Inner, id);

    public Timed Of(TimedKind kind, string id)
    {
        if (Environment.CurrentManagedThreadId != _thread) return default;
        Charge();
        var at = _now.Find(kind, id);
        _now.Taken[at] = _now.Taken[at] with { Times = _now.Taken[at].Times + 1 };
        _open.Push(at);
        return new(this);
    }

    /// <summary>What time it counts until it is disposed.</summary>
    public readonly ref struct Timed
    {
        private readonly WindowTimes? _times;
        internal Timed(WindowTimes times) => _times = times;
        public void Dispose() => _times?.Close();
    }

    private void Close()
    {
        Charge();
        _open.Pop();
    }

    /// <summary>Counts what went by for what is open. Nothing is open while the window sleeps.</summary>
    private void Charge()
    {
        var (now, bytes) = (Stopwatch.GetTimestamp(), GC.GetAllocatedBytesForCurrentThread());
        if (_open.TryPeek(out var at))
            _now.Taken[at] = _now.Taken[at] with { Seconds = _now.Taken[at].Seconds + Stopwatch.GetElapsedTime(_since, now).TotalSeconds, Bytes = _now.Taken[at].Bytes + bytes - _bytesSince };
        (_since, _bytesSince) = (now, bytes);
    }

    /// <summary>What is open has the frame laid out once more.</summary>
    internal void AsksAgain()
    {
        if (_open.TryPeek(out var at)) _now.Taken[at] = _now.Taken[at] with { AskedAgain = _now.Taken[at].AskedAgain + 1 };
    }

    internal void Pass() => _now.Passes++;

    /// <summary>In seconds.</summary>
    private const double LeastUndrawn = 0.001;

    /// <summary>What was only waited for within what is open does not count as work.</summary>
    internal void Waits(double seconds)
    {
        if (!_open.TryPeek(out var at)) return;
        _now.Taken[at] = _now.Taken[at] with { Seconds = _now.Taken[at].Seconds - seconds };
        _now.Waited += seconds;
    }

    /// <summary>The frame is over, and what comes from now on counts for the next one.</summary>
    /// <param name="isDrawn">False after work that nobody wanted a frame for: it counts as one where it was long enough to be felt.</param>
    internal void EndFrame(bool isDrawn)
    {
        if (!isDrawn && (Count == 0 || _now.Taken.Count == 0 || _open.Count > 0)) return;
        if (!isDrawn && _now.Taken.Sum(static part => part.Seconds) < LeastUndrawn)
        {
            _now.Clear();
            return;
        }
        Charge();
        var (tidied, compiling, compiled) = (GC.GetTotalPauseDuration(), JitInfo.GetCompilationTime(currentThread: true), JitInfo.GetCompiledMethodCount(currentThread: true));
        (_now.Tidying, _now.Compiling, _now.Compiled) = ((tidied - _tidiedBefore).TotalSeconds, (compiling - _compilingBefore).TotalSeconds, compiled - _compiledBefore);
        (_tidiedBefore, _compilingBefore, _compiledBefore) = (tidied, compiling, compiled);
        _now.Number = Count;
        foreach (var part in _now.Taken) (_now.Seconds, _now.Bytes) = (_now.Seconds + part.Seconds, _now.Bytes + part.Bytes);
        // What is still open around the frame goes on in the next one, by its new place there.
        (TimedKind Kind, string Id)[] around = _open.Count == 0 ? [] : [.. _open.Reverse().Select(at => (_now.Taken[at].Kind, _now.Taken[at].Id))];
        _open.Clear();
        _now.Sort();
        if (Count == 0) Start.Take(_now);
        else
        {
            if (_now.Seconds > Longest.Seconds) Longest.Take(_now);
            Sum.Add(_now);
            Summed++;
        }
        Count++;
        _now = _frames[Count % Kept];
        _now.Clear();
        foreach (var (kind, id) in around) _open.Push(_now.Find(kind, id));
    }

    /// <summary>Counts for a plugin, from wherever its code is loaded.</summary>
    internal sealed class ForPlugin : IDisposable
    {
        private readonly WindowTimes? _times;

        public ForPlugin(WindowTimes times, string id)
        {
            if (Environment.CurrentManagedThreadId != times._thread) return;
            _times = times;
            _ = times.Of(TimedKind.Plugin, id);
        }

        public void Dispose() => _times?.Close();
    }

    /// <summary>What a part is called in the person's language.</summary>
    public static string TitleOf(in TimedPart part, Shell shell)
    {
        var (words, id) = (shell.Words, part.Id);
        return part.Kind switch
        {
            TimedKind.Window => words["fluxion.time." + id],
            TimedKind.Command => shell.Commands.Find(id)?.Title ?? id,
            TimedKind.Posted => id,
            TimedKind.Own => words.Say("fluxion.time.own", ("panel", words.Find(id + ".title") ?? id)),
            _ => words.Find(id + ".title") ?? words.Find(id) ?? id,
        };
    }

    /// <summary>A frame or a sum of them as text, a line for each part that took more than a little, for a file or for who drives the program from outside.</summary>
    /// <param name="least">In seconds: what took less is left out, and told of together.</param>
    public static string Written(FrameTime frame, double least = 0.0005)
    {
        const double Thousand = 1000, Kilobyte = 1024;
        var text = new System.Text.StringBuilder();
        text.Append(FormattableString.Invariant($"{frame.Seconds * Thousand:0.0} ms, {frame.Passes} times laid out, {frame.Bytes / Kilobyte:0} KB asked for, {frame.Waited * Thousand:0.0} ms waited for the screen, "));
        text.Append(FormattableString.Invariant($"{frame.Compiling * Thousand:0.0} ms compiling {frame.Compiled} methods, {frame.Tidying * Thousand:0.0} ms tidying memory"));
        var rest = 0.0;
        foreach (var part in frame.Parts)
        {
            if (part.Seconds < least && part.AskedAgain == 0)
            {
                rest += part.Seconds;
                continue;
            }
            text.Append(FormattableString.Invariant($"\n  {part.Seconds * Thousand,8:0.00} ms  {part.Kind.ToString().ToLowerInvariant(),-7} {part.Id}  x{part.Times}, {part.Bytes / Kilobyte:0} KB"));
            if (part.AskedAgain > 0) text.Append(FormattableString.Invariant($", asked {part.AskedAgain} times to be laid out again"));
        }
        if (rest > 0) text.Append(FormattableString.Invariant($"\n  {rest * Thousand,8:0.00} ms  all that took less"));
        return text.ToString();
    }
}
