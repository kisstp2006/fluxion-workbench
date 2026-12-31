// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Plugins.Kernel;
using Fluxion.Workbench.Interface;
using Fluxion.Play;

namespace Fluxion.Editor.Api;

public enum Severity { Note, Warning, Fault }

public static class Severities
{
    /// <summary>How grave it is what a game says.</summary>
    public static Severity Severity(this PlayLevel level) => level switch
    {
        PlayLevel.Error => Api.Severity.Fault,
        PlayLevel.SeriousWarning or PlayLevel.Warning => Api.Severity.Warning,
        _ => Api.Severity.Note,
    };
}

/// <summary>A place in a text file, line and column from 1; 0 where they are not known.</summary>
public readonly record struct TextPlace(string File, int Line = 0, int Column = 0);

/// <summary>Something that is wrong now, and leads to where it is.</summary>
public sealed record Problem(Severity Severity, string Message)
{
    public TextPlace? Place { get; init; }
    /// <summary>The scene and the entity it is about.</summary>
    public string? Scene { get; init; }
    public Guid? Entity { get; init; }
    /// <summary>What can be done about it, as a button beside it.</summary>
    public string? RepairTitle { get; init; }
    public Action? Repair { get; init; }
    /// <summary>Where a person has to choose what is done: what there is to choose from, asked when the button is pressed.</summary>
    public Func<IReadOnlyList<MenuItem>>? Repairs { get; init; }
}

/// <summary>All that is wrong now, whoever found it. Service; it may be used on any thread. A plugin that finds problems says them by a <see cref="ProblemTeller"/>.</summary>
public interface IProblems
{
    IReadOnlyList<Problem> All { get; }

    /// <summary>Says what is wrong by one finder's eyes, in place of what it said before; nothing, when all is well.</summary>
    /// <param name="finder">Who says it, as <c>fluxion.scene/levels/one.json</c>: it begins with the id of the plugin, and what that
    /// found is forgotten once it is switched off.</param>
    void Set(string finder, params IReadOnlyList<Problem> problems);

    event Action? Changed;
}

/// <summary>A line of the output: of the game, the compiler or the editor itself.</summary>
/// <param name="From">Who says it, to filter by.</param>
public sealed record OutputLine(DateTime Time, Severity Severity, string From, string Text)
{
    public TextPlace? Place { get; init; }
    /// <summary>What it is about, as a thing of the game: its name stands behind the words and leads there.</summary>
    public OutputLink? About { get; init; }
    /// <summary>What belongs to it and is shown when it is opened, as where it was called from.</summary>
    public string? More { get; init; }
    /// <summary>How many groups of its speaker's lines it stands in: those of a group come in one row of the output, under its first.</summary>
    public int Depth { get; init; }
}

/// <param name="Open">Goes to what it leads to, on the window's thread.</param>
public sealed record OutputLink(string Title, Action Open);

/// <summary>What is said while something runs, in order. Service; it may be used on any thread.</summary>
public interface IOutput
{
    /// <summary>The newest lines last; the oldest go when there are many.</summary>
    IReadOnlyList<OutputLine> Lines { get; }
    void Write(OutputLine line);
    void Clear();
    event Action? Changed;
}

public enum PlayPhase { Stopped, Building, Running, Paused }

/// <summary>What is played.</summary>
/// <param name="Scene">A scene in place of the project's first one.</param>
/// <param name="From">Where the player begins: on what they stand, and which way they look. Null for where the scene has them.</param>
/// <param name="IsHeld">It stands still once its first frame is drawn.</param>
public sealed record PlayRequest(string? Scene = null, ViewPlace? From = null, bool IsHeld = false);

/// <summary>On any class of a plugin: a component that only what a person steers has. Where nothing of a scene is said to be the player, the one
/// thing with such a component is taken for it when the game is played from a place in the view.
/// <code>[SteeredPart("walker", "CharacterBody3D")]</code></summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false, AllowMultiple = true)]
public sealed class SteeredPartAttribute(string id, string component) : RowAttribute(id)
{
    public string Component { get; } = component;
}

/// <summary>On any class of a plugin: a game that can be started beside those of the players, as a server that they join. A person chooses whether it is.
/// <code>[PlayRole("server", "--headless --serve")]</code>
/// A project can say the same of itself, in its <c>project.fluxion</c>:
/// <code>"play": { "roles": [{ "name": "Server", "arguments": ["--headless", "--serve"] }] }</code></summary>
/// <param name="arguments">What it is started with, with a space between them.</param>
[AttributeUsage(AttributeTargets.Class, Inherited = false, AllowMultiple = true)]
public sealed class PlayRoleAttribute(string id, string arguments) : RowAttribute(id)
{
    public string Arguments { get; } = arguments;
}

/// <summary>Where a played game is seen, if not in a window of its own. Service; there is none where no plugin shows games.</summary>
public interface IGameScreen
{
    /// <summary>Asked as a game is started: the graphics card it is to draw on, by its LUID, so that its picture can be shown here from its first frame on.
    /// Its own window does not come up then. Null for a game that is to have that.</summary>
    ulong? CardForGame();

    /// <summary>Whether it is told beside a game how that fares, and need not be told elsewhere.</summary>
    bool TellsFigures => false;

    /// <summary>What the mouse and the keys do in the game's picture now, for the foot of the window, but for those of commands that count wherever the game is seen.</summary>
    IReadOnlyList<(string Keys, string Does)> Hints => [];
}

/// <summary>The game in its own process: one, or as many as there are players, to try how they play together. Service.</summary>
public interface IPlay
{
    /// <summary>How they stand together: being built until the first of them runs, and paused only while all of them are.</summary>
    PlayPhase Phase { get; }
    /// <summary>The game was started by the person's own editor for code, to be debugged there, and not by <see cref="Start"/>.</summary>
    bool IsFromCodeEditor => false;
    /// <summary>Builds and starts the game with what is not saved yet. What is wrong goes to the output and the problems.</summary>
    void Start(PlayRequest what);
    /// <param name="only">One of <see cref="Games"/>; null for all of them, here as in what follows.</param>
    void Stop(IPlayedGame? only = null);
    bool CanPause { get; }
    void Pause(bool on, IPlayedGame? only = null);
    /// <summary>Has those that are held go on for one frame.</summary>
    void OneFrame(IPlayedGame? only = null);
    /// <summary>How many times as fast as it is made to go <see cref="Chosen"/> goes; 1 for each game that is begun. The game itself notices nothing of it.</summary>
    double Speed => 1;
    /// <param name="speed">Above nought.</param>
    void SetSpeed(double speed, IPlayedGame? only = null) { }
    /// <summary>The games that run now, one for each player. What lives in one is seen and changed by its <see cref="IPlayedGame.Live"/>, whose
    /// events come from another thread.</summary>
    IReadOnlyList<IPlayedGame> Games => [];
    /// <summary>The one whose things, values and figures are shown: the first, until a person chooses another. Null while none runs.</summary>
    IPlayedGame? Chosen { get => Games is [var first, ..] ? first : null; set { } }
    /// <summary>What a person calls one of them: "Player 2", or its role.</summary>
    string NameOf(IPlayedGame game) => "";
    PlayPhase PhaseOf(IPlayedGame game) => Phase;
    /// <summary>It is played, held, or ended; another game came, left or was chosen; or one says otherwise how it stands (<see cref="LiveGame.State"/>).</summary>
    event Action? Changed;
    /// <summary>A running game has read files again that are others now, saved or not: those that it could, by their paths in the game, and those that it could not.</summary>
    event Action<IPlayedGame, LiveFiles>? FilesRead { add { } remove { } }
}
