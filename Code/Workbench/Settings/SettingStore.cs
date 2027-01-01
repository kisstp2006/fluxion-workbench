// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text.Json.Nodes;
using Fluxion.Plugins.Kernel;
using Fluxion.Workbench.Commands;

namespace Fluxion.Workbench.Settings;

/// <summary>Where a value comes from, the nearest last.</summary>
public enum SettingPlace { Standard, Plugin, User, Project }

/// <summary>A value in a file that its setting cannot take.</summary>
public sealed record SettingProblem(string File, string Id, string Message);

/// <summary>All settings, and the files their values are in: a plugin's, the user's and the project's, of which the nearest
/// that has a value wins. What is chosen is written at once, and only where it differs from what would count without it.
/// One thread at a time may use it, the window's.</summary>
public sealed class SettingStore : IDisposable
{
    private readonly SortedDictionary<string, Setting> _settings = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Setting> _ofRows = [];
    private readonly Dictionary<SettingPlace, FileSystemWatcher> _watched = [];
    private List<SettingFile> _ofPlugins = [];
    private int _touched;

    /// <param name="user">The file of the user's own values, which need not be there yet; null for none.</param>
    public SettingStore(string? user = null)
    {
        if (user is null) return;
        User = new(user);
        Watch(SettingPlace.User, User);
    }

    public SettingFile? User { get; }
    public SettingFile? Project { get; private set; }
    public IReadOnlyCollection<Setting> All => _settings.Values;

    /// <summary>A setting's value has become another.</summary>
    public event Action<Setting>? Changed;

    /// <summary>A file was changed from outside. It is raised on any thread: wake the window with it, which then calls
    /// <see cref="ReadChanges"/>.</summary>
    public event Action? FileTouched;

    /// <summary>What in the files is wrong, as it is now.</summary>
    public IEnumerable<SettingProblem> Problems
    {
        get
        {
            foreach (var file in Files)
            {
                if (file.Fault is { } fault) yield return new(file.Path, "", fault);
                foreach (var (id, value) in file.Values)
                    if (_settings.TryGetValue(id, out var setting) && !setting.CanBe(value)) yield return new(file.Path, id, $"{value?.ToJsonString() ?? "null"} is nothing {id} can be");
            }
        }
    }

    public Setting? Find(string id) => _settings.GetValueOrDefault(id);

    /// <summary>A setting by its id and type, whoever gives it.</summary>
    /// <exception cref="KeyNotFoundException">Nobody gives such a one, or it is of another type.</exception>
    public Setting<T> Of<T>(string id) where T : notnull => Find(id) switch
    {
        Setting<T> setting => setting,
        null => throw new KeyNotFoundException($"there is no setting {id}"),
        var other => throw new KeyNotFoundException($"{id} is a {other.GetType().GetGenericArguments()[0].Name}, and no {typeof(T).Name}"),
    };

    /// <summary>The value of a setting, or another where nobody gives such a one: for what works without the plugin too.</summary>
    public T ValueOf<T>(string id, T otherwise) where T : notnull => Find(id) is Setting<T> setting ? setting.Value : otherwise;

    /// <summary>Adds a setting. Disposing what is returned takes it away; its value stays in the files.</summary>
    public IDisposable Add(Setting setting)
    {
        if (!_settings.TryAdd(setting.Id, setting)) throw new ArgumentException($"there is a setting {setting.Id} already", nameof(setting));
        setting.Store = this;
        Take(setting);
        return new Undoing(() =>
        {
            setting.Store = null;
            _settings.Remove(setting.Id);
        });
    }

    /// <summary>Takes the settings and files of values that the plugins' cards tell of, in place of those it took before.
    /// A setting that is the same still keeps its object.</summary>
    public void Refresh(IEditorContext editor, RowFiles files, Words words)
    {
        var told = editor.Rows<SettingAttribute>().Select(row => FromRow(row, words)).ToDictionary(setting => setting.Id);
        foreach (var (id, former) in _ofRows.ToArray())
        {
            if (told.TryGetValue(id, out var now) && now.IsAs(former)) continue;
            if (_settings.GetValueOrDefault(id) == former) _settings.Remove(id);
            _ofRows.Remove(id);
        }
        _ofPlugins = [.. editor.Rows<SettingValuesAttribute>().Select(row => files.PathOf(row)).OfType<string>().Select(path => new SettingFile(path))];
        foreach (var setting in told.Values)
            if (!_settings.ContainsKey(setting.Id))
            {
                _ofRows[setting.Id] = setting;
                Add(setting);
            }
        TakeAll();
    }

    /// <summary>Takes the values of a project's file, or of none.</summary>
    public void OpenProject(string? file)
    {
        if (_watched.Remove(SettingPlace.Project, out var watcher)) watcher.Dispose();
        Project = file is null ? null : new(file);
        if (Project is not null) Watch(SettingPlace.Project, Project);
        TakeAll();
    }

    /// <summary>Where a setting's value comes from.</summary>
    public SettingPlace PlaceOf(Setting setting)
    {
        foreach (var place in (ReadOnlySpan<SettingPlace>)[SettingPlace.Project, SettingPlace.User, SettingPlace.Plugin])
            if (FilesOf(place).Any(file => file.Values.TryGetValue(setting.Id, out var value) && setting.CanBe(value))) return place;
        return SettingPlace.Standard;
    }

    /// <summary>The value that counts again once the one chosen at a place is put back.</summary>
    internal JsonNode? Behind(Setting setting, SettingPlace place) => ValueWithout(setting, place);

    /// <summary>Gives a setting a value from its JSON, for a page that knows only its shape.</summary>
    public void Set(Setting setting, JsonNode? value, SettingPlace place)
    {
        Write(setting, place, () => JsonNode.DeepEquals(value, ValueWithout(setting, place)) ? null : value);
    }

    /// <summary>Takes a chosen value away, so that the next one counts again.</summary>
    public void PutBack(Setting setting, SettingPlace place = SettingPlace.User)
    {
        Write(setting, place, () => null);
    }

    /// <summary>Reads files that another program or another window changed. Costs nothing where none was.</summary>
    /// <returns>Whether one was changed.</returns>
    public bool ReadChanges()
    {
        if (Interlocked.Exchange(ref _touched, 0) == 0) return false;
        var changed = false;
        foreach (var file in Files)
        {
            changed |= file.Read();
            // Somebody is writing it at this moment: it is tried again at the next turn.
            if (file.IsUnread) Volatile.Write(ref _touched, 1);
        }
        if (changed) TakeAll();
        return changed;
    }

    public void Dispose()
    {
        foreach (var watcher in _watched.Values) watcher.Dispose();
        _watched.Clear();
    }

    private IEnumerable<SettingFile> Files => [.. FilesOf(SettingPlace.Project), .. FilesOf(SettingPlace.User), .. _ofPlugins];

    private IEnumerable<SettingFile> FilesOf(SettingPlace place) => place switch
    {
        SettingPlace.Project => Project is null ? [] : [Project],
        SettingPlace.User => User is null ? [] : [User],
        SettingPlace.Plugin => _ofPlugins,
        _ => [],
    };

    private SettingFile FileOf(SettingPlace place) => place switch
    {
        SettingPlace.User or SettingPlace.Project => FilesOf(place).FirstOrDefault() ?? throw new InvalidOperationException($"there is no file for the {place.ToString().ToLowerInvariant()}'s settings"),
        _ => throw new ArgumentOutOfRangeException(nameof(place), "values are chosen by the user or for the project"),
    };

    /// <summary>The value that counts: with a place, what would count below it.</summary>
    private JsonNode? ValueWithout(Setting setting, SettingPlace? place)
    {
        for (var each = place is { } above ? above - 1 : SettingPlace.Project; each > SettingPlace.Standard; each--)
            foreach (var file in FilesOf(each))
                if (file.Values.TryGetValue(setting.Id, out var value) && setting.CanBe(value)) return value;
        return setting.Standard;
    }

    private void Take(Setting setting)
    {
        if (setting.Formerly.Length > 0)
            foreach (var file in Files) file.Rename(setting.Formerly, setting.Id);
        var changed = false;
        void Note() => changed = true;
        setting.Changed += Note;
        setting.Take(ValueWithout(setting, null));
        setting.Changed -= Note;
        if (changed) Changed.Tell(setting);
    }

    private void Write(Setting setting, SettingPlace place, Func<JsonNode?> value)
    {
        var file = FileOf(place);
        // What another window wrote in the meantime is kept.
        var isChanged = file.Read();
        if (setting.Formerly.Length > 0) file.Rename(setting.Formerly, setting.Id);
        file.Set(setting.Id, value());
        if (!_watched.ContainsKey(place)) Watch(place, file);
        if (isChanged) TakeAll();
        else Take(setting);
    }

    private void TakeAll()
    {
        foreach (var setting in _settings.Values.ToArray()) Take(setting);
    }

    private void Watch(SettingPlace place, SettingFile file)
    {
        var folder = Path.GetDirectoryName(file.Path)!;
        if (!Directory.Exists(folder)) return;
        var watcher = new FileSystemWatcher(folder, Path.GetFileName(file.Path)) { NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size };
        void Touched(object sender, FileSystemEventArgs told)
        {
            Volatile.Write(ref _touched, 1);
            FileTouched.Tell();
        }
        watcher.Changed += Touched;
        watcher.Created += Touched;
        watcher.Deleted += Touched;
        watcher.Renamed += Touched;
        watcher.EnableRaisingEvents = true;
        _watched[place] = watcher;
    }

    private static Setting FromRow(PluginRow row, Words words)
    {
        var standard = row.Text("default") ?? "";
        var shape = row.Choice("of", SettingShape.Switch);
        string[] pages = [.. RowValues.Several(row.Text("page")).Select(page => CommandTable.Whole(row, page))];
        return shape switch
        {
            SettingShape.Switch => Made(standard == "true"),
            SettingShape.Whole => Made((int)row.Number("default", 0)),
            SettingShape.Number => Made(row.Number("default", 0)),
            SettingShape.Colour => Made(Color.TryParse(standard, out var colour) ? colour : Color.White),
            _ => Made(standard),
        };
        Setting Made<T>(T value) where T : notnull => new Setting<T>(row.Id, value, shape)
        {
            Page = pages.FirstOrDefault() ?? "", AlsoOn = [.. pages.Skip(1)], Group = row.Text("group") ?? "", Order = row.Order, Title = row.Title(words), Tip = row.Tip(words), Says = words.Find(row.Id + ".says"), AsButtons = row.Yes("asButtons"),
            Range = (row.Number("least", double.NegativeInfinity), row.Number("most", double.PositiveInfinity)), Step = row.Number("step", 0), Unit = row.Text("unit"),
            Choices = [.. RowValues.Several(row.Text("choices")).Select(name => new SettingChoice(name, words.Find($"{row.Id}.{name}") ?? RowValues.FromId(name)))],
            AfterRestart = row.Yes("afterRestart"), Formerly = row.Text("formerly") ?? "", PluginId = row.PluginId,
        };
    }
}
