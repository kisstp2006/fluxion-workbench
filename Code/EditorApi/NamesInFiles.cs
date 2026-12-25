// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Globalization;
using Fluxion.Core.Assets;
using Fluxion.Workbench;
using Fluxion.Workbench.Interface;

namespace Fluxion.Editor.Api;

/// <summary>What is read out of files of the project to be chosen from, as the animations of a model: read beside the window, and kept until
/// the files are others.
/// <code>var names = _animations.Of(asset.Id) ?? [];</code></summary>
/// <param name="read">Reads a file, whole path, on another thread; what it throws for a file that is broken means there is nothing.</param>
public sealed class NamesInFiles<T> : IDisposable where T : class
{
    private readonly Shell _shell;
    private readonly IAssets _assets;
    private readonly Func<string, T?> _read;
    private readonly Dictionary<AssetId, Task<T?>> _known = [];

    public NamesInFiles(Shell shell, IAssets assets, Func<string, T?> read)
    {
        (_shell, _assets, _read) = (shell, assets, read);
        assets.Changed += Forget;
    }

    /// <summary>What was read; null while it is being read, and where there is nothing to be had.</summary>
    /// <param name="asset">A part of a file stands for its file.</param>
    public T? Of(AssetId asset) => Reading(asset) is { IsCompletedSuccessfully: true } read ? read.Result : null;

    public bool IsReading(AssetId asset) => !Reading(asset).IsCompleted;

    private Task<T?> Reading(AssetId asset)
    {
        if (_assets.Database.TryGetPart(asset, out var owner, out _)) asset = owner;
        lock (_known)
        {
            if (_known.TryGetValue(asset, out var known)) return known;
            if (asset.IsNone || _assets.Find(asset) is not { } entry) return Task.FromResult<T?>(null);
            var file = Path.Combine(_assets.Database.ProjectRoot, entry.Path);
            var read = Task.Run(() =>
            {
                try { return _read(file); }
                // A library that reads a kind of file has faults of its own for one that is broken.
                catch (Exception broken) when (broken is not OutOfMemoryException) { return null; }
            });
            _ = read.ContinueWith(_ => _shell.Redraw(), TaskScheduler.Default);
            return _known[asset] = read;
        }
    }

    private void Forget(IReadOnlyCollection<AssetId>? which)
    {
        lock (_known)
        {
            if (which is null) _known.Clear();
            else foreach (var asset in which) _known.Remove(asset);
        }
        _shell.Redraw();
    }

    public void Dispose() => _assets.Changed -= Forget;
}

/// <summary>A field whose number stands for a name in a file, as the place of an animation among those of its file: it is chosen by the name.</summary>
public static class NamedNumbers
{
    /// <summary>What stands for none of them.</summary>
    private const int NoneNumber = -1;

    /// <param name="names">In the order of their numbers; null where they are not known, and the number itself is shown.</param>
    /// <param name="none">What -1 is called; null where the field has to name one.</param>
    public static void Draw(PanelUi ui, string id, FieldRow row, IFieldEdits edits, IReadOnlyList<string>? names, string? none)
    {
        var number = (int)(row.NumberOn(row.Entities[0]) ?? 0);
        if (names is null)
        {
            if (ui.Number(id, ref number, new() { Mixed = row.Value.IsMixed, Least = none is null ? 0 : NoneNumber })) Give(number);
            return;
        }
        List<int> numbers = [.. Enumerable.Range(0, names.Count)];
        if (none is not null) numbers.Insert(0, NoneNumber);
        // One that no name stands for any more is shown as it is, and can be left so.
        if (!numbers.Contains(number)) numbers.Add(number);
        var chosen = numbers.IndexOf(number);
        if (ui.Choice(id, ref chosen, [.. numbers.Select(NameOf)], mixed: row.Value.IsMixed)) Give(numbers[chosen]);

        string NameOf(int each) => each >= 0 && each < names.Count ? names[each] : each == NoneNumber && none is not null ? none : each.ToString(CultureInfo.CurrentCulture);
        void Give(int given) => edits.Change(ui, row, (edit, _) => row.Set(edit, FieldRow.Json(given)));
    }

    /// <summary>The one file that a field beside this one names on all the entities; none where they name several.</summary>
    /// <param name="key">The key of that field, <c>sprite_frames</c>.</param>
    public static AssetId FileBeside(FieldRow row, string key, AssetDatabase database)
    {
        string? found = null;
        foreach (var entity in row.Entities)
        {
            var named = row.Owner.Json(entity, $"{row.Holder}/{key}") ?? row.Owner.Below(entity, $"{row.Holder}/{key}");
            if (named is null || found is not null && found != named) return default;
            found = named;
        }
        return SceneJson.Read(found)?.ToString() is { } text && database.TryParse(text, out var asset) ? asset : default;
    }
}
