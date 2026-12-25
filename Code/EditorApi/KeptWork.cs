// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Fluxion.Workbench.Settings;

namespace Fluxion.Editor.Api;

/// <summary>Work on a document that was not saved when the editor ended without being closed.</summary>
/// <param name="Kept">The file it lies in, which tells it from others.</param>
/// <param name="Kind">The whole id of the document's kind.</param>
/// <param name="Path">The file it is of, whole. It need not be there.</param>
/// <param name="Steps">About how many steps there were since it was saved.</param>
/// <param name="Last">When the last one was done, in this computer's time.</param>
public sealed record KeptWork(string Kept, string Kind, string Path, int Steps, DateTime Last);

/// <summary>What would be another than on the disk, were work given back.</summary>
/// <param name="Lines">For a person, each a line of its own.</param>
/// <param name="Warnings">What is to be known before, as that the file was written since.</param>
public sealed record KeptLook(IReadOnlyList<string> Lines, IReadOnlyList<string> Warnings)
{
    public static readonly KeptLook Nothing = new([], []);
}

/// <summary>A file of a document as it lies among the work that was kept.</summary>
/// <param name="File">Whole.</param>
/// <param name="Saved">As it was on the disk; null where there was none, as in the others.</param>
/// <param name="WithoutLast">As it was before the last step.</param>
/// <param name="Now">As it was in the end.</param>
public sealed record KeptFile(string File, byte[]? Saved, byte[]? WithoutLast, byte[]? Now);

/// <summary>Where the work of one open document is kept while it is not saved: a file that is written whole each time, and one beside it that stays
/// locked for as long as somebody works on it, so that no other editor takes the work for lost. Nothing here needs the window's thread.</summary>
public sealed class KeptStore : IDisposable
{
    private const string Folder = "unsaved", Aside = "aside", Ending = ".work.json", HeldEnding = ".held";

    private readonly string _ownFolder, _kind;
    private readonly Lock _lock = new();
    private string? _file;
    private FileStream? _held;

    /// <param name="ownFolder">The project's <see cref="IProject.OwnFolder"/>.</param>
    /// <param name="kind">The whole id of the document's kind.</param>
    public KeptStore(string ownFolder, string kind) => (_ownFolder, _kind) = (ownFolder, kind);

    /// <summary>Whether something of it lies there.</summary>
    public bool Has
    {
        get { lock (_lock) return _file is not null && File.Exists(_file); }
    }

    /// <summary>Writes the work down in place of what was written before.</summary>
    /// <exception cref="IOException">It cannot be written; what was there stays.</exception>
    public void Write(string path, int steps, IReadOnlyList<KeptFile> files)
    {
        lock (_lock)
        {
            if (_ownFolder.Length == 0) return;
            _file ??= Free(path);
            static JsonNode? Of(byte[]? bytes) => bytes is null ? null : Convert.ToBase64String(bytes);
            var all = new JsonArray();
            foreach (var file in files) all.Add(new JsonObject { ["file"] = file.File, ["saved"] = Of(file.Saved), ["without_last"] = Of(file.WithoutLast), ["now"] = Of(file.Now) });
            WholeFile.Write(_file, SceneJson.Of(new JsonObject { ["kind"] = _kind, ["path"] = path, ["steps"] = steps, ["last"] = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture), ["files"] = all }));
        }
    }

    /// <summary>A name that is neither held by another editor nor has work in it that was not asked about yet.</summary>
    private string Free(string path)
    {
        const int Letters = 12;
        var folder = Path.Combine(_ownFolder, Folder);
        Directory.CreateDirectory(folder);
        var name = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(path.ToUpperInvariant())))[..Letters];
        for (var number = 1; ; number++)
        {
            var file = Path.Combine(folder, $"{name}-{number}{Ending}");
            if (!File.Exists(file) && (_held = Hold(file)) is not null) return file;
        }
    }

    private static FileStream? Hold(string file)
    {
        // It goes with the program that holds it, however that ends.
        try { return new(file + HeldEnding, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose); }
        catch (Exception held) when (held is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>Goes on with work that was given back: it goes when this is saved or given up.</summary>
    /// <returns>False where somebody else has it.</returns>
    public bool GoOnWith(KeptWork work)
    {
        lock (_lock)
        {
            if (Hold(work.Kept) is not { } held) return false;
            Drop();
            (_file, _held) = (work.Kept, held);
            return true;
        }
    }

    /// <summary>It was saved, or given up by the person.</summary>
    public void Forget()
    {
        lock (_lock) Drop();
    }

    private void Drop()
    {
        try { if (_file is not null) File.Delete(_file); }
        catch (Exception fault) when (fault is IOException or UnauthorizedAccessException) { }
        LetGo();
    }

    private void LetGo()
    {
        _held?.Dispose();
        (_held, _file) = (null, null);
    }

    /// <summary>Lets go of it and leaves what lies there, for the next one to find.</summary>
    public void Dispose()
    {
        lock (_lock) LetGo();
    }

    // ---- What was left

    /// <summary>The work of a kind that nobody has at hand, the newest first.</summary>
    public static IReadOnlyList<KeptWork> Find(string ownFolder, string kind)
    {
        var folder = Path.Combine(ownFolder, Folder);
        if (ownFolder.Length == 0 || !Directory.Exists(folder)) return [];
        var found = new List<KeptWork>();
        foreach (var file in Directory.EnumerateFiles(folder, "*" + Ending))
        {
            if (Read(file) is not { } json || (string?)json["kind"] != kind || (string?)json["path"] is not { } path) continue;
            using var held = Hold(file);
            if (held is null) continue;
            var last = DateTime.TryParse((string?)json["last"], CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var time) ? time.ToLocalTime() : File.GetLastWriteTime(file);
            found.Add(new(file, kind, path, (int?)json["steps"] ?? 1, last));
        }
        return [.. found.OrderByDescending(work => work.Last)];
    }

    /// <summary>What lies there of its files.</summary>
    public static IReadOnlyList<KeptFile> FilesOf(KeptWork work)
    {
        static byte[]? Of(JsonNode? text) => (string?)text is { } bytes ? Convert.FromBase64String(bytes) : null;
        try { return Read(work.Kept)?["files"] is JsonArray files ? [.. files.Select(file => new KeptFile((string)file!["file"]!, Of(file["saved"]), Of(file["without_last"]), Of(file["now"])))] : []; }
        catch (Exception broken) when (broken is FormatException or InvalidOperationException or NullReferenceException or ArgumentNullException) { return []; }
    }

    private static JsonObject? Read(string file)
    {
        try { return SceneJson.Read(WholeFile.Read(file)) as JsonObject; }
        catch (Exception fault) when (fault is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>It is asked about no more, and lies in a folder beside the others.</summary>
    public static void PutAside(KeptWork work)
    {
        var folder = Path.Combine(Path.GetDirectoryName(work.Kept)!, Aside);
        Directory.CreateDirectory(folder);
        if (File.Exists(work.Kept)) File.Move(work.Kept, Path.Combine(folder, $"{work.Last:yyyy-MM-dd HH-mm-ss} {Path.GetFileName(work.Path)}{Ending}"), overwrite: true);
    }
}
