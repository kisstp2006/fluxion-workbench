// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Play;

namespace Fluxion.Editor.Api;

/// <summary>What lives in the game that runs, for the panels that show it in place of the scene's own things. Service; all of it is of the window's thread.</summary>
public interface IRunning
{
    /// <summary>The game whose things can be shown; null while none runs that tells of them.</summary>
    LiveGame? Game { get; }
    /// <summary>Whether the tree and the inspector show the game's things now, rather than the scene's.</summary>
    bool IsShown { get; set; }
    /// <summary>The things of the game that are picked, the main one last. What is picked in the scene meanwhile is picked here too, where the game has it.</summary>
    IReadOnlyList<LiveRow> Picked { get; }
    void Pick(IReadOnlyList<LiveRow> things);

    /// <summary>Shows a thing of the game by its number, also one that is in no scene.</summary>
    /// <returns>False where it is gone.</returns>
    Task<bool> ShowAsync(int world, ulong id);
    /// <summary>Picks a thing in the scene that it is of, which is opened for it. The person is told where no scene has it.</summary>
    void ShowInScene(LiveRow thing);
    /// <summary>Changes a thing as a person does (<see cref="LiveGame.SetAsync(ulong, string, string?)"/>), who is told where that is refused.</summary>
    Task<LiveAnswer> ChangeAsync(LiveRow thing, string path, string? json);

    /// <summary>Another game, another world of it, or something else is picked or shown.</summary>
    event Action? Changed;
}
