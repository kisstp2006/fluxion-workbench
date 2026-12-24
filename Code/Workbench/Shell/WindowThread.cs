// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Collections.Concurrent;

namespace Fluxion.Workbench;

/// <summary>Hands work from any thread to the window's, which does it before its next frame.</summary>
internal sealed class WindowThread(Action wake) : SynchronizationContext
{
    private readonly ConcurrentQueue<(SendOrPostCallback Act, object? With)> _work = [];
    private readonly int _thread = Environment.CurrentManagedThreadId;

    public bool HasWork => !_work.IsEmpty;

    public override void Post(SendOrPostCallback act, object? with)
    {
        _work.Enqueue((act, with));
        wake();
    }

    public override void Send(SendOrPostCallback act, object? with)
    {
        if (Environment.CurrentManagedThreadId == _thread)
        {
            act(with);
            return;
        }
        using var done = new ManualResetEventSlim();
        Exception? fault = null;
        Post(_ =>
        {
            try { act(with); }
            catch (Exception error) { fault = error; }
            finally { done.Set(); }
        }, null);
        done.Wait();
        if (fault is not null) throw new InvalidOperationException("The window's thread failed at what it was sent", fault);
    }

    public override SynchronizationContext CreateCopy() => this;

    /// <summary>Does what was there when it was called; what that adds comes next time, so that the window stays alive.</summary>
    /// <param name="failed">Told of what was thrown.</param>
    /// <returns>Whether there was anything.</returns>
    public bool Work(Action<Exception> failed)
    {
        var count = _work.Count;
        for (var left = count; left > 0 && _work.TryDequeue(out var next); left--)
            try { next.Act(next.With); }
            catch (Exception error) { failed(error); }
        return count > 0;
    }
}
