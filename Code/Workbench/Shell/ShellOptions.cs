// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Plugins.Kernel;
using Fluxion.Rhi;
using Gamepad = Fluxion.Platform.Gamepad;

namespace Fluxion.Workbench;

public sealed record ShellOptions
{
    public required string Title { get; init; }
    /// <summary>The plugins the window is made of. The looks, keys and layouts beside the program are added to them.</summary>
    public PluginHostOptions Plugins { get; init; } = new();
    /// <summary>Where the user's settings, keys and layout are kept; null keeps none.</summary>
    public string? UserFolder { get; init; }
    /// <summary>The layout it begins with where the user has none yet, by the id of its row.</summary>
    public string Layout { get; init; } = "fluxion.build";
    /// <summary>In units: pixels at a scale of one.</summary>
    public int Width { get; init; } = 1600;
    public int Height { get; init; } = 900;
    public bool Maximized { get; init; }
    /// <summary>The pixels to a unit; 0 takes what the screen is set to.</summary>
    public float Scale { get; init; }
    /// <summary>Draws into a picture and opens no window: for tests and pictures.</summary>
    public bool Offscreen { get; init; }
    /// <summary>What the window is drawn with: the first of these that opens. Direct3D 11 compiles the shaders of things in space
    /// for minutes, which Direct3D 12 does in seconds.</summary>
    public IReadOnlyList<Backend> Backends { get; init; } = [Backend.D3D12, Backend.D3D11];
    /// <summary>With <see cref="Offscreen"/>: draws on the processor, alike on all machines.</summary>
    public bool Software { get; init; }
    /// <summary>With <see cref="Offscreen"/>: the game controllers there are (<see cref="Shell.Controllers"/>), for tests.</summary>
    public Func<Gamepad[]>? Controllers { get; init; }
    /// <summary>Is told of each place in the code that draws things of the same id, which are one to the pointer. For tests: looking for them takes time.</summary>
    public Action<string>? TellsSharedIds { get; init; }
    /// <summary>With <see cref="Offscreen"/>: no thing glides or fades, and time stands still.</summary>
    internal double? Clock { get; init; }
}
