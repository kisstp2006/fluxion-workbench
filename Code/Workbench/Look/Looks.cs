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
        RoomSetting = "fluxion.look.room", ScaleSetting = "fluxion.look.scale";
    private const string StandardTheme = "fluxion.dark", SettingStart = "fluxion.look.";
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
    };

    private double? Chosen(string id) => _settings.Find(id) is Setting<int> setting && _settings.PlaceOf(setting) != SettingPlace.Standard ? setting.Value : null;

    private ThemeFile? Read(string id)
    {
        if (_read.TryGetValue(id, out var known)) return known;
        ThemeFile? file = null;
        var path = _editor.FindRow(id) is { } row ? _files.PathOf(row) : null;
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
