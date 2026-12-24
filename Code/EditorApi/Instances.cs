// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Workbench;
using Fluxion.Workbench.Interface;

namespace Fluxion.Editor.Api;

/// <summary>A thing that the file of an instance has, and that the scene has the instance be without.</summary>
/// <param name="Thing">The UUID it has in this scene, there or not.</param>
/// <param name="HungFrom">What it hung from, which may be taken out too.</param>
public readonly record struct TakenOut(Guid Thing, string? Name, Guid HungFrom);

/// <summary>A file that a thing comes from: a scene, or a model.</summary>
/// <param name="Instance">The instance of it that the thing is in, or is. It may be one inside another.</param>
/// <param name="Path">Whole.</param>
/// <param name="IsScene">It can be opened here and changes can be written into it; a model's file cannot.</param>
public readonly record struct InstanceSource(Guid Instance, string Path, string Name, bool IsScene);

/// <summary>What of an instance is otherwise than in its file.</summary>
public enum DifferenceKind
{
    /// <summary>A value: of a field, or the name, the groups or whether it is on.</summary>
    Value,
    /// <summary>A component or a script that the file does not have.</summary>
    AddedPart,
    /// <summary>A component or a script that the file has.</summary>
    PartTakenOff,
    /// <summary>A whole thing.</summary>
    ThingTakenOut,
}

/// <param name="Thing">The instance itself or something inside it.</param>
/// <param name="Path">As <see cref="PartOf.Path"/> with the field behind it; nothing for a whole thing.</param>
public readonly record struct InstanceDifference(Guid Thing, string Path, DifferenceKind Kind);

/// <summary>Knows what differs in the instances of a scene, and writes it into the file they are made from. Service.</summary>
public interface IInstances
{
    /// <summary>The files a thing comes from, that of the outermost instance first; none for what only the scene has.</summary>
    IReadOnlyList<InstanceSource> SourcesOf(ISceneDocument scene, Guid thing);

    /// <summary>What differs in a thing; for an instance also in all that is inside it. Where the instance stands and what it is called is
    /// its own and no difference.</summary>
    IReadOnlyList<InstanceDifference> DifferencesOf(ISceneDocument scene, Guid thing);

    /// <summary>Opens a scene that a thing comes from with the same thing picked there; from there a way leads back.</summary>
    void Open(ISceneDocument scene, Guid thing, InstanceSource source);

    /// <summary>What can be done with differences, for a menu: written into the file, or put back.</summary>
    /// <param name="named">What they are called together there: the field, the component or the thing.</param>
    IReadOnlyList<MenuItem> MenuOf(ISceneDocument scene, IReadOnlyList<InstanceDifference> differences, string named);
}

/// <summary>What is done alike with a thing of the scene itself, with an instance and with what is inside one.</summary>
public static class AnyThing
{
    private const string Enabled = "enabled", On = "true", Off = "false";

    extension(ISceneDocument scene)
    {
        /// <summary>What a thing has at a path, whether the scene says it or the file of the instance it is of; null where neither does.</summary>
        public string? ValueOf(Guid thing, string path) => scene.TextOf(thing) is { } text && PartOf.PathIn(text, path) is { } at ? text.Json(at) : null;

        /// <summary>Whether a thing is on by itself, whatever it hangs from is.</summary>
        public bool IsOn(Guid thing) => (scene.Json(thing, Enabled) ?? scene.Below(thing, Enabled)) != Off;

        /// <summary>Whether a thing comes from the file of an instance, rather than from the scene's own text.</summary>
        public bool IsInside(Guid thing) => scene.InstanceAround(thing) is not null;
    }

    extension(ISceneEdit edit)
    {
        /// <summary>Switches a thing on or off. The state it has by itself is not written.</summary>
        public void Switch(ISceneDocument scene, Guid thing, bool on)
        {
            var wanted = on ? On : Off;
            if ((scene.Below(thing, Enabled) ?? On) != wanted) edit.Set(thing, Enabled, wanted);
            else if (scene.Json(thing, Enabled) is not null) edit.Remove(thing, Enabled);
        }
    }
}
