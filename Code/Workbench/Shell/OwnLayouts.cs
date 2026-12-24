// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Workbench.Commands;
using Fluxion.Workbench.Docking;
using Fluxion.Workbench.Settings;

namespace Fluxion.Workbench;

/// <summary>The layouts a person made, each a file in the folder <c>layouts</c> beside the settings, which has the layout's name.
/// Each is a command, so it stands in the menu of the window and is found by its name.</summary>
public sealed class OwnLayouts
{
    /// <summary>What stands before the name of one's own layout in <see cref="DockLayout.From"/>.</summary>
    private const string IdStart = "own.", MenuGroup = "layouts-own", Ending = ".json";

    private readonly Shell _shell;
    /// <summary>Null where nothing is kept.</summary>
    private readonly string? _folder;

    internal OwnLayouts(Shell shell, string? folder)
    {
        (_shell, _folder) = (shell, folder);
        Read();
    }

    public IReadOnlyList<string> Names { get; private set; } = [];

    /// <summary>The name of the own layout the window has now; null while it has another one.</summary>
    public string? Current => _shell.Layout.From is { } id && id.StartsWith(IdStart, StringComparison.Ordinal) && Exists(id[IdStart.Length..]) ? id[IdStart.Length..] : null;

    public bool Exists(string name) => Names.Contains(name, StringComparer.OrdinalIgnoreCase);

    /// <summary>Whether a layout may be called so, which is whether a file may.</summary>
    public static bool IsName(string name) => name.Trim().Length > 0 && name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 && !name.Trim().EndsWith('.');

    /// <summary>Takes one. One whose file cannot be read throws, which the person is told.</summary>
    public void Use(string name)
    {
        var layout = DockLayout.FromJson(File.ReadAllText(FileOf(name)));
        layout.From = IdStart + name;
        _shell.Arrange(layout);
    }

    /// <summary>Keeps the panels as they are now under a name.</summary>
    public void Save(string name)
    {
        WholeFile.Write(FileOf(name), _shell.ArrangementText());
        _shell.TakesFrom(IdStart + name);
        Changed();
    }

    public void Rename(string name, string to)
    {
        var isCurrent = Current == name;
        File.Move(FileOf(name), FileOf(to));
        if (isCurrent) _shell.TakesFrom(IdStart + to);
        Changed();
    }

    /// <summary>Takes one away. The panels stay where they are.</summary>
    public void Delete(string name)
    {
        File.Delete(FileOf(name));
        Changed();
    }

    internal IEnumerable<Command> Commands() => Names.Select((name, order) => new Command(Shell.LayoutCommand + IdStart + name, name, () => Use(name))
    {
        Icon = "GridSmall", Order = order, Menus = [Shell.WindowMenu], Group = MenuGroup, Tip = _shell.Words["fluxion.shell.a-layout"], Asked = () => CommandState.CanRun | (Current == name ? CommandState.Ticked : 0),
    });

    private void Changed()
    {
        Read();
        _shell.Commands.Refresh();
    }

    private void Read() => Names = Directory.Exists(_folder) ? [.. Directory.GetFiles(_folder, "*" + Ending).Select(file => Path.GetFileNameWithoutExtension(file)).Order(StringComparer.CurrentCultureIgnoreCase)] : [];

    private string FileOf(string name) => Path.Combine(_folder ?? throw new IOException("there is no folder for what is the person's own"), name + Ending);
}
