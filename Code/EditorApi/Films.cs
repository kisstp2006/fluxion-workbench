// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Plugins.Kernel;

namespace Fluxion.Editor.Api;

/// <summary>A stretch of a scene's time that can be saved as a film, as a timeline that is played in it. Whoever has such a thing offers it with <see cref="IFilms.Open"/>.</summary>
/// <param name="Name">What the film is called until a person calls it otherwise.</param>
/// <param name="Scene">The scene's file, whole.</param>
/// <param name="Length">In seconds.</param>
public sealed record FilmScript(string Name, string Scene, double Length)
{
    /// <summary>What it is of, as the file of a timeline: the same one has the same page.</summary>
    public string Of { get; init; } = Scene;
    /// <summary>How many seconds the scene has run when it begins, for one that is a part of something longer.</summary>
    public double Start { get; init; }
    /// <summary>The pictures of a second that it was made for.</summary>
    public double Rate { get; init; } = 24;
    /// <summary>Which camera is seen when; none where nothing says so.</summary>
    public IReadOnlyList<FilmShot> Shots { get; init; } = [];
    /// <summary>Times with a name, between which a part of it can be saved.</summary>
    public IReadOnlyList<FilmMark> Marks { get; init; } = [];
    /// <summary>Commands for the game's console that have it begin, given before the first picture.</summary>
    public IReadOnlyList<string> Begin { get; init; } = [];
}

/// <param name="Name">Of what is seen, as the camera's.</param>
public readonly record struct FilmShot(string Name, double From, double To);

public readonly record struct FilmMark(string Name, double Time);

/// <summary>Has films made by the project's own game, in a process of its own. Service; there is none where no plugin does so.</summary>
public interface IFilms
{
    /// <summary>Shows the page on which a person says how the film is to be, and has it made.</summary>
    void Open(FilmScript script);
}

/// <summary>The settings of quality that the pictures of the project's game can be drawn with, by their names. Service; there is none for a game without such.</summary>
public interface IFilmQualities
{
    IReadOnlyList<string> Names { get; }
}

/// <summary>On any class of a plugin: how films can be made, all at once.
/// <code>[FilmPreset("draft", Steps = 1, Shutter = 180, Quality = "low")]</code></summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false, AllowMultiple = true)]
public sealed class FilmPresetAttribute(string id) : RowAttribute(id)
{
    /// <summary>How many times the game goes on for each picture.</summary>
    public int Steps { get; set; } = 1;
    /// <summary>For how much of a picture's time the shutter is open, in degrees: 360 is all of it.</summary>
    public double Shutter { get; set; } = 180;
    /// <summary>One of <see cref="IFilmQualities"/>; empty for what the project itself says.</summary>
    public string Quality { get; set; } = "";
}

/// <summary>On any class of a plugin: a size that films often have.</summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false, AllowMultiple = true)]
public sealed class FilmSizeAttribute(string id, int width, int height) : RowAttribute(id)
{
    public int Width { get; } = width;
    public int Height { get; } = height;
}
