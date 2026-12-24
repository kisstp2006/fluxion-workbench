// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Platform;

namespace Fluxion.Workbench;

public sealed partial class Shell
{
    /// <summary>Has it be as if these keys were held down, for a shell without a window that is used by a program.</summary>
    public void Hold(Mods held) => _madeUpHeld = held;
}
