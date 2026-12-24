// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Fluxion.Workbench.Look;

/// <summary>A theme as its file says it: only what differs from its base.
/// <code>{ "base": "fluxion.dark", "accent": "#FF9E58", "tint": 20, "colours": { "mark.prefab": "#94A8FF" }, "sizes": { "corner": 4 } }</code></summary>
public sealed record ThemeFile
{
    private static readonly JsonDocumentOptions AsPeopleWrite = new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };
    private static readonly JsonSerializerOptions Written = new() { WriteIndented = true, NewLine = "\n", Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>The id of the theme it stands on; null for one that says all itself.</summary>
    public string? Base { get; init; }
    public Color? Accent { get; init; }
    /// <summary>How much of the accent the grounds take on, 0 to 100.</summary>
    public double? Tint { get; init; }
    public IReadOnlyDictionary<string, Color> Colours { get; init; } = new Dictionary<string, Color>();
    /// <summary>The colours that take on some of the accent: the grounds everything stands on.</summary>
    public IReadOnlyList<string> Tinted { get; init; } = [];
    /// <summary>The colours that were chosen beside the file's own accent, and turn with it when the user takes another.</summary>
    public IReadOnlyList<string> WithAccent { get; init; } = [];
    /// <summary>Sizes in pixels at 100 %, by their names.</summary>
    public IReadOnlyDictionary<string, double> Sizes { get; init; } = new Dictionary<string, double>();
    /// <summary>Other sizes for some of them, by the name of the room between things: <c>compact</c>, <c>roomy</c>.</summary>
    public IReadOnlyDictionary<string, IReadOnlyDictionary<string, double>> Rooms { get; init; } = new Dictionary<string, IReadOnlyDictionary<string, double>>();

    /// <exception cref="FormatException">The text is no theme; the message says what is wrong.</exception>
    public static ThemeFile Parse(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json, AsPeopleWrite);
            var theme = new ThemeFile();
            foreach (var member in document.RootElement.EnumerateObject())
                theme = member.Name switch
                {
                    "base" => theme with { Base = member.Value.GetString() },
                    "accent" => theme with { Accent = Colour(member) },
                    "tint" => theme with { Tint = member.Value.GetDouble() },
                    "colours" => theme with { Colours = member.Value.EnumerateObject().ToDictionary(each => each.Name, Colour) },
                    "tinted" => theme with { Tinted = Names(member.Value) },
                    "withAccent" => theme with { WithAccent = Names(member.Value) },
                    "sizes" => theme with { Sizes = Numbers(member.Value) },
                    "rooms" => theme with { Rooms = member.Value.EnumerateObject().ToDictionary(each => each.Name, each => Numbers(each.Value)) },
                    // Something a later version knows.
                    _ => theme,
                };
            return theme;
        }
        catch (Exception error) when (error is JsonException or InvalidOperationException or ArgumentException)
        {
            throw new FormatException("this is no theme: " + error.Message, error);
        }
    }

    /// <summary>The theme as a file, to be shared or kept as one's own.</summary>
    public string ToJson()
    {
        static JsonArray List(IEnumerable<string> names) => new([.. names.Select(name => (JsonNode)name)]);
        static JsonObject Pairs(IReadOnlyDictionary<string, double> numbers) => new(numbers.Select(pair => KeyValuePair.Create(pair.Key, (JsonNode?)pair.Value)));
        var all = new JsonObject();
        if (Base is not null) all["base"] = Base;
        if (Accent is { } accent) all["accent"] = accent.ToHex();
        if (Tint is { } tint) all["tint"] = tint;
        if (Colours.Count > 0) all["colours"] = new JsonObject(Colours.Select(pair => KeyValuePair.Create(pair.Key, (JsonNode?)pair.Value.ToHex())));
        if (Tinted.Count > 0) all["tinted"] = List(Tinted);
        if (WithAccent.Count > 0) all["withAccent"] = List(WithAccent);
        if (Sizes.Count > 0) all["sizes"] = Pairs(Sizes);
        if (Rooms.Count > 0) all["rooms"] = new JsonObject(Rooms.Select(pair => KeyValuePair.Create(pair.Key, (JsonNode?)Pairs(pair.Value))));
        return all.ToJsonString(Written) + "\n";
    }

    private static Color Colour(JsonProperty member) => Color.TryParse(member.Value.GetString(), out var colour) ? colour
        : throw new FormatException($"{member.Name} is to be a colour as #2FD0C2, and is {member.Value.GetRawText()}");

    private static string[] Names(JsonElement list) => [.. list.EnumerateArray().Select(each => each.GetString() ?? throw new FormatException("a list of names has something in it that is none"))];

    private static IReadOnlyDictionary<string, double> Numbers(JsonElement pairs) => pairs.EnumerateObject().ToDictionary(each => each.Name, each => each.Value.GetDouble());
}
