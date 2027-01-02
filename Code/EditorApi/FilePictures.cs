// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Workbench.Interface;
using Fluxion.Workbench;

namespace Fluxion.Editor.Api;

/// <summary>Pictures of files that a panel shows, each read when it is first asked for. They go with the panel that has them.
/// <code>if (_pictures.Of(file) is { IsNone: false } picture) ui.Picture(picture, 64, 64);</code></summary>
public sealed class FilePictures(Shell shell) : IDisposable
{
    private readonly Dictionary<string, PictureId> _made = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>None where there is no such file, or it is no picture.</summary>
    public PictureId Of(string? file)
    {
        if (file is null) return default;
        if (_made.TryGetValue(file, out var known)) return known;
        var made = default(PictureId);
        try { if (File.Exists(file)) made = shell.Pictures.Add(File.ReadAllBytes(file)); }
        catch (Exception fault) when (fault is IOException or UnauthorizedAccessException or Fluxion.Image.ImageException) { }
        return _made[file] = made;
    }

    public void Dispose()
    {
        foreach (var picture in _made.Values)
            if (!picture.IsNone) shell.Pictures.Remove(picture);
        _made.Clear();
    }
}
