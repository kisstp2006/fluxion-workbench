// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text.Json.Nodes;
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
    /// <summary>All that is said of a thing that the file has no more. It is kept, and does nothing until it is said of another (<see cref="ISceneEdit.PointAt"/>).</summary>
    Stray,
}

/// <param name="Thing">The instance itself or something inside it.</param>
/// <param name="Path">As <see cref="PartOf.Path"/> with the field behind it; nothing for a whole thing.</param>
public readonly record struct InstanceDifference(Guid Thing, string Path, DifferenceKind Kind);

/// <summary>Goes to the scenes that instances are made from, and writes into them what differs. Service.</summary>
public interface IInstances
{
    /// <summary>Opens a scene that a thing comes from with the same thing picked there; from there a way leads back.</summary>
    void Open(ISceneDocument scene, Guid thing, InstanceSource source);

    /// <summary>What can be done with differences, for a menu: each written into a scene that the thing comes from, or put back.</summary>
    /// <param name="named">What they are called together: a field, a part or a thing.</param>
    IReadOnlyList<MenuItem> MenuOf(ISceneDocument scene, IReadOnlyList<InstanceDifference> differences, string named);

    /// <summary>What can be done with what a scene says of a part that its instance has no more, for a menu: pointed at another part, the likely ones first, or
    /// dropped.</summary>
    IReadOnlyList<MenuItem> MenuOfStray(ISceneDocument scene, Guid stray) => [];

    /// <summary>Whether a prefab can be made of things of a scene.</summary>
    bool MayMake(ISceneDocument scene, IReadOnlyList<Guid> things) => false;

    /// <summary>Makes a file of things with all that hangs from them, and leaves an instance of it in their place: one step, which takes the file away again
    /// where it is taken back. Of an instance it makes a variant.</summary>
    /// <param name="folder">Where the file goes, from the project's folder, called as the thing is; the person is asked where it is left out.</param>
    /// <returns>The file, whole; null where none was made, of which the person knows.</returns>
    Task<string?> Make(ISceneDocument scene, IReadOnlyList<Guid> things, string? folder = null) => Task.FromResult<string?>(null);

    /// <summary>Has instances be things of the scene's own: <see cref="ISceneEdit.Unpack"/> as a step, with the person told of those that cannot be.</summary>
    void Unpack(ISceneDocument scene, IReadOnlyList<Guid> instances, bool all = false) { }

    /// <summary>Tells the person of the scenes with instances of this one that say something of a thing's scripts of a type, after one of several was taken off or
    /// moved: they name each by its number among them, which may be another's now.</summary>
    Task TellOfScripts(ISceneDocument scene, Guid thing, string type) => Task.CompletedTask;
}

/// <summary>What the person is told about parts of instances, alike wherever it comes up.</summary>
public static class PartNotices
{
    /// <summary>That a part of an instance hangs where its file has it. To hang it elsewhere the instance can be unpacked, which is offered.</summary>
    public static void TellHangsInFile(this Shell shell, IInstances? instances, ISceneDocument scene, Guid part)
    {
        var around = scene.InstanceAround(part);
        var mayUnpack = instances is not null && around is not null;
        shell.Notify(shell.Words["fluxion.thing.hangs-in-file"], NoticeKind.Plain, mayUnpack ? shell.Words["fluxion.thing.unpack"] : null, mayUnpack ? () => instances!.Unpack(scene, [around!.Value]) : null);
    }
}

/// <summary>What is done alike with a thing of the scene itself, with an instance and with what is inside one.</summary>
public static class AnyThing
{
    private const string Enabled = "enabled", On = "true", Off = "false";

    extension(IThingOwner owner)
    {
        /// <summary>What a thing has at a path, whether the scene says it or the file of the instance it is of; null where neither does.</summary>
        public string? ValueOf(Guid thing, string path) => owner.TextOf(thing) is { } text && PartOf.PathIn(text, path) is { } at ? text.Json(at) : null;

        /// <summary>What a part of a thing goes by, which <see cref="ICode.Find"/> and <see cref="PartLooks"/> take: its name, or what says which one a script is that a plugin
        /// describes (<see cref="ICode.NameOf"/>).</summary>
        public string PartNameOf(Guid thing, PartOf part, ICode? code) =>
            !part.IsScript || code is null ? part.Name : code.NameOf(part.Name, key => owner.ValueOf(thing, $"{part.Path}/{key}"));

        /// <summary>The same for the script that a path leads to or into: <c>scripts/0/Speed</c>, or by its type. Null where the thing has none there.</summary>
        public string? ScriptNameAt(Guid thing, string path, ICode? code)
        {
            if (path.Split('/') is not [PartOf.Scripts, var place, ..]) return null;
            var holder = $"{PartOf.Scripts}/{place}";
            var type = PartOf.ScriptIn(holder)?.Type ?? (SceneJson.Read(owner.ValueOf(thing, $"{holder}/{PartOf.ScriptType}")) is JsonValue named && named.TryGetValue<string>(out var name) ? name : null);
            return type is null ? null : owner.PartNameOf(thing, new(holder, type, IsScript: true), code);
        }

        /// <summary>Whether a thing is on by itself, whatever it hangs from is.</summary>
        public bool IsOn(Guid thing) => (owner.Json(thing, Enabled) ?? owner.Below(thing, Enabled)) != Off;
        /// <summary>Whether it is seen to be on: a pose may have it otherwise than what is said of it.</summary>
        public bool IsSeenOn(Guid thing) => owner.SeenOf(thing, Enabled, owner.Json(thing, Enabled) ?? owner.Below(thing, Enabled)) != Off;
    }

    extension(ISceneDocument scene)
    {
        /// <summary>What a thing is called in the scene; one inside an instance as its file calls it, where the scene does not.</summary>
        public string? NameOf(Guid thing) => scene.File.Find(thing) is { } text && (text.Name is not null || text.Instance is null) ? text.Name
            : scene.InWorld(thing) is { IsAlive: true } there ? there.Name : null;

        /// <summary>Whether a thing comes from the file of an instance, rather than from the scene's own text.</summary>
        public bool IsInside(Guid thing) => scene.InstanceAround(thing) is not null;
    }

    extension(IFieldEdit edit)
    {
        /// <summary>Switches a thing on or off. The state it has by itself is not written, but to one who takes the changes of the scene, as a recording, and has
        /// to know of each.</summary>
        public void Switch(IThingOwner owner, Guid thing, bool on)
        {
            var wanted = on ? On : Off;
            if (owner is ISceneDocument { IsTaken: true } || (owner.Below(thing, Enabled) ?? On) != wanted) edit.Set(thing, Enabled, wanted);
            else if (owner.Json(thing, Enabled) is not null) edit.Remove(thing, Enabled);
        }

        /// <summary>Takes a component or a script off a thing. The last script of a list takes the list with it.</summary>
        /// <param name="part">Its path, as <see cref="PartOf.Path"/>.</param>
        public void TakeOff(IThingOwner owner, Guid thing, string part)
        {
            var isScript = part.StartsWith(PartOf.Scripts + "/", StringComparison.Ordinal);
            edit.Remove(thing, isScript && owner.HasScriptPlaces(thing) && owner.PartsOf(thing).Count(static each => each.IsScript) == 1 ? PartOf.Scripts : part);
        }
    }
}
