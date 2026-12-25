// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Globalization;
using Fluxion.SceneText;

namespace Fluxion.Editor.Api;

/// <summary>Names that no other thing beside one has.</summary>
public static class FreeNames
{
    /// <summary>Gives a thing the next number behind its name where another beside it is called so already: "Star 6" after "Star 5".</summary>
    public static void GiveFreeName(this ISceneEdit edit, SceneFile file, Guid entity) => edit.GiveFreeNames(file, [entity]);

    /// <summary>The same for many. They have to stand where they belong by then, as what is called how beneath each parent is looked for once,
    /// however many they are.</summary>
    public static void GiveFreeNames(this ISceneEdit edit, SceneFile file, IEnumerable<Guid> entities)
    {
        // How many of those that hang from one thing have each name, and the last number given behind a name, where the search for the next begins.
        var taken = new Dictionary<Guid, Dictionary<string, int>>();
        var last = new Dictionary<(Guid Parent, string Stem, int From), int>();
        ILookup<Guid, SceneEntity>? children = null;
        foreach (var entity in entities)
        {
            if (file.Find(entity) is not { Name: { Length: > 0 } name } text) continue;
            var parent = text.Parent ?? Guid.Empty;
            if (!taken.TryGetValue(parent, out var beside)) taken[parent] = beside = NamesUnder((children ??= file.Entities.ToLookup(each => each.Parent ?? Guid.Empty))[parent]);
            if (beside.GetValueOrDefault(name) < 2) continue;
            var digits = name.Length - name.AsSpan().TrimEnd("0123456789").Length;
            var stem = name[..^digits].TrimEnd();
            var from = int.TryParse(name.AsSpan(name.Length - digits), NumberStyles.None, CultureInfo.InvariantCulture, out var written) ? written : 1;
            var number = last.GetValueOrDefault((parent, stem, from), from);
            do number++;
            while (beside.ContainsKey($"{stem} {number}"));
            last[(parent, stem, from)] = number;
            beside[name]--;
            beside[$"{stem} {number}"] = 1;
            edit.Set(entity, "name", SceneJson.Text($"{stem} {number}"));
        }
    }

    private static Dictionary<string, int> NamesUnder(IEnumerable<SceneEntity> children)
    {
        var names = new Dictionary<string, int>();
        foreach (var each in children)
            if (each.Name is { } name) names[name] = names.GetValueOrDefault(name) + 1;
        return names;
    }
}
