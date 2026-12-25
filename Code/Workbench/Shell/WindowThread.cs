// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Collections.Concurrent;
using System.Reflection;
using System.Runtime.CompilerServices;
using Fluxion.Workbench.Timing;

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
    public bool Work(Action<Exception> failed, WindowTimes times)
    {
        var count = _work.Count;
        for (var left = count; left > 0 && _work.TryDequeue(out var next); left--)
        {
            using var timed = times.Of(TimedKind.Posted, NameOf(next.With as Delegate ?? next.Act));
            try { next.Act(next.With); }
            catch (Exception error) { failed(error); }
        }
        return count > 0;
    }

    /// <summary>What was made out already. Plugins' code is not held by it.</summary>
    private static readonly ConditionalWeakTable<MemberInfo, string> Names = [];

    /// <summary>The method that goes on, or whose lambda it is, as <c>OpenScenes.Open</c>: C# makes classes and names of its own of both.</summary>
    private static string NameOf(Delegate work)
    {
        // What waited for something comes back as a class made of the method, in a box of .NET's.
        var waiting = work.Target?.GetType() is { IsGenericType: true } box ? Array.Find(box.GenericTypeArguments, static type => type.IsAssignableTo(typeof(IAsyncStateMachine))) : null;
        return Names.GetValue(waiting ?? (MemberInfo)work.Method, static member =>
        {
            var owner = member.DeclaringType;
            var name = member.Name;
            while (owner is { DeclaringType: { } outer } && owner.Name.StartsWith('<'))
            {
                if (!name.StartsWith('<') || name.StartsWith("<>", StringComparison.Ordinal)) name = owner.Name;
                owner = outer;
            }
            // A method within another stands behind that one's name: <Outer>g__Inner|0_1.
            const string Within = "g__";
            if (name.IndexOf(Within, StringComparison.Ordinal) is > 0 and var inner) name = name[(inner + Within.Length)..].Split('|')[0];
            else if (name.StartsWith('<') && name.IndexOf('>') is > 1 and var end) name = name[1..end];
            return $"{owner?.Name}.{name}";
        });
    }
}
