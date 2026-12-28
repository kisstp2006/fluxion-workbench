// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using System.Text.Json;
using System.Text.Json.Nodes;
using Fluxion.SceneText;

namespace Fluxion.Editor.Api;

/// <summary>What is done with whole things of a scene. Each call is one step to undo, and what is made is picked.</summary>
public static class SceneActions
{
    private const string EntitiesKey = "entities", Indent = "      ", LessIndent = "    ";

    // ---- Copying

    /// <summary>A scene of these things: what the clipboard holds.</summary>
    /// <param name="things">The object of each.</param>
    public static string Copy(IEnumerable<string> things) => "{\n  \"fluxion_scene\": 3,\n  \"entities\": [\n" + LessIndent + string.Join(",\n" + LessIndent, things) + "\n  ]\n}\n";

    /// <summary>The entities of a copied text; null where it is something else.</summary>
    public static string? EntitiesOf(string text)
    {
        try
        {
            var options = new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };
            using var json = JsonDocument.Parse(text, options);
            var list = json.RootElement.ValueKind == JsonValueKind.Object && json.RootElement.TryGetProperty(EntitiesKey, out var entities) ? entities : json.RootElement;
            return list.ValueKind == JsonValueKind.Array && list.GetArrayLength() > 0 && list.EnumerateArray().All(each => each.ValueKind == JsonValueKind.Object) ? list.GetRawText() : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Puts copied things behind the picked one, hanging from what it hangs from.</summary>
    public static void Paste(ISceneDocument scene, string stepName, string entities)
    {
        var beside = scene.Selection.Main;
        var parent = (beside is { } picked ? scene.Above(picked) : null) ?? scene.Root;
        using var edit = scene.Edit(stepName);
        var added = edit.Add(entities, parent, beside is { } own && scene.File.Find(own) is not null && scene.Above(own) == parent ? own : LastChild(scene.File, parent));
        if (added.Count == 0) return;
        Guid[] tops = [.. added.Where(key => scene.File.Find(key)!.Parent == parent)];
        edit.GiveFreeNames(scene, tops);
        edit.Commit();
        scene.Selection.Set(tops);
    }

    /// <summary>Copies the picked things, each behind the one it is of. Links among the copies lead to the copies.</summary>
    public static void Duplicate(ISceneDocument scene, string stepName)
    {
        var topmost = scene.Topmost();
        if (topmost.Count == 0) return;
        using var edit = scene.Edit(stepName);
        Guid[] copies = [.. edit.Copy(topmost).Select(copied => copied.Copy)];
        if (copies.Length == 0) return;
        edit.GiveFreeNames(scene, copies);
        edit.Commit();
        scene.Selection.Set(copies);
    }

    /// <summary>Deletes what is picked. What is inside an instance is taken out of it, and can be brought back there.</summary>
    public static void Delete(ISceneDocument scene, string stepName)
    {
        IReadOnlyList<Guid> topmost = [.. scene.Topmost().Where(scene.IsThere)];
        if (topmost.Count == 0) return;
        using var edit = scene.Edit(stepName);
        edit.Delete(topmost);
        edit.Commit();
        scene.Selection.Clear();
    }

    /// <summary>Puts back into an instance what was taken out of it.</summary>
    public static void BringBack(ISceneDocument scene, string stepName, Guid thing)
    {
        using var edit = scene.Edit(stepName);
        edit.PutBack(thing);
        edit.Commit();
        scene.Selection.Set(thing);
    }

    // ---- Changing

    /// <summary>What hangs from nothing.</summary>
    public static IEnumerable<Guid> RootsOf(SceneFile file) => file.Entities.Where(static entity => entity.Parent is null).Select(static entity => entity.Key);

    /// <summary>Has all of a scene hang from one thing, as others can have instances of it only so. Everything stays where it is in the world.</summary>
    /// <param name="top">The one the rest is to hang from; null for a new one, which stands among them.</param>
    /// <param name="name">What a new one is called.</param>
    public static void PutUnderOne(ISceneDocument scene, PlaceParts places, string stepName, Guid? top, string name)
    {
        Guid[] roots = [.. RootsOf(scene.File)];
        if (top is { } first) Move(scene, places, stepName, [.. roots.Where(root => root != first)], first, LastChild(scene.File, first));
        else if (roots.Length > 1)
        {
            using var edit = scene.Edit(stepName);
            var holder = Gather(scene, edit, places, roots, Guid.NewGuid(), name);
            edit.Commit();
            scene.Selection.Set(holder);
        }
    }

    /// <summary>Hangs a thing that a step has just added from another, behind its last child. It stays where it is in the world.</summary>
    public static void HangFrom(ISceneDocument scene, ISceneEdit edit, PlaceParts places, Guid thing, Guid holder)
    {
        var was = places.Of(scene, thing);
        edit.Move(thing, holder, LastChild(scene.File, holder));
        places.Keep(scene, edit, thing, was, places.Of(scene, holder));
    }

    /// <summary>Hangs things from a new one that stands among them. They stay where they are in the world.</summary>
    /// <param name="holder">The UUID of the new one.</param>
    public static Guid Gather(ISceneDocument scene, ISceneEdit edit, PlaceParts places, IReadOnlyList<Guid> things, Guid holder, string name)
    {
        var parent = scene.File.Find(things[0])!.Parent;
        var were = things.Select(thing => places.Of(scene, thing)).ToArray();
        var parts = places.Among(scene, things, parent);
        parts.Insert(0, "uuid", holder.ToString());
        parts.Insert(1, "name", name);
        edit.Add(SceneJson.OfThing(parts), parent, things[0]);
        var stands = places.Of(scene, holder);
        Guid? after = null;
        for (var index = 0; index < things.Count; index++)
        {
            edit.Move(things[index], holder, after);
            places.Keep(scene, edit, things[index], were[index], stands);
            after = things[index];
        }
        return holder;
    }

    /// <summary>Hangs things from another, or from nothing, behind its child <paramref name="after"/>. They stay where they are in the world.</summary>
    public static bool Move(ISceneDocument scene, PlaceParts places, string stepName, IReadOnlyList<Guid> entities, Guid? parent, Guid? after)
    {
        var file = scene.File;
        var moved = InOrder(file, entities);
        if (moved.Count == 0 || !MayHang(file, moved, parent)) return false;
        after = LastThatStays(file, after, moved.ToHashSet());
        var were = moved.Select(key => file.Find(key)!.Parent == parent ? default : places.Of(scene, key)).ToArray();
        var holder = parent is { } above ? places.Of(scene, above) : default;
        using var edit = scene.Edit(stepName);
        for (var index = 0; index < moved.Count; index++)
        {
            edit.Move(moved[index], parent, after);
            places.Keep(scene, edit, moved[index], were[index], holder);
            after = moved[index];
        }
        edit.Commit();
        return true;
    }

    /// <summary>Puts things into a new folder where the first of them stands. They stay where they are in the world.</summary>
    /// <param name="name">What the folder is called.</param>
    public static void IntoFolder(ISceneDocument scene, PlaceParts places, string stepName, string name)
    {
        var file = scene.File;
        var moved = InOrder(file, scene.Topmost());
        if (moved.Count == 0) return;
        var were = moved.Select(key => places.Of(scene, key)).ToArray();
        using var edit = scene.Edit(stepName);
        var folder = edit.Add($"{{ \"name\": {SceneJson.Text(name)} }}", file.Find(moved[0])!.Parent, moved[0])[0];
        edit.GiveFreeName(scene, folder);
        Guid? after = null;
        for (var index = 0; index < moved.Count; index++)
        {
            edit.Move(moved[index], folder, after);
            places.Keep(scene, edit, moved[index], were[index], holder: default);
            after = moved[index];
        }
        edit.Commit();
        scene.Selection.Set(folder);
    }

    /// <summary>Puts files of the project into the scene, each as what it becomes there, or gives them to a thing.</summary>
    /// <param name="onto">The thing they were dropped on; null for the scene itself.</param>
    /// <returns>The things that are there now, or were given something.</returns>
    public static IReadOnlyList<Guid> PutFiles(ISceneDocument scene, SceneDrops drops, string stepName, IReadOnlyList<AssetEntry> assets, Guid? onto, Guid? parent, Guid? after)
    {
        var (things, additions) = (new List<Guid>(), new List<Guid>());
        using var edit = scene.Edit(stepName);
        foreach (var asset in assets)
        {
            var look = drops.LookFor(scene, asset);
            if (drops.IsGiven(asset, look))
            {
                if (onto is { } thing && drops.Give(edit, scene, thing, asset, look) && !things.Contains(thing)) things.Add(thing);
            }
            else if (!SceneDrops.IsItself(scene, asset) && drops.AddUnder(edit, scene, asset, look, parent, after, isOneOfMany: true) is { } added)
            {
                additions.Add(added);
                things.Add(added);
                after = added;
            }
        }
        if (things.Count == 0) return things;
        edit.GiveFreeNames(scene, additions);
        edit.Commit();
        scene.Selection.Set(things);
        return things;
    }

    /// <summary>Whether nothing would hang from itself.</summary>
    public static bool MayHang(SceneFile file, IReadOnlyList<Guid> moved, Guid? parent)
    {
        // What another file has is moved there.
        if (moved.Any(key => file.Find(key) is null)) return false;
        var all = moved.ToHashSet();
        var above = parent is { } holder ? file.HolderOf(holder) : null;
        for (var steps = 0; above is not null && steps <= file.Entities.Count; steps++)
        {
            if (all.Contains(above.Key)) return false;
            above = file.ParentOf(above);
        }
        return true;
    }

    // ---- Adding

    /// <summary>Adds something new, from the components it has or a list of things of which the others hang from the first.</summary>
    /// <param name="at">The point of the world it stands at; null for where its components say.</param>
    public static Guid Add(ISceneDocument scene, PlaceParts places, string stepName, string name, string json, Guid? parent, Vector3? at = null)
    {
        var things = ThingsIn(json);
        var first = things[0];
        first.Insert(0, "name", name);
        if (at is { } point) places.Put(scene, first, parent, point);
        // The others name what they hang from by the first one's UUID, which each time is another.
        if (first["uuid"] is null) first.Insert(0, "uuid", Guid.NewGuid().ToString());
        foreach (var other in things.Skip(1))
        {
            if (other["uuid"] is null) other.Insert(0, "uuid", Guid.NewGuid().ToString());
            if (other["parent"] is null) other.Insert(1, "parent", first["uuid"]!.GetValue<string>());
        }
        using var edit = scene.Edit(stepName);
        // One that is refused gives nothing, and the person was told why.
        if (edit.Add("[" + string.Join(",\n" + LessIndent, things.Select(Written)) + "]", parent, LastChild(scene.File, parent)) is not [var added, ..]) return Guid.Empty;
        edit.GiveFreeName(scene, added);
        edit.Commit();
        scene.Selection.Set(added);
        return added;
    }

    /// <summary>The things that a text has: one by its components alone, or a list of several.</summary>
    public static IReadOnlyList<JsonObject> ThingsIn(string json)
    {
        var read = JsonNode.Parse(json)!;
        return read is JsonArray several ? [.. several.OfType<JsonObject>()] : [read.AsObject()];
    }

    /// <summary>An entity as scenes are written: a line for each component.</summary>
    private static string Written(JsonObject entity) => "{\n" + string.Join(",\n", entity.Select(member => $"{Indent}{SceneJson.Text(member.Key)}: {Spaced(member.Value)}")) + "\n" + LessIndent + "}";

    private static string Spaced(JsonNode? value) => value switch
    {
        JsonObject { Count: > 0 } members => "{ " + string.Join(", ", members.Select(member => $"{SceneJson.Text(member.Key)}: {Spaced(member.Value)}")) + " }",
        JsonArray { Count: > 0 } items => "[" + string.Join(", ", items.Select(Spaced)) + "]",
        _ => SceneJson.Of(value),
    };

    // ---- The text

    /// <summary>The objects of things and of all that hangs from them, also from the parts of instances, for <see cref="Copy(IEnumerable{string})"/>.</summary>
    public static IReadOnlyList<string> TextsOf(SceneFile file, IReadOnlyList<Guid> topmost)
    {
        var children = file.Entities.ToLookup(entity => file.ParentOf(entity)?.Key);
        var texts = new List<string>();
        void Take(SceneEntity entity, bool isTop)
        {
            texts.Add(TextOf(entity, isTop));
            foreach (var child in children[entity.Key]) Take(child, false);
        }
        foreach (var key in InOrder(file, topmost)) Take(file.Find(key)!, true);
        return texts;
    }

    /// <summary>An entity's object; one at the top says nothing of what it hangs from.</summary>
    public static string TextOf(SceneEntity entity, bool isTop)
    {
        var lines = new List<string> { $"{Indent}\"uuid\": \"{entity.Key}\"" };
        if (!isTop && entity.Parent is { } parent) lines.Add($"{Indent}\"parent\": \"{parent}\"");
        if (entity.Name is { } name) lines.Add($"{Indent}\"name\": {SceneJson.Text(name)}");
        if (entity.Instance is { } instance) lines.Add($"{Indent}\"instance\": {SceneJson.Text(instance)}");
        lines.AddRange(entity.Parts.Select(part => $"{Indent}{SceneJson.Text(part)}: {entity.Json(part)}"));
        return "{\n" + string.Join(",\n", lines) + "\n" + LessIndent + "}";
    }

    /// <summary>Those of the keys that are in the text, as they stand there.</summary>
    private static IReadOnlyList<Guid> InOrder(SceneFile file, IReadOnlyList<Guid> keys)
    {
        if (keys.Count == 0 || keys.Count == 1 && file.Find(keys[0]) is not null) return keys;
        var wanted = keys.ToHashSet();
        return [.. file.Entities.Where(entity => wanted.Contains(entity.Key)).Select(entity => entity.Key)];
    }

    public static Guid? LastChild(SceneFile file, Guid? parent)
    {
        for (var index = file.Entities.Count - 1; index >= 0; index--)
            if (file.Entities[index].Parent == parent) return file.Entities[index].Key;
        return null;
    }

    /// <summary>The sibling to stand behind. One that is moved itself is none: the one before it is.</summary>
    private static Guid? LastThatStays(SceneFile file, Guid? after, HashSet<Guid> moved)
    {
        if (after is not { } wanted || !moved.Contains(wanted)) return after;
        var parent = file.Find(wanted)?.Parent;
        Guid? stays = null;
        foreach (var each in file.Entities)
        {
            if (each.Key == wanted) break;
            if (each.Parent == parent && !moved.Contains(each.Key)) stays = each.Key;
        }
        return stays;
    }

    public static Guid? SiblingBefore(SceneFile file, Guid entity)
    {
        var parent = file.Find(entity)?.Parent;
        Guid? before = null;
        foreach (var each in file.Entities)
        {
            if (each.Key == entity) return before;
            if (each.Parent == parent) before = each.Key;
        }
        return before;
    }
}
