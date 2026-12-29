// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Plugins.Kernel;
using Fluxion.Workbench.Timing;

namespace Fluxion.Workbench.Commands;

/// <summary>All commands there are, by their ids: those the plugins' cards tell of, whose code is loaded when one is first
/// done, and those added while running. A command that throws is told of and harms nothing else.</summary>
public sealed class CommandTable
{
    private readonly IEditorContext _editor;
    private readonly Func<Words> _words;
    private readonly Dictionary<string, Command> _added = [];
    private Dictionary<string, Command> _all = [];
    /// <summary>Those that do the same in a place of their own, by the command they are like.</summary>
    private ILookup<string, Command> _alike = Array.Empty<Command>().ToLookup(command => command.Id);
    /// <summary>What says of a menu whether it is seen, by the menu's id.</summary>
    private Dictionary<string, (PluginRow Row, Func<CommandState>? Asked)> _menus = [];

    /// <param name="words">The words now, <c>() => host.Words</c>: they are others after a change of language.</param>
    public CommandTable(IEditorContext editor, Func<Words> words)
    {
        (_editor, _words) = (editor, words);
        Refresh();
    }

    public IReadOnlyCollection<Command> All => Fresh().Values;

    /// <summary>Gives commands that follow from what there is, as one for each panel. Asked at each <see cref="Refresh"/>.</summary>
    internal Func<IEnumerable<Command>>? Following { get; set; }

    /// <summary>Counts what each command takes, where there is a window.</summary>
    internal WindowTimes? Times { get; init; }

    /// <summary>Raised when there are others, so that keys and menus are made anew.</summary>
    public event Action? Changed;

    /// <summary>A command was done, for a list of the last ones.</summary>
    public event Action<Command>? Done;

    /// <summary>A command threw, or could not say its state.</summary>
    public event Action<Command, Exception>? Failed;

    /// <summary>A command by its id, or by that of one it took the place of.</summary>
    public Command? Find(string id) => Fresh().GetValueOrDefault(id) ?? (_editor.FindRow(id) is { } row ? _all.GetValueOrDefault(row.Id) : null);

    /// <summary>The command that does what another does, in the nearest of these places that has one; else that other itself.</summary>
    /// <param name="places">The nearest first.</param>
    public Command For(Command command, IReadOnlyList<string> places)
    {
        Fresh();
        foreach (var place in places)
        {
            if (command.In == place) break;
            if (_alike[command.Id].FirstOrDefault(other => other.In == place) is { } same) return same;
        }
        return command;
    }

    /// <summary>Whether it can be done now, and is ticked. One that says nothing of it always can.</summary>
    public CommandState StateOf(Command command)
    {
        if (command.Asked is null) return CommandState.CanRun;
        try { return command.Asked(); }
        catch (Exception error)
        {
            if (_unsure.Add(command.Id)) Failed.Tell(command, error);
            return CommandState.CannotRun;
        }
    }

    /// <summary>Those whose state could not be asked. Menus ask in every frame, and the person is told once.</summary>
    private readonly HashSet<string> _unsure = [];

    /// <summary>Whether a menu is put away for now: a <see cref="CommandStateAttribute"/> can name one too.</summary>
    public bool IsMenuHidden(string menu)
    {
        Fresh();
        if (!_menus.TryGetValue(menu, out var known)) return false;
        try
        {
            if (known.Asked is null) _menus[menu] = known = (known.Row, _editor.Make<Func<CommandState>>(known.Row));
            return known.Asked?.Invoke().HasFlag(CommandState.Hidden) == true;
        }
        catch (Exception error)
        {
            _menus.Remove(menu);
            Failed.Tell(new(menu, menu, static () => { }) { PluginId = known.Row.PluginId }, error);
            return false;
        }
    }

    /// <summary>Does a command, unless there is none or it cannot be done now.</summary>
    /// <returns>Whether it was done to its end.</returns>
    public bool Run(string id)
    {
        if (Find(id) is not { } command || !StateOf(command).HasFlag(CommandState.CanRun)) return false;
        using var timed = Times is { } times ? times.Of(TimedKind.Command, command.Id) : default;
        try { command.Action(); }
        catch (Exception error)
        {
            Failed.Tell(command, error);
            return false;
        }
        Done.Tell(command);
        return true;
    }

    /// <summary>Adds a command that is only known while running. Disposing what is returned takes it away; a plugin hands that to
    /// <see cref="IEditorContext.Own(IDisposable)"/>.</summary>
    public IDisposable Add(Command command) => AddAll([command]);

    /// <summary>Adds several at once, as one for each recent file.</summary>
    public IDisposable AddAll(IReadOnlyList<Command> commands)
    {
        foreach (var command in commands) _added[command.Id] = command;
        Refresh();
        return new Undoing(() =>
        {
            foreach (var command in commands)
                if (_added.GetValueOrDefault(command.Id) == command)
                {
                    _added.Remove(command.Id);
                    _unsure.Remove(command.Id);
                }
            Refresh();
        });
    }

    /// <summary>The menus as they were made of what is there now: the title asks for them in every frame.</summary>
    internal Dictionary<string, IReadOnlyList<MenuEntry>> MenusMade { get; } = [];

    /// <summary>Has the plugins' rows read again, after one came, went or changed, or the language did: once somebody asks for a command, so that
    /// many that are added one after the other cost no more than one.</summary>
    public void Refresh()
    {
        _isOld = true;
        MenusMade.Clear();
        Changed.Tell();
    }

    private bool _isOld;

    /// <summary>The commands as they are now.</summary>
    private Dictionary<string, Command> Fresh()
    {
        if (!_isOld) return _all;
        _isOld = false;
        var words = _words();
        var (rows, states) = (new Dictionary<string, PluginRow>(), new Dictionary<string, PluginRow>());
        foreach (var row in _editor.Rows<CommandAttribute>()) rows[row.Id] = row;
        foreach (var row in _editor.Rows<CommandStateAttribute>())
            // One of the plugin's own may have several parts, as "running.remove".
            if (row.Text("command") is { } command) states.TryAdd(row.PluginId + "." + command is var own && rows.ContainsKey(own) ? own : Whole(row, command), row);
        var all = new Dictionary<string, Command>();
        foreach (var row in rows.Values) all[row.Id] = Of(row, states.GetValueOrDefault(row.Id), words);
        foreach (var command in Following?.Invoke() ?? []) all[command.Id] = command;
        foreach (var command in _added.Values) all[command.Id] = command;
        _all = all;
        _alike = all.Values.Where(command => command.SameAs is not null).ToLookup(command => command.SameAs!);
        _unsure.IntersectWith(all.Keys);
        _menus = states.Where(state => !all.ContainsKey(state.Key)).ToDictionary(state => state.Key, state => (state.Value, (Func<CommandState>?)null));
        return all;
    }

    /// <summary>An id as a row of a plugin may write it, with or without its plugin's in front.</summary>
    public static string Whole(PluginRow row, string id) => id.Contains('.') ? id : row.PluginId + "." + id;

    private static string NotMade(PluginRow row) => $"{row.PluginId} could not give it, and the list of plugins says why";

    private Command Of(PluginRow row, PluginRow? state, Words words)
    {
        Action? run = null;
        Func<CommandState>? asked = null;
        return new(row.Id, row.Title(words), () => (run ??= _editor.Make<Action>(row) ?? throw new InvalidOperationException(NotMade(row)))())
        {
            Tip = row.Tip(words), Icon = row.Icon, Order = row.Order, PluginId = row.PluginId, Unlisted = row.Yes("unlisted"), Formerly = row.Text("formerly"), IsKept = row.Yes("isKept"),
            Keys = [.. RowValues.Several(row.Text("keys")).Select(text => Chord.TryParse(text, out var chord) ? chord : (Chord?)null).OfType<Chord>()],
            In = row.Text("in") ?? KeyMap.Everywhere, SameAs = row.Text("sameAs"), Menus = [.. RowValues.Several(row.Text("menu")).Select(menu => Whole(row, menu))], Group = row.Text("group") ?? "",
            Asked = state is null ? null : () => (asked ??= _editor.Make<Func<CommandState>>(state))?.Invoke() ?? CommandState.CannotRun,
        };
    }
}

/// <summary>Does something once, when it is disposed.</summary>
public sealed class Undoing(Action undo) : IDisposable
{
    private Action? _undo = undo;

    public void Dispose() => Interlocked.Exchange(ref _undo, null)?.Invoke();
}
