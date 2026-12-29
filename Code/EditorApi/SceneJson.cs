// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Fluxion.Editor.Api;

/// <summary>JSON as the project's files have it: letters stand as they are typed, "á" as "á". All that is written into one goes
/// through here.</summary>
public static class SceneJson
{
    private static readonly JsonSerializerOptions Relaxed = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    private static readonly JsonDocumentOptions AsWritten = new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };

    /// <summary>Words as a JSON text, with its quotes.</summary>
    public static string Text(string words) => WithLetters(JsonSerializer.Serialize(words, Relaxed));

    public static string Of(JsonNode? node) => node is null ? "null" : WithLetters(node.ToJsonString(Relaxed));

    /// <summary>A thing as scenes are written: a line for each of its components.</summary>
    public static string OfThing(JsonObject thing) => $"{{\n{string.Join(",\n", thing.Select(member => $"{ThingIndent}  {Text(member.Key)}: {OneLine(member.Value)}"))}\n{ThingIndent}}}";

    /// <summary>How far in a thing stands in a scene's file.</summary>
    private const string ThingIndent = "    ";

    /// <summary>All of a value on one line, with a space within its brackets as people write it.</summary>
    public static string OneLine(JsonNode? value) => value switch
    {
        JsonObject { Count: > 0 } members => $"{{ {string.Join(", ", members.Select(member => $"{Text(member.Key)}: {OneLine(member.Value)}"))} }}",
        JsonArray { Count: > 0 } items => $"[{string.Join(", ", items.Select(OneLine))}]",
        _ => Of(value),
    };

    /// <summary>The encoder leaves letters as they are but for those that take two units, as pictures do: they are put back here.</summary>
    private static string WithLetters(string json)
    {
        const string FirstUnit = "\\uD";
        const int UnitLength = 6;
        if (!json.Contains(FirstUnit, StringComparison.Ordinal)) return json;
        var text = new StringBuilder(json.Length);
        for (var index = 0; index < json.Length; index++)
        {
            if (json[index] != '\\') text.Append(json[index]);
            else if (UnitAt(index) is { } high && char.IsHighSurrogate(high) && UnitAt(index + UnitLength) is { } low && char.IsLowSurrogate(low))
            {
                text.Append(high).Append(low);
                index += 2 * UnitLength - 1;
            }
            // What stands after the sign belongs to it, another such sign too.
            else text.Append(json[index]).Append(json[++index]);
        }
        return text.ToString();

        char? UnitAt(int index) => index + UnitLength <= json.Length && json[index] == '\\' && json[index + 1] == 'u' && ushort.TryParse(json.AsSpan(index + 2, UnitLength - 2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var unit) ? (char)unit : null;
    }

    /// <summary>Reads JSON that may have comments; null for <c>null</c>, for none, and for what is no JSON.</summary>
    public static JsonNode? Read(string? json)
    {
        try { return json is null ? null : JsonNode.Parse(json, null, AsWritten); }
        catch (JsonException) { return null; }
    }

    /// <summary>Gives the things that a value names other names, in place.</summary>
    /// <param name="named">The other name; null to leave one as it is.</param>
    public static void Rename(JsonNode? node, Func<Guid, Guid?> named)
    {
        const int UuidLength = 36;
        switch (node)
        {
            case JsonObject members:
                foreach (var (key, value) in members.ToList())
                    if (Renamed(value) is { } text) members[key] = text;
                    else Rename(value, named);
                break;
            case JsonArray items:
                for (var index = 0; index < items.Count; index++)
                    if (Renamed(items[index]) is { } text) items[index] = text;
                    else Rename(items[index], named);
                break;
        }

        string? Renamed(JsonNode? value) => value is JsonValue words && words.GetValueKind() == JsonValueKind.String && words.GetValue<string>() is { Length: UuidLength } text && Guid.TryParse(text, out var uuid)
            ? named(uuid)?.ToString() : null;
    }

    /// <summary>Whether two values are the same, numbers to the digits a scene has. An object is where it says nothing else than the other,
    /// which may say more.</summary>
    public static bool AreSame(JsonNode? one, JsonNode? other)
    {
        const double Near = 1e-6;
        return (one, other) switch
        {
            (JsonObject here, JsonObject there) => here.All(member => there.ContainsKey(member.Key) && AreSame(member.Value, there[member.Key])),
            (JsonArray here, JsonArray there) => here.Count == there.Count && here.Zip(there).All(pair => AreSame(pair.First, pair.Second)),
            (JsonValue here, JsonValue there) when here.GetValueKind() == JsonValueKind.Number && there.GetValueKind() == JsonValueKind.Number =>
                Math.Abs(here.GetValue<double>() - there.GetValue<double>()) <= Near * Math.Max(1, Math.Abs(there.GetValue<double>())),
            _ => JsonNode.DeepEquals(one, other),
        };
    }
}
