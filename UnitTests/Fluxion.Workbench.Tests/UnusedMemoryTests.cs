// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.CompilerServices;

namespace Fluxion.Workbench.Tests;

/// <summary>What a resting window gives back to the system.</summary>
static class UnusedMemoryTests
{
    private const long Megabyte = 1 << 20;

    public static void Run()
    {
        var unused = new UnusedMemory();
        unused.GiveBack();
        Check.True(!unused.IsWorthIt, "right after nothing is worth it");
        var before = Held();
        Use(48);
        Check.True(unused.IsWorthIt, "after much work it is");
        var between = Held();
        unused.GiveBack();
        var after = Held();
        Check.True(!unused.IsWorthIt && between - before >= 40 * Megabyte && after - before < 8 * Megabyte,
            $"and it goes back to the system: {before / Megabyte} MB, {between / Megabyte} with the work, {after / Megabyte} after");
    }

    /// <summary>Not into the test itself, which would hold on to the last of it.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void Use(int megabytes)
    {
        var used = new byte[megabytes][];
        for (var at = 0; at < used.Length; at++) used[at] = new byte[Megabyte];
        GC.Collect();
        GC.KeepAlive(used);
    }

    private static long Held()
    {
        // As the last collection found it.
        return GC.GetGCMemoryInfo(GCKind.Any).TotalCommittedBytes;
    }
}
