// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.ExceptionServices;
using Fluxion.Plugins.Kernel;

namespace Fluxion.Workbench;

/// <summary>How far some work is.</summary>
/// <param name="Part">Of the whole, from 0 to 1; less than 0 while that is not known.</param>
/// <param name="What">What is being done now, as the name of a file.</param>
public readonly record struct WorkProgress(float Part, string? What = null);

/// <summary>Work that goes on beside the window.</summary>
public sealed class WorkItem
{
    private readonly CancellationTokenSource _stop;

    internal WorkItem(string title, CancellationTokenSource stop, double began, bool canStop) => (Title, _stop, Began, CanStop) = (title, stop, began, canStop);

    public string Title { get; }
    /// <summary>Whether the person can stop it: what the rest of the program cannot do without only shows how far it is.</summary>
    public bool CanStop { get; }
    public WorkProgress Progress { get; internal set; } = new(-1);
    /// <summary>What was drawn of it.</summary>
    internal WorkProgress? Drawn { get; set; }
    /// <summary>It was asked to stop and has not ended yet.</summary>
    public bool IsStopping { get; private set; }
    internal double Began { get; }

    public void Stop()
    {
        IsStopping = true;
        _stop.Cancel();
    }
}

/// <summary>What goes on beside the window, shown in the line at its foot, where each can be stopped. Service.
/// <code>await editor.Run(Words["import"], async (progress, stop) => { …; progress.Report(new(0.5f, file)); });</code></summary>
public sealed class RunningWork
{
    /// <summary>The seconds between two frames that only show how far something is.</summary>
    private const double ShownEach = 0.1;

    private readonly Action<Action> _post;
    private readonly Action _redraw;
    private readonly Func<double> _now;
    private readonly List<WorkItem> _all = [];
    private double _shownAt = double.NegativeInfinity;

    internal RunningWork(Action<Action> post, Action redraw, Func<double> now) => (_post, _redraw, _now) = (post, redraw, now);

    /// <summary>The oldest first; on the window's thread.</summary>
    public IReadOnlyList<WorkItem> All => _all;
    public event Action? Changed;

    /// <summary>Runs work beside the window as <see cref="IEditorContext.Run"/> does, for as long as the plugin is there, and lists it until
    /// it ends. Called on the window's thread; how far it is may be told from any. What the disk refuses is no fault of the plugin, which stays: it is
    /// thrown to whoever waits for the work.</summary>
    /// <param name="canStop">Whether the person can stop it.</param>
    /// <returns>Ends as the work does: cancelled where the person stopped it.</returns>
    public async Task Run(IEditorContext editor, string title, Func<IProgress<WorkProgress>, CancellationToken, Task> work, bool canStop = true)
    {
        // It is stopped by a click that may come just after it ended, so it is not disposed; it holds nothing.
        var stop = new CancellationTokenSource();
        var item = new WorkItem(title, stop, _now(), canStop);
        _all.Add(item);
        Tell();
        ExceptionDispatchInfo? refused = null;
        try
        {
            await editor.Run(title, async ends =>
            {
                using var both = CancellationTokenSource.CreateLinkedTokenSource(ends, stop.Token);
                try { await work(new Teller(this, item), both.Token); }
                catch (Exception fault) when (fault is IOException or UnauthorizedAccessException) { refused = ExceptionDispatchInfo.Capture(fault); }
            });
            refused?.Throw();
        }
        finally
        {
            _post(() =>
            {
                _all.Remove(item);
                Tell();
            });
        }
    }

    private void Tell()
    {
        Changed.Tell();
        _redraw();
    }

    private sealed class Teller(RunningWork all, WorkItem item) : IProgress<WorkProgress>
    {
        public void Report(WorkProgress value)
        {
            item.Progress = value;
            lock (all)
            {
                if (all._now() - all._shownAt < ShownEach) return;
                all._shownAt = all._now();
            }
            all._redraw();
        }
    }
}

public static class RunningWorkOfPlugins
{
    /// <summary>Runs long work beside the window that says how far it is: it is listed in the line at the window's foot, where the person can
    /// stop it, unless <paramref name="canStop"/> is false. It is cancelled when the plugin goes.</summary>
    public static Task Run(this IEditorContext editor, string title, Func<IProgress<WorkProgress>, CancellationToken, Task> work, bool canStop = true) =>
        editor.Service<RunningWork>().Run(editor, title, work, canStop);
}
