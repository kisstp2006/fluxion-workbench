// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.Workbench;

/// <summary>What the program let go of, given back to the system while nobody uses the window: the runtime would keep it, however much a closed scene or a long
/// afternoon of work left. It stops everything for about a tenth of a second, so it waits until nothing has happened for a while.</summary>
internal sealed class UnusedMemory
{
    /// <summary>How long nothing is to have happened, in milliseconds.</summary>
    public const int RestsAfter = 10_000;
    /// <summary>What is to have been asked for since the last time, in bytes, for it to be worth the while.</summary>
    private const long WorthIt = 32 << 20;

    private long _askedForBefore;

    /// <summary>Whether there may be enough to give back.</summary>
    public bool IsWorthIt => GC.GetTotalAllocatedBytes() - _askedForBefore >= WorthIt;

    public void GiveBack()
    {
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
        _askedForBefore = GC.GetTotalAllocatedBytes();
    }
}
