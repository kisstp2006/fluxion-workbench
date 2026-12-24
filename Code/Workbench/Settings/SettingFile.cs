// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Fluxion.Workbench.Settings;

/// <summary>A file of values by the ids of their settings, which holds only what somebody chose. Values of settings that are
/// not known, as those of a plugin that is off, are kept.</summary>
public sealed class SettingFile
{
    private static readonly JsonDocumentOptions AsPeopleWrite = new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };
    private static readonly JsonSerializerOptions Written = new() { WriteIndented = true, NewLine = "\n", Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private SortedDictionary<string, JsonNode?> _values = new(StringComparer.Ordinal);
    private string? _text;

    public SettingFile(string path)
    {
        Path = System.IO.Path.GetFullPath(path);
        Read();
    }

    public string Path { get; }

    /// <summary>What is wrong with the file; null when all is well. Its last good values count on meanwhile, and the next
    /// change made here puts the broken one aside as <c>.broken</c>.</summary>
    public string? Fault { get; private set; }

    public IReadOnlyDictionary<string, JsonNode?> Values => _values;

    /// <summary>Reads the file if its text is another than the one known here.</summary>
    /// <returns>Whether it was.</returns>
    public bool Read()
    {
        string text;
        try
        {
            text = File.Exists(Path) ? File.ReadAllText(Path) : "";
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // Another program is writing it just now, or it is closed to us.
            Fault = error.Message;
            return false;
        }
        if (text == _text) return false;
        _text = text;
        try
        {
            var root = string.IsNullOrWhiteSpace(text) ? new JsonObject() : JsonNode.Parse(text, null, AsPeopleWrite) as JsonObject ?? throw new JsonException("it is to be an object, in { }");
            _values = new(root.ToDictionary(pair => pair.Key, pair => pair.Value?.DeepClone()), StringComparer.Ordinal);
            Fault = null;
        }
        catch (Exception error) when (error is JsonException or ArgumentException)
        {
            Fault = error.Message;
        }
        return true;
    }

    /// <summary>Gives a value, or takes it away with null, and writes the file.</summary>
    /// <exception cref="IOException">The file cannot be written; the value counts until the program ends.</exception>
    internal void Set(string id, JsonNode? value)
    {
        if (value is null ? !_values.Remove(id) : _values.TryGetValue(id, out var old) && JsonNode.DeepEquals(old, value)) return;
        if (value is not null) _values[id] = value.DeepClone();
        if (Fault is not null && File.Exists(Path)) File.Move(Path, Path + ".broken", overwrite: true);
        _text = new JsonObject(_values.Select(pair => KeyValuePair.Create(pair.Key, pair.Value?.DeepClone()))).ToJsonString(Written) + "\n";
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path)!);
        // Whole or not at all: another window may read it at any time.
        var unfinished = $"{Path}.{Environment.ProcessId}";
        File.WriteAllText(unfinished, _text);
        File.Move(unfinished, Path, overwrite: true);
        Fault = null;
    }
}
