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
    private bool _isBroken, _isUnwritten;

    public SettingFile(string path)
    {
        Path = System.IO.Path.GetFullPath(path);
        Read();
    }

    public string Path { get; }

    /// <summary>What is wrong with the file; null when all is well. Its last good values count on meanwhile, and the next
    /// change made here puts one that cannot be understood aside as <c>.broken</c>.</summary>
    public string? Fault { get; private set; }

    /// <summary>It could not be opened the last time, and is to be read again: what is in it is not known.</summary>
    internal bool IsUnread { get; private set; }

    public IReadOnlyDictionary<string, JsonNode?> Values => _values;

    /// <summary>Reads the file if its text is another than the one known here.</summary>
    /// <returns>Whether it was.</returns>
    public bool Read()
    {
        string text;
        try { text = WholeFile.Read(Path); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // Another program is writing it just now, or it is closed to us.
            (Fault, IsUnread) = (error.Message, true);
            return false;
        }
        IsUnread = false;
        if (!_isBroken) Fault = null;
        if (text == _text) return false;
        _text = text;
        try
        {
            var root = string.IsNullOrWhiteSpace(text) ? new JsonObject() : JsonNode.Parse(text, null, AsPeopleWrite) as JsonObject ?? throw new JsonException("it is to be an object, in { }");
            _values = new(root.ToDictionary(pair => pair.Key, pair => pair.Value?.DeepClone()), StringComparer.Ordinal);
            (Fault, _isBroken) = (null, false);
        }
        catch (Exception error) when (error is JsonException or ArgumentException)
        {
            (Fault, _isBroken) = (error.Message, true);
        }
        return true;
    }

    /// <summary>Has what stands under a former id stand under another one, unless that has a value of its own. The file is written with the next change.</summary>
    internal void Rename(string former, string id)
    {
        if (_values.Remove(former, out var value)) _values.TryAdd(id, value);
    }

    /// <summary>Gives a value, or takes it away with null, and writes the file. Where that fails the value counts until the
    /// file is read again, and <see cref="Fault"/> says why.</summary>
    internal void Set(string id, JsonNode? value)
    {
        var isSo = value is null ? !_values.ContainsKey(id) : _values.TryGetValue(id, out var old) && JsonNode.DeepEquals(old, value);
        if (isSo && !_isUnwritten) return;
        if (value is null) _values.Remove(id);
        else _values[id] = value.DeepClone();
        _isUnwritten = true;
        // It would be written over with what little is known of it.
        if (IsUnread) return;
        var text = new JsonObject(_values.Select(pair => KeyValuePair.Create(pair.Key, pair.Value?.DeepClone()))).ToJsonString(Written) + "\n";
        try
        {
            if (_isBroken) WholeFile.PutAside(Path);
            WholeFile.Write(Path, text);
            (_text, Fault, _isBroken, _isUnwritten) = (text, null, false, false);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Fault = error.Message;
        }
    }
}
