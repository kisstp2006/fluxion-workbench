// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using System.Text.Json.Nodes;
using Fluxion.Plugins.Kernel;
using Fluxion.Workbench;

namespace Fluxion.Editor.Api;

/// <summary>On an <see cref="IPlacePart"/>: a component that says where a thing is. A thing has one such component at most; it has no switch, is not taken
/// off, and an instance has its own.</summary>
/// <param name="part">The component, by the name a scene has for it.</param>
public sealed class PlacePartAttribute(string id, string part) : RowAttribute(id)
{
    public string Part { get; } = part;
}

/// <summary>Works out where things are by one kind of component, through all that they hang from, so that a thing can hang from another and stay where
/// it is.</summary>
public interface IPlacePart
{
    /// <summary>Where a thing is in the world, by the scene's text; null for one without this component.</summary>
    object? Of(ISceneDocument scene, Guid thing);

    /// <summary>Gives a thing the numbers with which it is where it was.</summary>
    /// <param name="was">What <see cref="Of"/> gave for it before.</param>
    /// <param name="holder">The same for that from which it hangs now; null where that has no such place.</param>
    void Keep(ISceneDocument scene, ISceneEdit edit, Guid thing, object was, object? holder);

    /// <summary>The place that a point of the world has below a thing.</summary>
    Vector3 Below(ISceneDocument scene, Guid holder, Vector3 point);

    /// <summary>Writes a place into the component of a thing that is about to be added.</summary>
    /// <param name="place">In the space of what it will hang from.</param>
    void Put(JsonObject part, Vector3 place);
}

/// <summary>Where a thing is, for each kind of place it has.</summary>
public readonly record struct ThingPlace(IReadOnlyList<(string Part, object Place)> Places);

/// <summary>All kinds of places there are, by the rows of <see cref="PlacePartAttribute"/>.</summary>
public sealed class PlaceParts
{
    private readonly Func<IEnumerable<string>> _names;
    private readonly Func<IEnumerable<(string Part, IPlacePart By)>> _all;

    public PlaceParts(IEditorContext editor)
    {
        var made = new RowObjects<PlacePartAttribute, IPlacePart>(editor);
        _names = () => NamesIn(editor);
        _all = () => editor.Rows<PlacePartAttribute>().Select(row => (Part: PartOf(row), By: made.Of(row)!)).Where(each => each.By is not null);
    }

    /// <summary>With these alone.</summary>
    public PlaceParts(params IReadOnlyList<(string Part, IPlacePart By)> all) => (_names, _all) = (() => all.Select(each => each.Part), () => all);

    internal static IEnumerable<string> NamesIn(IEditorContext editor) => editor.Rows<PlacePartAttribute>().Select(PartOf);
    private static string PartOf(PluginRow row) => row.Text("part")!;

    /// <summary>Whether a component says where a thing is.</summary>
    public bool Is(string part) => _names().Contains(part);

    public ThingPlace Of(ISceneDocument scene, Guid thing) => new([.. _all().Select(each => (each.Part, Place: each.By.Of(scene, thing)!)).Where(each => each.Place is not null)]);

    /// <summary>Gives a thing the numbers with which it is where it was.</summary>
    /// <param name="holder">Where that is from which it hangs now.</param>
    public void Keep(ISceneDocument scene, ISceneEdit edit, Guid thing, ThingPlace was, ThingPlace holder)
    {
        foreach (var (part, place) in was.Places ?? [])
            _all().First(each => each.Part == part).By.Keep(scene, edit, thing, place, (holder.Places ?? []).FirstOrDefault(each => each.Part == part).Place);
    }

    /// <summary>Has a thing that is about to be added stand at a point of the world.</summary>
    /// <param name="thing">Its components.</param>
    /// <param name="holder">What it will hang from.</param>
    public void Put(ISceneDocument scene, JsonObject thing, Guid? holder, Vector3 point)
    {
        foreach (var (part, by) in _all())
            if (thing[part] is JsonObject written) by.Put(written, holder is { } above ? by.Below(scene, above, point) : point);
    }
}
