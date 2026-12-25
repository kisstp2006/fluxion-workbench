// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Plugins.Kernel;
using Fluxion.Workbench.Settings;

namespace Fluxion.Workbench.Look;

/// <summary>The theme in use, made from the plugins' theme files and what the settings say, and made again when either is
/// another. A theme that cannot be read is told of, and what it stands on does for it.</summary>
public sealed class Looks
{
    /// <summary>The ids of the settings it goes by.</summary>
    public const string ThemeSetting = "fluxion.look.theme", AccentSetting = "fluxion.look.accent", TintSetting = "fluxion.look.tint", CornerSetting = "fluxion.look.corner",
        RoomSetting = "fluxion.look.room", ScaleSetting = "fluxion.look.scale", EdgesSetting = "fluxion.look.edges", ContrastSetting = "fluxion.look.contrast";
    /// <summary>What stands before the name of a theme that the person made, in place of a plugin's id.</summary>
    public const string OwnStart = "own/";
    private const string OwnFolder = "themes", FileEnd = ".json";
    private const string StandardTheme = "fluxion.dark", SettingStart = "fluxion.look.", HighContrast = "high";
    private const double Percent = 100;

    private readonly IEditorContext _editor;
    private readonly RowFiles _files;
    private readonly SettingStore _settings;
    private readonly Dictionary<string, ThemeFile?> _read = [];
    private readonly List<string> _problems = [];

    public Looks(IEditorContext editor, RowFiles files, SettingStore settings)
    {
        (_editor, _files, _settings) = (editor, files, settings);
        Theme = Made();
        settings.Changed += setting =>
        {
            if (setting.Id.StartsWith(SettingStart, StringComparison.Ordinal)) MakeAgain();
        };
    }

    public Theme Theme { get; private set; }

    /// <summary>The themes there are to choose from.</summary>
    public IEnumerable<PluginRow> All => _editor.Rows<ThemeAttribute>();

    /// <summary>The ids of the themes the person made, which lie beside their settings, each a file that can be shared.</summary>
    public IReadOnlyList<string> Own => Folder is { } folder && Directory.Exists(folder)
        ? [.. Directory.EnumerateFiles(folder, "*" + FileEnd).Select(file => OwnStart + Path.GetFileNameWithoutExtension(file)).Order(StringComparer.CurrentCultureIgnoreCase)] : [];

    private string? Folder => _settings.User is { } settings ? Path.Combine(Path.GetDirectoryName(Path.GetFullPath(settings.Path))!, OwnFolder) : null;

    /// <summary>What was chosen now as a theme file: only what differs from the theme it stands on.</summary>
    public ThemeFile AsFile()
    {
        var (id, choices) = (_settings.ValueOf(ThemeSetting, StandardTheme), Choices());
        // One of the person's own stands on what that stood on, so that it does not need the other.
        var file = id.StartsWith(OwnStart, StringComparison.Ordinal) && Read(id) is { } own ? own : new() { Base = id };
        return file with
        {
            Accent = choices.Accent ?? file.Accent, Tint = choices.Tint ?? file.Tint,
            Sizes = Sizes(),
        };

        IReadOnlyDictionary<string, double> Sizes()
        {
            var sizes = new Dictionary<string, double>(file.Sizes);
            if (choices.Corner is { } corner) sizes[Size.Corner] = corner;
            if (choices.Edges is { } edges) sizes[Size.FieldEdge] = edges ? 1 : 0;
            return sizes;
        }
    }

    /// <summary>Keeps what was chosen now as a theme of the person's own, and takes that one.</summary>
    /// <exception cref="IOException">It cannot be written.</exception>
    public void SaveAsOwn(string name)
    {
        if (Folder is not { } folder) return;
        WholeFile.Write(Path.Combine(folder, name + FileEnd), AsFile().ToJson());
        _read.Remove(OwnStart + name);
        foreach (var id in (string[])[AccentSetting, TintSetting, CornerSetting, EdgesSetting])
            if (_settings.Find(id) is { } setting) _settings.PutBack(setting);
        if (_settings.Of<string>(ThemeSetting) is var theme && theme.Value == OwnStart + name) Refresh();
        else theme.Set(OwnStart + name);
    }

    /// <summary>What is wrong with theme files, for the list of problems.</summary>
    public IReadOnlyList<string> Problems => _problems;

    /// <summary>The theme is another one.</summary>
    public event Action? Changed;

    /// <summary>Reads the files again, after a plugin came or went, or a theme was edited.</summary>
    public void Refresh()
    {
        _read.Clear();
        _problems.Clear();
        MakeAgain();
    }

    /// <summary>A theme as the present choices make it, for a small picture of it.</summary>
    public Theme Preview(string id, ThemeChoices? choices = null) => Theme.Of(id, Read, choices ?? Choices());

    /// <summary>The theme in use without a colour or a tint that the person chose.</summary>
    public Theme AsItComes => Preview(_settings.ValueOf(ThemeSetting, StandardTheme), Choices() with { Accent = null, Tint = null });

    /// <summary>What a setting that nobody touched is, where the theme in use says it and not the setting.</summary>
    internal double? OfTheme(string setting) => setting == TintSetting && !IsChosen(setting) ? Math.Round(AsItComes.Tint) : null;

    private void MakeAgain()
    {
        Theme = Made();
        Changed?.Invoke();
    }

    private Theme Made() => Theme.Of(_settings.ValueOf(ThemeSetting, StandardTheme), Read, Choices());

    /// <summary>What somebody chose. What nobody touched is left to the theme.</summary>
    private ThemeChoices Choices() => new()
    {
        Accent = Color.TryParse(_settings.ValueOf(AccentSetting, ""), out var accent) ? accent : null,
        Tint = Chosen(TintSetting), Corner = Chosen(CornerSetting), Room = _settings.ValueOf(RoomSetting, "normal"), Scale = _settings.ValueOf(ScaleSetting, (int)Percent) / Percent,
        Edges = IsChosen(EdgesSetting) ? _settings.ValueOf(EdgesSetting, false) : null, HighContrast = _settings.ValueOf(ContrastSetting, "") == HighContrast,
    };

    private double? Chosen(string id) => IsChosen(id) ? _settings.ValueOf(id, 0) : null;
    private bool IsChosen(string id) => _settings.Find(id) is { } setting && _settings.PlaceOf(setting) != SettingPlace.Standard;

    private ThemeFile? Read(string id)
    {
        if (_read.TryGetValue(id, out var known)) return known;
        ThemeFile? file = null;
        var path = !id.StartsWith(OwnStart, StringComparison.Ordinal) ? _editor.FindRow(id) is { } row ? _files.PathOf(row) : null
            : Folder is { } folder ? Path.Combine(folder, id[OwnStart.Length..] + FileEnd) : null;
        try
        {
            if (path is null) _problems.Add($"there is no theme {id}");
            else file = ThemeFile.Parse(File.ReadAllText(path));
        }
        catch (Exception error) when (error is FormatException or IOException or UnauthorizedAccessException)
        {
            _problems.Add($"{path}: {error.Message}");
        }
        return _read[id] = file;
    }
}
