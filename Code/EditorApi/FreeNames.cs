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

    /// <summary>The numbers that are taken behind one name. A run of them is gone through once, and passed over in one step from then on: of many copies
    /// each begins its search at a number of its own.</summary>
    private sealed class TakenNumbers
    {
        /// <summary>For each number that is taken, one behind it where the search goes on.</summary>
        private readonly Dictionary<int, int> _goesOnAt = [];

        /// <summary>The next number that is free, which is taken from now on.</summary>
        public int TakeNext(int from, Func<int, bool> isTaken)
        {
            var passed = new List<int>();
            var number = from + 1;
            while (true)
            {
                if (!_goesOnAt.TryGetValue(number, out var next))
                {
                    if (!isTaken(number)) break;
                    next = number + 1;
                }
                passed.Add(number);
                number = next;
            }
            foreach (var each in passed) _goesOnAt[each] = number;
            _goesOnAt[number] = number + 1;
            return number;
        }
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

    /// <summary>Whether something is only called as another, with a number behind it at most: "Star 5" is of "Star".</summary>
    public static bool IsOf(string name, string other) =>
        name.StartsWith(other, StringComparison.Ordinal) && name.AsSpan(other.Length).TrimStart(' ') is var rest && rest.TrimEnd("0123456789").IsEmpty && (rest.Length > 0 || name.Length == other.Length);

    /// <summary>The path itself where nothing lies there, else with the next number behind the name. What belongs beside a file, as its id, counts
    /// too: what is new would be taken for the file that is gone.</summary>
    /// <param name="isHeld">Whether something that is not on the disk yet has a path.</param>
    public static string NextFile(string path, Func<string, bool>? isHeld = null)
    {
        var (folder, ending) = (Path.GetDirectoryName(path) ?? "", Path.GetExtension(path));
        string Whole(string name) => Path.Combine(folder, name + ending);
        return Whole(Next(Path.GetFileNameWithoutExtension(path), name => IsFileTaken(Whole(name)) || isHeld?.Invoke(Whole(name)) == true));
    }

    /// <summary>A name with only what a file can have in its own.</summary>
    public static string InFiles(string name) => string.Concat(name.Where(static letter => !Path.GetInvalidFileNameChars().Contains(letter))).Trim().TrimEnd('.');

    /// <summary>Whether a file, a folder, or what belongs beside a file lies at a path.</summary>
    public static bool IsFileTaken(string path) => Path.Exists(path) || AssetFiles.Beside.Any(beside => File.Exists(path + beside));

    /// <summary>Gives a thing the next number behind its name where another beside it is called so already: "Star 6" after "Star 5".</summary>
    public static void GiveFreeName(this ISceneEdit edit, ISceneDocument scene, Guid entity) => edit.GiveFreeNames(scene, [entity]);

    /// <summary>The same for many. They have to stand where they belong by then, as what is called how beneath each parent is looked for once,
    /// however many they are.</summary>
    public static void GiveFreeNames(this ISceneEdit edit, ISceneDocument scene, IEnumerable<Guid> entities)
    {
        var file = scene.File;
        // How many of those that hang from one thing have each name, and the numbers that are found taken behind a name.
        var taken = new Dictionary<Guid, Dictionary<string, int>>();
        var numbers = new Dictionary<(Guid Parent, string Stem, int Digits), TakenNumbers>();
        ILookup<Guid, SceneEntity>? children = null;
        foreach (var entity in entities)
        {
            if (file.Find(entity) is not { Name: { Length: > 0 } name } text) continue;
            var parent = text.Parent ?? Guid.Empty;
            if (!taken.TryGetValue(parent, out var beside))
                taken[parent] = beside = NamesUnder((children ??= file.Entities.ToLookup(each => each.Parent ?? Guid.Empty))[parent].Select(each => each.Instance is null ? each.Name : scene.NameOf(each.Key)).Concat(PartsUnder(scene, parent)));
            if (beside.GetValueOrDefault(name) < 2) continue;
            var numbered = Numbered.Of(name);
            var behind = (parent, numbered.Stem, numbered.Digits);
            if (!numbers.TryGetValue(behind, out var passed)) numbers[behind] = passed = new();
            var number = passed.TakeNext(numbered.From, number => beside.ContainsKey(numbered.With(number)));
            beside[name]--;
            beside[numbered.With(number)] = 1;
            edit.Set(entity, "name", SceneJson.Text(numbered.With(number)));
        }
    }

    private static Dictionary<string, int> NamesUnder(IEnumerable<string?> children)
    {
        var names = new Dictionary<string, int>();
        foreach (var name in children.OfType<string>()) names[name] = names.GetValueOrDefault(name) + 1;
        return names;
    }

    /// <summary>What the parts are called that an instance's file hangs from a thing, which is the instance or a part itself.</summary>
    private static IEnumerable<string?> PartsUnder(ISceneDocument scene, Guid parent)
    {
        if (parent == Guid.Empty || scene.File.Find(parent) is { Instance: null } || scene.InWorld(parent) is not { IsAlive: true } there) return [];
        var names = new List<string?>();
        foreach (var child in there.Children)
            if (scene.Of(child.Id) is not { } key || scene.File.Find(key) is null) names.Add(child.Name);
        return names;
    }
}
