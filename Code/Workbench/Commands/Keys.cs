// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Plugins.Kernel;
using Fluxion.Workbench.Settings;

namespace Fluxion.Workbench.Commands;

/// <summary>The keys in use: what the commands say, over it the chosen set, and over that the user's own file.</summary>
public sealed class Keys
{
    public const string SetSetting = "fluxion.keys.set";

    private readonly IEditorContext _editor;
    private readonly RowFiles _files;
    private readonly CommandTable _commands;
    private readonly SettingStore _settings;
    private readonly string? _usersFile;
    private readonly List<string> _problems = [];

    /// <param name="usersFile">The file of the user's own keys, which need not be there; null for none.</param>
    public Keys(IEditorContext editor, RowFiles files, CommandTable commands, SettingStore settings, string? usersFile = null)
    {
        (_editor, _files, _commands, _settings, _usersFile) = (editor, files, commands, settings, usersFile);
        Users = new(null, []);
        Map = new([]);
        Refresh();
        commands.Changed += Refresh;
        settings.Changed += setting =>
        {
            if (setting.Id == SetSetting) Refresh();
        };
    }

    public KeyMap Map { get; private set; }
    /// <summary>What the user changed.</summary>
    public KeySet Users { get; private set; }
    /// <summary>The sets there are to choose from.</summary>
    public IEnumerable<PluginRow> All => _editor.Rows<KeySetAttribute>();
    public IReadOnlyList<string> Problems => _problems;
    public event Action? Changed;

    /// <summary>Gives a command other keys, for the user alone.</summary>
    public void Give(string command, string place, params IReadOnlyList<Chord> chords) => WriteUsers(Users.With(command, place, chords));

    /// <summary>Gives a command the keys of the chosen set again.</summary>
    public void PutBack(string command) => WriteUsers(Users.Without(command));

    /// <summary>Reads the files again.</summary>
    public void Refresh()
    {
        _problems.Clear();
        if (_usersFile is not null && File.Exists(_usersFile) && Read(_usersFile) is { } users) Users = users;
        var chain = _settings.Find(SetSetting) is Setting<string> chosen ? KeyMap.Chain(chosen.Value, id => _editor.FindRow(id) is { } row && _files.PathOf(row) is { } file ? Read(file) : null) : [];
        Map = new(_commands.All, [.. chain, Users]);
        Changed?.Invoke();
    }

    private void WriteUsers(KeySet users)
    {
        Users = users;
        if (_usersFile is not null)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(_usersFile))!);
            File.WriteAllText(_usersFile, users.ToJson());
        }
        Refresh();
    }

    private KeySet? Read(string file)
    {
        try { return KeySet.Parse(File.ReadAllText(file)); }
        catch (Exception error) when (error is FormatException or IOException or UnauthorizedAccessException)
        {
            _problems.Add($"{file}: {error.Message}");
            return null;
        }
    }
}
