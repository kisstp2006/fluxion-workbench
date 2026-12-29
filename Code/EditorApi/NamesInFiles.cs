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
    /// <summary>By their paths from the project's folder.</summary>
    private readonly Dictionary<string, (AssetId Id, Task<T?> Read)> _known = new(StringComparer.OrdinalIgnoreCase);

    public NamesInFiles(Shell shell, IAssets assets, Func<string, T?> read)
    {
        (_shell, _assets, _read) = (shell, assets, read);
        assets.Changed += Forget;
    }

    /// <summary>What was read; null while it is being read, and where there is nothing to be had.</summary>
    /// <param name="asset">A part of a file stands for its file.</param>
    public T? Of(AssetId asset) => PathOf(asset) is { } file ? Of(file) : null;
    /// <param name="file">From the project's folder: one that nothing names yet has no id.</param>
    public T? Of(string file) => Reading(file) is { IsCompletedSuccessfully: true } read ? read.Result : null;

    public bool IsReading(string file) => !Reading(file).IsCompleted;

    private string? PathOf(AssetId asset) => _assets.Find(_assets.Database.TryGetPart(asset, out var owner, out _) ? owner : asset)?.Path;

    private Task<T?> Reading(string file)
    {
        lock (_known)
        {
            if (_known.TryGetValue(file, out var known)) return known.Read;
            var whole = Path.Combine(_assets.Database.ProjectRoot, file);
            var read = Task.Run(() =>
            {
                try { return _read(whole); }
                // A library that reads a kind of file has faults of its own for one that is broken.
                catch (Exception broken) when (broken is not OutOfMemoryException) { return null; }
            });
            _ = read.ContinueWith(_ => _shell.Redraw(), TaskScheduler.Default);
            _known[file] = (_assets.Find(file)?.Id ?? default, read);
            return read;
        }
    }

    private void Forget(IReadOnlyCollection<AssetId>? which)
    {
        lock (_known)
        {
            string[] others = [.. _known.Where(known => which is null || known.Value.Id.IsNone || which.Contains(known.Value.Id)).Select(known => known.Key)];
            foreach (var file in others) _known.Remove(file);
            if (others.Length == 0) return;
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
        if (ui.Choice(id, ref chosen, [.. numbers.Select(each => NameOf(each, names, none))], mixed: row.Value.IsMixed)) Give(numbers[chosen]);

        void Give(int given) => edits.Change(ui, row, (edit, _) => row.Set(edit, FieldRow.Json(given)));
    }

    /// <summary>What the field says where it is only shown; null where the names are not known, or the picked entities differ.</summary>
    public static string? WordsOf(FieldRow row, IReadOnlyList<string>? names, string? none) => names is null || row.Value.IsMixed ? null : NameOf((int)(row.NumberOn(row.Entities[0]) ?? 0), names, none);

    private static string NameOf(int number, IReadOnlyList<string> names, string? none) =>
        number >= 0 && number < names.Count ? names[number] : number == NoneNumber && none is not null ? none : number.ToString(CultureInfo.CurrentCulture);

    /// <summary>The one file that a field beside this one names on all the entities, by its id or by its path; null where they name several.</summary>
    /// <param name="key">The key of that field, <c>sprite_frames</c>.</param>
    public static AssetEntry? FileBeside(FieldRow row, string key, IAssets assets)
    {
        string? found = null;
        foreach (var entity in row.Entities)
        {
            var named = row.Owner.Json(entity, $"{row.Holder}/{key}") ?? row.Owner.Below(entity, $"{row.Holder}/{key}");
            if (named is null || found is not null && found != named) return null;
            found = named;
        }
        return SceneJson.Read(found)?.ToString() is not { } text ? null : AssetId.TryParse(text, out var asset) ? assets.Find(asset) : assets.Find(text);
    }
}
