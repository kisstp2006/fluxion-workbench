// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Globalization;
using Fluxion.Core.Assets;
using Fluxion.SceneText;

namespace Fluxion.Editor.Api;

/// <summary>Names that no other thing beside one has, found by one rule for things, files and all else: "Street 2" for "Street", "Star 6" for "Star 5",
/// and "walk_02" for "walk_01".</summary>
public static class FreeNames
{
    /// <summary>A name without the number behind it, and that number. One without any counts on from one, a space behind it.</summary>
    /// <param name="Digits">With how many digits it is written at least.</param>
    private readonly record struct Numbered(string Stem, int From, int Digits)
    {
        public static Numbered Of(string name)
        {
            var stem = name.AsSpan().TrimEnd("0123456789");
            return int.TryParse(name.AsSpan(stem.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var number) && number < int.MaxValue ? new(stem.ToString(), number, name.Length - stem.Length) : new(name + " ", 1, 1);
        }

        public string With(int number) => Stem + number.ToString("D" + Digits, CultureInfo.InvariantCulture);
    }

    /// <summary>The name itself where nothing has it, else with the next number that is free.</summary>
    public static string Next(string name, Func<string, bool> isTaken)
    {
        if (!isTaken(name)) return name;
        var numbered = Numbered.Of(name);
        var number = numbered.From + 1;
        while (isTaken(numbered.With(number))) number++;
        return numbered.With(number);
    }

    /// <summary>The path itself where nothing lies there, else with the next number behind the name. What belongs beside a file, as its id, counts
    /// too: what is new would be taken for the file that is gone.</summary>
    /// <param name="isHeld">Whether something that is not on the disk yet has a path.</param>
    public static string NextFile(string path, Func<string, bool>? isHeld = null)
    {
        var (folder, ending) = (Path.GetDirectoryName(path) ?? "", Path.GetExtension(path));
        string Whole(string name) => Path.Combine(folder, name + ending);
        return Whole(Next(Path.GetFileNameWithoutExtension(path), name => IsFileTaken(Whole(name)) || isHeld?.Invoke(Whole(name)) == true));
    }

    /// <summary>Whether a file, a folder, or what belongs beside a file lies at a path.</summary>
    public static bool IsFileTaken(string path) => Path.Exists(path) || AssetFiles.Beside.Any(beside => File.Exists(path + beside));

    /// <summary>Gives a thing the next number behind its name where another beside it is called so already: "Star 6" after "Star 5".</summary>
    public static void GiveFreeName(this ISceneEdit edit, SceneFile file, Guid entity) => edit.GiveFreeNames(file, [entity]);

    /// <summary>The same for many. They have to stand where they belong by then, as what is called how beneath each parent is looked for once,
    /// however many they are.</summary>
    public static void GiveFreeNames(this ISceneEdit edit, SceneFile file, IEnumerable<Guid> entities)
    {
        // How many of those that hang from one thing have each name, and the last number given behind a name, where the search for the next begins.
        var taken = new Dictionary<Guid, Dictionary<string, int>>();
        var last = new Dictionary<(Guid Parent, Numbered Name), int>();
        ILookup<Guid, SceneEntity>? children = null;
        foreach (var entity in entities)
        {
            if (file.Find(entity) is not { Name: { Length: > 0 } name } text) continue;
            var parent = text.Parent ?? Guid.Empty;
            if (!taken.TryGetValue(parent, out var beside)) taken[parent] = beside = NamesUnder((children ??= file.Entities.ToLookup(each => each.Parent ?? Guid.Empty))[parent]);
            if (beside.GetValueOrDefault(name) < 2) continue;
            var numbered = Numbered.Of(name);
            var number = last.GetValueOrDefault((parent, numbered), numbered.From);
            do number++;
            while (beside.ContainsKey(numbered.With(number)));
            last[(parent, numbered)] = number;
            beside[name]--;
            beside[numbered.With(number)] = 1;
            edit.Set(entity, "name", SceneJson.Text(numbered.With(number)));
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
