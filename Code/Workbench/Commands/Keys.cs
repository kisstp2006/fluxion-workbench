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
    private bool _isUsersBroken;

    /// <param name="usersFile">The file of the user's own keys, which need not be there; null for none.</param>
    public Keys(IEditorContext editor, RowFiles files, CommandTable commands, SettingStore settings, string? usersFile = null)
    {
        (_editor, _files, _commands, _settings, _usersFile) = (editor, files, commands, settings, usersFile);
        Users = new(null, []);
        // The files are read once somebody asks for a key: many commands may still be added one after the other.
        commands.Changed += () =>
        {
            _isOld = true;
            Changed.Tell();
        };
        settings.Changed += setting =>
        {
            if (setting.Id == SetSetting) Refresh();
        };
    }

    /// <summary>The commands are others than those that the keys were looked up for.</summary>
    private bool _isOld = true;

    private void Fresh()
    {
        if (!_isOld) return;
        _problems.Clear();
        ReadUsers();
        MakeMap();
    }

    public KeyMap Map
    {
        get
        {
            Fresh();
            return field;
        }
        private set;
    } = new([]);
    /// <summary>What an act of the mouse is called where keys are shown.</summary>
    internal Func<PointerAct, string>? PointerNames { get; set; }
    /// <summary>What the user changed.</summary>
    public KeySet Users
    {
        get
        {
            Fresh();
            return field;
        }
        private set;
    }
    /// <summary>The sets there are to choose from.</summary>
    public IEnumerable<PluginRow> All => _editor.Rows<KeySetAttribute>();
    public IReadOnlyList<string> Problems
    {
        get
        {
            Fresh();
            return _problems;
        }
    }
    public event Action? Changed;

    /// <summary>Gives a command other keys, for the user alone.</summary>
    public void Give(string command, string place, params IReadOnlyList<Chord> chords) => ChangeUsers(users => users.With(command, place, chords));

    /// <summary>Gives a command the keys of the chosen set again.</summary>
    public void PutBack(string command) => ChangeUsers(users => users.Without(command));

    /// <summary>Reads the files again.</summary>
    public void Refresh()
    {
        _isOld = true;
        Fresh();
        Changed.Tell();
    }

    private void MakeMap()
    {
        _isOld = false;
        var chain = _settings.Find(SetSetting) is Setting<string> chosen ? KeyMap.Chain(chosen.Value, id => _editor.FindRow(id) is { } row && _files.PathOf(row) is { } file ? Read(file) : null) : [];
        Map = new(_commands.All, [.. chain, Users]) { NameOf = act => PointerNames?.Invoke(act) ?? act.ToString() };
    }

    /// <summary>The last good keys count on where the file is broken.</summary>
    private void ReadUsers()
    {
        if (_usersFile is null || !File.Exists(_usersFile)) return;
        var users = Read(_usersFile);
        _isUsersBroken = users is null;
        if (users is not null) Users = users;
    }

    private void ChangeUsers(Func<KeySet, KeySet> change)
    {
        // What was written into the file meanwhile is kept, and one that cannot be understood is put aside.
        ReadUsers();
        Users = change(Users);
        var fault = "";
        try
        {
            if (_usersFile is not null && _isUsersBroken) WholeFile.PutAside(_usersFile);
            if (_usersFile is not null) WholeFile.Write(_usersFile, Users.ToJson());
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { fault = $"{_usersFile}: {error.Message}"; }
        var users = Users;
        Refresh();
        if (fault.Length == 0) return;
        // They count until the file is read again, though they could not be written.
        Users = users;
        _problems.Add(fault);
        MakeMap();
        Changed.Tell();
    }

    private KeySet? Read(string file)
    {
        try { return KeySet.Parse(WholeFile.Read(file)).WithIdsOfNow(_commands.All); }
        catch (Exception error) when (error is FormatException or IOException or UnauthorizedAccessException)
        {
            _problems.Add($"{file}: {error.Message}");
            return null;
        }
    }
}
