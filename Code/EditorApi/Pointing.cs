// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Plugins.Scripting;

namespace Fluxion.Editor.Api;

/// <summary>Asks a person to click on a thing of a scene, in a view or in the tree, as to link a door to a switch. What is picked
/// stays as it is. Service.
/// <code>pointing.Ask(scene, "Door", thing => scene.Json(thing, "SpotLight3D") is not null, thing => row.Set($"\"{thing}\"", "Change the door"));</code></summary>
public interface IPointing
{
    /// <summary>The scene in which something is to be pointed at; null while nothing is asked for.</summary>
    ISceneDocument? Scene { get; }
    /// <summary>What the thing is for, as the name of the field.</summary>
    string? Asks { get; }

    /// <summary>Asks for a thing. What was asked for before is no longer wanted.</summary>
    /// <param name="fits">Which things can be pointed at; all where it is left out. Things inside instances are asked about too.</param>
    /// <param name="pointed">Is given the thing, once.</param>
    void Ask(ISceneDocument scene, string asks, Func<Guid, bool>? fits, Action<Guid> pointed);

    /// <summary>Whether a thing can be pointed at now, to be marked under the pointer.</summary>
    bool Fits(ISceneDocument scene, Guid thing);

    /// <summary>Offers what a click met, before anything is picked by it. The first that fits is taken; where none does, it goes on
    /// asking, as after a click on nothing.</summary>
    /// <param name="met">The things under the pointer, the most wanted first.</param>
    /// <returns>Whether the click was for this: the selection is then to stay as it is.</returns>
    bool Take(ISceneDocument scene, IReadOnlyList<Guid> met);

    /// <summary>Asks no more, as after Esc.</summary>
    /// <returns>Whether something was asked for.</returns>
    bool Stop();

    event Action? Changed;
}

/// <summary>A place that names a thing.</summary>
/// <param name="Entity">The thing whose field it is.</param>
/// <param name="Path">The field, as <c>scripts/0/Target</c>.</param>
public readonly record struct LinkUse(Guid Entity, string Path);

/// <summary>A place in the project's code that names a thing.</summary>
/// <param name="File">For people, <c>Night.cs</c>.</param>
public readonly record struct CodeUse(string File, TextPlace Place);

/// <summary>Knows which things of a scene are linked to which. Service.</summary>
public interface ILinks
{
    /// <summary>The fields that name a thing, as far as they are known: they are looked for beside the window.</summary>
    IReadOnlyList<LinkUse> UsesOf(ISceneDocument scene, Guid thing);

    /// <summary>Where the project's code looks for a thing by its name, as with <c>World.FindPath("Post/Lamp")</c>.</summary>
    IReadOnlyList<CodeUse> CodeUsesOf(ISceneDocument scene, Guid thing) => [];
    event Action? Changed;
}

/// <summary>What a field asks of the thing it names.</summary>
public static class LinkedParts
{
    /// <summary>The key of a thing that lists what its messages have called (<see cref="Core.Scenes.SceneConnections"/>).</summary>
    public const string Connections = "connections";

    /// <summary>The component or script a thing must have for the field to name it, as a <c>Component&lt;Timer&gt;</c> in code; null where
    /// any thing will do.</summary>
    public static string? PartFor(FieldDescription field) => field.Hints.GetValueOrDefault("pointsAt");

    extension(ISceneDocument scene)
    {
        /// <summary>Whether a thing has a component or script, one inside an instance too.</summary>
        /// <param name="code">Knows what a script was called before.</param>
        public bool Has(Guid thing, string part, ICode? code = null) =>
            scene.PartsOf(thing).Any(each => !each.IsTakenOff && (each.Name == part || each.IsScript && scene.PartNameOf(thing, each, code) is var name && (name == part || code?.Find(name)?.Name == part)));

        /// <summary>Whether a thing is in the scene, one inside an instance too.</summary>
        public bool IsThere(Guid thing) => scene.File.Find(thing) is not null || scene.InWorld(thing).IsAlive;

        /// <summary>What a thing is called where nothing around tells which one is meant: one inside an instance with the name of the
        /// instance, as each of its kind has one of that name.</summary>
        public string? NameWithInstance(Guid thing)
        {
            var name = scene.NameOf(thing);
            if (scene.File.Find(thing) is not null) return name;
            for (var around = scene.InWorld(thing); around.IsAlive; around = around.Parent)
                if (scene.File.Find(around.Uuid.ToGuid()) is { Instance: not null }) return $"{name} ({scene.NameOf(around.Uuid.ToGuid())})";
            return name;
        }
    }
}
