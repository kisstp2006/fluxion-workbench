// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Play;

namespace Fluxion.Editor.Api;

/// <summary>What lives in the game that runs, for the panels that show it in place of the scene's own things. Service; all of it is of the window's thread.</summary>
public interface IRunning
{
    /// <summary>The game whose things can be shown, <see cref="IPlay.Chosen"/>; null while none runs that tells of them.</summary>
    LiveGame? Game { get; }
    /// <summary>Whether the tree and the inspector show the game's things now, rather than the scene's.</summary>
    bool IsShown { get; set; }
    /// <summary>The things of the game that are picked, the main one last. What is picked in the scene meanwhile is picked here too, where the game has it.</summary>
    IReadOnlyList<LiveRow> Picked { get; }
    void Pick(IReadOnlyList<LiveRow> things);
    /// <summary>What the picked things have, to be shown and changed as those of a scene are. Each game that is played has another.</summary>
    IRunningFields Fields { get; }
    /// <summary>Something of the picked things is another.</summary>
    event Action? FieldsChanged;

    /// <summary>Shows a thing of the game by its number, also one that is in no scene.</summary>
    /// <returns>False where it is gone.</returns>
    Task<bool> ShowAsync(int world, ulong id);
    /// <summary>Picks a thing in the scene that it is of, which is opened for it. The person is told where no scene has it.</summary>
    void ShowInScene(LiveRow thing);
    /// <summary>Changes things as a person does (<see cref="LiveGame.SetAsync(ulong, string, string?)"/>), who is told where that is refused: one step of <see cref="Fields"/>.</summary>
    /// <param name="path">Empty for the things themselves, which are taken out of the game: that is no step, and nothing brings them back.</param>
    Task ChangeAsync(IReadOnlyList<LiveRow> things, string path, string? json);

    /// <summary>What a person calls a scene that the game loaded.</summary>
    /// <param name="scene">As <see cref="LiveState.Scenes"/> has it.</param>
    string NameOf(string scene);
    /// <summary>Whether the game made a thing, rather than a scene that it loaded.</summary>
    /// <param name="isInInstance">What an instance is made of stands in no scene by itself.</param>
    bool IsMade(LiveRow thing, bool isInInstance);
    /// <summary>The open scene that the game loaded and that has a thing; null where none does.</summary>
    ISceneDocument? SceneOf(LiveRow thing);

    /// <summary>Another game, another world of it, or something else is picked or shown.</summary>
    event Action? Changed;
}

/// <summary>What the picked things of the running game have. A change by hand is in the game with the next frame, and a step that is taken back in the game alone;
/// what a person did not change says nothing of its own (<see cref="IFieldOwner.Json"/>), and <see cref="IFieldOwner.Below"/> is what it was before.</summary>
public interface IRunningFields : IThingOwner, ISteps
{
    /// <summary>What the picked things are called here, the main one last: by their UUIDs, and by numbers of this run where they have none.</summary>
    IReadOnlyList<Guid> Picked { get; }
    /// <summary>Whether all that they have is known. It is soon after they were picked.</summary>
    bool IsKnown { get; }
    /// <summary>Whether the game has it no more.</summary>
    bool IsGone(Guid thing);
    string? NameOf(Guid thing);

    /// <summary>Whether what the scripts hold beside their fields is asked for: only as long as it is seen.</summary>
    bool WantsOwn { get; set; }
    /// <summary>That, by the scripts' places: names in the code, and what they hold in words. Null while it is not known.</summary>
    IReadOnlyList<IReadOnlyList<KeyValuePair<string, string>>>? OwnOf(Guid thing);

    /// <summary>The path of a field that a person wants to see among the others. Whoever shows it takes it from here.</summary>
    string? Sought { get; set; }
}
