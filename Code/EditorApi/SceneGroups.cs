// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Fluxion.Editor.Api;

/// <summary>The groups a thing of a scene is in, which a script can ask for.</summary>
public static class SceneGroups
{
    internal const string Groups = "groups";
    /// <summary>The groups an instance's own file puts it in and the scene takes it out of.</summary>
    private const string TakenOut = "removed_groups";

    public static bool IsInGroup(this ISceneDocument scene, Guid thing, string group) => scene.InWorld(thing) is { IsAlive: true } there && there.Groups.Contains(group);

    /// <summary>All groups of a thing, those that the file of its instance puts it in too.</summary>
    public static IReadOnlyList<string> GroupsOf(this ISceneDocument scene, Guid thing)
    {
        var groups = new List<string>();
        if (scene.InWorld(thing) is { IsAlive: true } there)
            foreach (var group in there.Groups) groups.Add(group);
        return groups;
    }

    /// <summary>Whether the scene can take a thing out of a group: one of a part inside an instance is the matter of its file.</summary>
    public static bool MayLeave(this ISceneDocument scene, Guid thing, string group) => scene.File.Find(thing) is not null || Names(scene.Json(thing, Groups)).Contains(group);

    /// <summary>Puts a thing into a group or takes it out.</summary>
    public static void PutInGroup(this ISceneEdit edit, ISceneDocument scene, Guid thing, string group, bool isIn)
    {
        var (own, takenOut) = (Names(scene.Json(thing, Groups)), scene.File.Find(thing) is { } text ? Names(text.Json(TakenOut)) : []);
        if (isIn)
        {
            Write(edit, thing, TakenOut, takenOut, [.. takenOut.Where(name => name != group)]);
            // An instance whose file has it needs no word of this scene's.
            if (!scene.IsInGroup(thing, group)) Write(edit, thing, Groups, own, [.. own, group]);
            return;
        }
        Write(edit, thing, Groups, own, [.. own.Where(name => name != group)]);
        if (scene.File.Find(thing) is { Instance: not null } && scene.IsInGroup(thing, group)) Write(edit, thing, TakenOut, takenOut, [.. takenOut, group]);
    }

    private static void Write(ISceneEdit edit, Guid thing, string key, IReadOnlyList<string> before, IReadOnlyList<string> now)
    {
        if (before.Count == now.Count) return;
        if (now.Count == 0) edit.Remove(thing, key);
        else edit.Set(thing, key, "[" + string.Join(", ", now.Select(SceneJson.Text)) + "]");
    }

    private static List<string> Names(string? json) =>
        SceneJson.Read(json) is JsonArray names ? [.. names.Where(name => name?.GetValueKind() == JsonValueKind.String).Select(name => name!.GetValue<string>())] : [];
}
