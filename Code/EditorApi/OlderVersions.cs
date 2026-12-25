// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Fluxion.SceneText;
using Fluxion.Workbench.Settings;

namespace Fluxion.Editor.Api;

/// <summary>A version of a file that was saved over.</summary>
/// <param name="Saved">When it was, in this computer's time.</param>
/// <param name="File">Where it is kept.</param>
public sealed record OlderVersion(DateTime Saved, string File);

/// <summary>Puts files of a project on the disk, each whole or not at all, with the version before kept for as many times as the person wants. All
/// that saves a file the person made goes through here.</summary>
/// <param name="OwnFolder">The project's <see cref="IProject.OwnFolder"/>; nothing is kept where it is empty.</param>
/// <param name="Kept">How many versions of each file stay.</param>
public sealed record OlderVersions(string OwnFolder, Func<int> Kept)
{
    public const string KeptSetting = "fluxion.scene.versions-kept";
    /// <summary>How many there are unless the person's settings say otherwise.</summary>
    public const int UsuallyKept = 10;
    /// <summary>How the engine's saving calls them, by their time in UTC.</summary>
    private const string TimeFormat = "yyyy-MM-dd HH-mm-ss-fffffff";

    /// <summary>As the settings say it, also when they are changed later.</summary>
    public OlderVersions(string ownFolder, SettingStore settings) : this(ownFolder, () => settings.ValueOf(KeptSetting, UsuallyKept)) { }

    /// <exception cref="IOException">It cannot be written. The file is as it was.</exception>
    public void Save(ReadOnlyMemory<byte> bytes, string path) => SceneSaver.Save(bytes, path, FolderFor(path), Kept());
    /// <inheritdoc cref="Save(ReadOnlyMemory{byte}, string)"/>
    public void Save(SceneFile scene, string path) => SceneSaver.Save(scene, path, FolderFor(path), Kept());

    /// <summary>Takes a file away that has nothing to say any more, and keeps what it said.</summary>
    public void Delete(string path)
    {
        if (!File.Exists(path)) return;
        // Saved over by itself it is among the older ones, with all that is done for those.
        if (FolderFor(path) is not null) Save(File.ReadAllBytes(path), path);
        File.Delete(path);
    }

    /// <summary>Those of a file, the newest first.</summary>
    public IReadOnlyList<OlderVersion> Of(string path)
    {
        var folder = Path.Combine(FolderOf(OwnFolder, path), Path.GetFileName(path));
        if (OwnFolder.Length == 0 || !Directory.Exists(folder)) return [];
        var found = new List<OlderVersion>();
        foreach (var file in Directory.EnumerateFiles(folder))
            if (DateTime.TryParseExact(Path.GetFileNameWithoutExtension(file), TimeFormat, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var saved)) found.Add(new(saved, file));
        return [.. found.OrderByDescending(version => version.Saved)];
    }

    private string? FolderFor(string path) => OwnFolder.Length > 0 && Kept() > 0 ? FolderOf(OwnFolder, path) : null;

    /// <summary>The folder for those of a file: files of one name in different folders have different ones.</summary>
    private static string FolderOf(string ownFolder, string path)
    {
        const int Letters = 12;
        var folder = Encoding.UTF8.GetBytes(Path.GetDirectoryName(path)!.ToUpperInvariant());
        return Path.Combine(ownFolder, "versions", Convert.ToHexStringLower(SHA256.HashData(folder))[..Letters]);
    }
}
