// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text.Json;
using Fluxion.Plugins.Kernel;

namespace Fluxion.Editor.Api;

/// <summary>On any class of the plugin, or on a card: a lesson, which a person does step by step in a project of its own. Its name is the row's title, and what is made in it the row's tip.
/// The titles and texts of its steps are words of the plugin: <c>dialogue.step.place</c> and <c>dialogue.step.place.how</c> for the step <c>place</c> of the lesson <c>dialogue</c>.
/// <code>[Lesson("dialogue", "lessons/dialogue.json", Order = 10)]</code></summary>
/// <param name="file">Its steps, a path beside the card.
/// <code>
/// {
///   "fluxion_lesson": 1,
///   "minutes": 8,
///   "template": "balloon",
///   "steps": [
///     { "id": "place", "point": "fluxion.files.files#Assets/Balloon.png",
///       "until": { "object": { "Sprite/texture": "asset:Assets/Balloon.png" } },
///       "do": [ { "add": { "name": "Balloon", "Sprite": { "texture": "asset:Assets/Balloon.png" } } } ] }
///   ]
/// }
/// </code>
/// <c>template</c> is a folder beside the file with what the lesson's project is made of, as that of a <see cref="StarterAttribute"/>. A step is done once all of its <c>until</c> is so,
/// whichever way the person did it: each key is an <see cref="ILessonCheck"/>. <c>do</c> does it for them: each key is an <see cref="ILessonAct"/>. <c>point</c> is what the window
/// shows them where to do it (<see cref="Workbench.Shell.PointedAt"/>).</param>
[AttributeUsage(AttributeTargets.Class, Inherited = false, AllowMultiple = true)]
public sealed class LessonAttribute(string id, string file) : RowAttribute(id)
{
    public string File { get; } = file;
    /// <summary>The whole id of the <see cref="GameKindAttribute"/> it suits, for whoever begins with a lesson at the first start; left out for one that suits all.</summary>
    public string? Suits { get; set; }
}

/// <summary>On an <see cref="ILessonCheck"/>: something a step of a lesson can wait for. A lesson of another plugin names it by its whole id, <c>acme.dialogue.check-talked</c>.
/// <code>[LessonCheck("check-playing")] public sealed class IsPlaying(IPlay play) : ILessonCheck { … }</code></summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class LessonCheckAttribute(string id) : RowAttribute(id);

public interface ILessonCheck
{
    /// <summary>Whether it is so now. It is asked a few times a second on the window's thread, so it takes no time.</summary>
    /// <param name="what">What the lesson says behind the check's name.</param>
    bool IsSo(JsonElement what);
}

/// <summary>On an <see cref="ILessonAct"/>: something a step of a lesson can do for the person. A lesson of another plugin names it by its whole id, <c>acme.dialogue.act-talk</c>.
/// <code>[LessonAct("act-select")] public sealed class Select(…) : ILessonAct { … }</code></summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class LessonActAttribute(string id) : RowAttribute(id);

public interface ILessonAct
{
    /// <param name="what">What the lesson says behind the act's name.</param>
    /// <param name="folder">The lesson's own, where its files are.</param>
    Task Do(JsonElement what, string folder);
}
