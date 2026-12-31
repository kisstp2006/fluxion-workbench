// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.Editor.Api;

/// <summary>The project's game as it is in the editor at one moment, to be started by whoever asked for it.</summary>
/// <param name="ProjectFolder">Whole.</param>
/// <param name="Program">Its assembly, where the code is built already; null where it is to be built first.</param>
/// <param name="Scene">As the game names it, <c>res://…</c>; null for its first one.</param>
/// <param name="OverlayFolder">What is not saved, to be laid over the project.</param>
public sealed record ReadyGame(string ProjectFolder, string? Program, string? Scene, string OverlayFolder);

/// <summary>Gives the project's game to plugins that start it for a purpose of their own, beside the one a person plays: to make a film of it, to measure it. Service.</summary>
public interface IReadyGames
{
    /// <summary>Asks the person where the project's code was never run here, waits until the code as it is now is compiled, and writes down what is not saved.</summary>
    /// <param name="scene">The file of the scene that it is to start in, whole; null for its first one.</param>
    /// <param name="purpose">A name for a folder: each purpose has one for what is not saved, which lasts until the next game is made ready for it.</param>
    /// <returns>Null where there is no game, or its code does not compile. The person is told why.</returns>
    Task<ReadyGame?> MakeReady(string? scene, string purpose, CancellationToken stop);
}
