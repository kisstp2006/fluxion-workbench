// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Fluxion.Editor.Api;

/// <summary>What the editor remembers of a project for this person alone, as how something was looked at last. It is a file in the editor's own folder for the project,
/// so that nothing of it gets into the project. None of it is work: what cannot be read begins anew, and what cannot be written is left.
/// <code>
/// private readonly KeptOfProject&lt;Everything&gt; _kept = new(project, "graphs.json");
/// _kept.Value.Favourites.Add(id);
/// _kept.Save();
/// </code></summary>
/// <param name="project">Without one it is remembered until the program ends.</param>
/// <param name="fileName">A name that no other plugin has.</param>
public sealed class KeptOfProject<T>(IProject? project, string fileName) where T : class, new()
{
    private static readonly JsonSerializerOptions Readable = new() { WriteIndented = true, PropertyNameCaseInsensitive = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping, Converters = { new JsonStringEnumConverter() } };

    private T? _value;
    private string? _valueOf;

    private string? FilePath => project is { IsOpen: true } ? Path.Combine(project.OwnFolder, fileName) : null;

    /// <summary>What is remembered of the project that is open.</summary>
    public T Value
    {
        get
        {
            var file = FilePath;
            if (_value is null || _valueOf != file) (_value, _valueOf) = (Read(file) ?? new(), file);
            return _value;
        }
    }

    public void Save()
    {
        var value = Value;
        if (_valueOf is not { } file) return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, JsonSerializer.Serialize(value, Readable));
        }
        catch (Exception fault) when (fault is IOException or UnauthorizedAccessException) { }
    }

    private static T? Read(string? file)
    {
        try { return file is not null && File.Exists(file) ? JsonSerializer.Deserialize<T>(File.ReadAllText(file), Readable) : null; }
        catch (Exception fault) when (fault is IOException or UnauthorizedAccessException or JsonException) { return null; }
    }
}
