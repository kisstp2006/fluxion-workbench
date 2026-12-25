// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text.Json.Nodes;
using Fluxion.SceneText;

namespace Fluxion.Editor.Api;

/// <summary>A value given to a field of a file, or with null what was written taken away.</summary>
/// <param name="Path">As <see cref="JsonText"/> has it.</param>
public readonly record struct JsonChange(string Path, string? Json);

/// <summary>What is done to the texts of JSON files that need not be there. Every byte that a change is not about stays, and what nobody here knows too.</summary>
public static class JsonTexts
{
    private const string Empty = "{}";
    private const char ByteOrderMark = '\uFEFF';

    public static bool Same(JsonText? one, JsonText? other) => ReferenceEquals(one, other) || (one is null ? other is null : other is not null && one.Bytes.Span.SequenceEqual(other.Bytes.Span));

    /// <summary>The text with the changes; null where nothing is left to be said.</summary>
    /// <param name="text">Null for a file that is not there yet.</param>
    /// <param name="name">What a new one is called where something in it is wrong.</param>
    public static JsonText? With(JsonText? text, IEnumerable<JsonChange> changes, string name)
    {
        var now = text;
        foreach (var (path, json) in changes)
        {
            if (json is null && now?.Json(path) is null) continue;
            now = (now ?? JsonText.Read(System.Text.Encoding.UTF8.GetBytes(Empty), name)).With(path, json);
        }
        // An empty file that a person wrote is theirs, one that came of taking away the last field is of no use.
        return now is not null && !ReferenceEquals(now, text) && IsEmpty(now) ? null : now;
    }

    private static bool IsEmpty(JsonText text) => string.Concat(text.ToString().Where(letter => !char.IsWhiteSpace(letter) && letter != ByteOrderMark)) == Empty;

    /// <summary>What was changed from one text to another, done to a third that somebody else has written meanwhile.</summary>
    public static JsonText? Onto(JsonText? other, JsonText? before, JsonText? now, string name)
    {
        var paths = (before?.Keys ?? []).Union(now?.Keys ?? []).Select(JsonText.PathOf);
        return With(other, paths.Where(path => before?.Json(path) != now?.Json(path)).Select(path => new JsonChange(path, now?.Json(path))), name);
    }

    public static bool SameValue(string? one, string? other) => one == other || one is not null && other is not null && JsonNode.DeepEquals(SceneJson.Read(one), SceneJson.Read(other));
}
