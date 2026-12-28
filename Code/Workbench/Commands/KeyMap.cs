// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Fluxion.Workbench.Commands;

/// <summary>A set of keys from a file: the chords of commands by the places they count in. It says only what differs from
/// its base, or from what the commands say themselves.
/// <code>{ "base": "fluxion.keys", "keys": { "everywhere": { "fluxion.documents.save": "Ctrl+S" }, "view": { "fluxion.view.move": ["W", "G"] } } }</code></summary>
public sealed record KeySet(string? Base, IReadOnlyList<KeySetEntry> Entries)
{
    private static readonly JsonDocumentOptions AsPeopleWrite = new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };
    private static readonly JsonSerializerOptions Written = new() { WriteIndented = true, NewLine = "\n", Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <exception cref="FormatException">The text is no set of keys, or names a key there is not.</exception>
    public static KeySet Parse(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json, AsPeopleWrite);
            var root = document.RootElement;
            var entries = new List<KeySetEntry>();
            if (root.TryGetProperty("keys", out var places))
                foreach (var place in places.EnumerateObject())
                    foreach (var command in place.Value.EnumerateObject())
                        entries.Add(new(place.Name, command.Name, command.Value.ValueKind switch
                        {
                            JsonValueKind.Null => [],
                            JsonValueKind.Array => [.. command.Value.EnumerateArray().Select(chord => Chord.Parse(chord.GetString() ?? ""))],
                            _ => [Chord.Parse(command.Value.GetString() ?? "")],
                        }));
            return new(root.TryGetProperty("base", out var name) ? name.GetString() : null, entries);
        }
        catch (Exception error) when (error is JsonException or InvalidOperationException)
        {
            throw new FormatException("this is no set of keys: " + error.Message, error);
        }
    }

    public string ToJson()
    {
        var places = new JsonObject();
        foreach (var place in Entries.GroupBy(entry => entry.Place))
            places[place.Key] = new JsonObject(place.Select(entry => KeyValuePair.Create(entry.Command, entry.Chords.Count switch
            {
                0 => null,
                1 => (JsonNode?)entry.Chords[0].ToString(),
                _ => new JsonArray([.. entry.Chords.Select(chord => (JsonNode)chord.ToString())]),
            })));
        var all = new JsonObject();
        if (Base is not null) all["base"] = Base;
        all["keys"] = places;
        return all.ToJsonString(Written) + "\n";
    }

    /// <summary>The set with a command's keys in it, in place of those it had here; none takes them away. It comes first, and
    /// so has a chord that another command was given before.</summary>
    public KeySet With(string command, string place, params IReadOnlyList<Chord> chords) =>
        this with { Entries = [new(place, command, chords), .. Entries.Where(entry => entry.Command != command)] };

    /// <summary>The set without a word about a command, whose keys are then those of the base.</summary>
    public KeySet Without(string command) => this with { Entries = [.. Entries.Where(entry => entry.Command != command)] };

    /// <summary>The set with each command under the id it has now. What was said of it under its former one counts where nothing is said under that of now.</summary>
    internal KeySet WithIdsOfNow(IEnumerable<Command> commands)
    {
        var said = Entries.Select(static entry => entry.Command).ToHashSet();
        var now = commands.Where(command => command.Formerly is { } former && said.Contains(former)).DistinctBy(static command => command.Formerly).ToDictionary(static command => command.Formerly!, static command => command.Id);
        return now.Count == 0 ? this : this with { Entries = [.. Entries.Where(entry => !now.TryGetValue(entry.Command, out var id) || !said.Contains(id)).Select(entry => entry with { Command = now.GetValueOrDefault(entry.Command, entry.Command) })] };
    }
}

/// <param name="Chords">None takes away the keys the command had.</param>
public sealed record KeySetEntry(string Place, string Command, IReadOnlyList<Chord> Chords);

/// <summary>Two commands that want the same chord in one place. The first has it.</summary>
public sealed record KeyClash(string Place, Chord Chord, string Has, string Wants);

/// <summary>Which command each chord does, place by place. A place is a panel's or a mode's, <c>view</c> or <c>view.tiles</c>, and
/// what it does not know is looked for in the next one.</summary>
public sealed class KeyMap
{
    /// <summary>The place that is asked last, wherever the keys go.</summary>
    public const string Everywhere = "everywhere";

    private readonly Dictionary<(string Place, Chord Chord), string> _commands = [];
    private readonly Dictionary<string, (string Place, IReadOnlyList<Chord> Chords)> _chords = [];

    /// <param name="commands">Their own keys count first.</param>
    /// <param name="sets">Each over the one before it: a set's base, the set, the user's own.</param>
    public KeyMap(IEnumerable<Command> commands, params IEnumerable<KeySet> sets)
    {
        var clashes = new List<KeyClash>();
        void Take(string place, string command, IReadOnlyList<Chord> chords, HashSet<(string, Chord)> taken)
        {
            if (_chords.TryGetValue(command, out var former))
                foreach (var chord in former.Chords)
                    if (_commands.GetValueOrDefault((former.Place, chord)) == command) _commands.Remove((former.Place, chord));
            var gets = new List<Chord>();
            foreach (var chord in chords)
            {
                // A later set takes a chord from an earlier one; within one set the first keeps it.
                if (!taken.Add((place, chord)) && _commands.TryGetValue((place, chord), out var has))
                {
                    if (has != command) clashes.Add(new(place, chord, has, command));
                    continue;
                }
                _commands[(place, chord)] = command;
                gets.Add(chord);
            }
            _chords[command] = (place, gets);
        }
        var own = new HashSet<(string, Chord)>();
        var all = commands.ToArray();
        foreach (var command in all) Take(command.In, command.Id, command.Keys, own);
        var said = new HashSet<string>();
        foreach (var set in sets)
        {
            var taken = new HashSet<(string, Chord)>();
            foreach (var entry in set.Entries)
            {
                Take(entry.Place, entry.Command, entry.Chords, taken);
                said.Add(entry.Command);
            }
        }
        // What is the same act in another place has its keys there, but for those that something else there was given.
        foreach (var command in all.Where(command => command.SameAs is { } like && _chords.ContainsKey(like) && !said.Contains(command.Id)))
            Take(command.In, command.Id, _chords[command.SameAs!].Chords, [.. _commands.Where(has => has.Value != command.Id).Select(has => has.Key)]);
        Clashes = clashes;
    }

    public IReadOnlyList<KeyClash> Clashes { get; }

    /// <summary>All that has a line in the sets, also what there is no command for, as its plugin is off.</summary>
    public IEnumerable<string> Named => _chords.Keys;

    /// <summary>The command of a chord in the nearest of these places that knows it, and else everywhere.</summary>
    /// <param name="places">The nearest first, as the tool in hand and then the panel.</param>
    public string? Find(Chord chord, params ReadOnlySpan<string> places)
    {
        foreach (var place in places)
            if (_commands.TryGetValue((place, chord), out var command)) return command;
        return _commands.GetValueOrDefault((Everywhere, chord));
    }

    /// <summary>The chords that do a command, without those that others took from it.</summary>
    public IReadOnlyList<Chord> Of(string command) =>
        _chords.TryGetValue(command, out var has) ? [.. has.Chords.Where(chord => _commands.GetValueOrDefault((has.Place, chord)) == command)] : [];

    /// <summary>The place a command's keys count in.</summary>
    public string PlaceOf(string command) => _chords.TryGetValue(command, out var has) ? has.Place : Everywhere;

    /// <summary>The command that has a chord in this very place.</summary>
    public string? Has(string place, Chord chord) => _commands.GetValueOrDefault((place, chord));

    /// <summary>The first chord of a command as text, for menus and tips; null where it has none.</summary>
    public string? Shown(string command) => Of(command) is [var first, ..] ? Written(first) : null;

    /// <summary>A chord for a person: what is done with the mouse in the words of their language.</summary>
    public string Written(Chord chord) => chord.Written(NameOf ?? (act => act.ToString()));

    /// <summary>What an act of the mouse is called in the person's language.</summary>
    internal Func<PointerAct, string>? NameOf { get; init; }

    /// <summary>A set and all it stands on, the lowest first.</summary>
    /// <param name="find">A set by its id; null where there is none.</param>
    public static IReadOnlyList<KeySet> Chain(string id, Func<string, KeySet?> find)
    {
        var chain = new List<KeySet>();
        var seen = new HashSet<string>();
        for (var next = id; next is not null && seen.Add(next) && find(next) is { } set; next = set.Base) chain.Insert(0, set);
        return chain;
    }
}
