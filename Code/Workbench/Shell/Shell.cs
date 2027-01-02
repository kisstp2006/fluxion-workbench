// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics;
using System.Numerics;
using Fluxion.Core.Graphics;
using Fluxion.Platform;
using Fluxion.Plugins.Kernel;
using Fluxion.Workbench.Commands;
using Fluxion.Workbench.Docking;
using Fluxion.Workbench.Interface;
using Fluxion.Workbench.Look;
using Fluxion.Workbench.Settings;
using Fluxion.Workbench.Timing;
using RhiBackend = Fluxion.Rhi.Backend;

namespace Fluxion.Workbench;

/// <summary>The window: its title with the menus, the tabs in their stacks, the line at its foot, and what opens over them.
/// All in it comes from plugins. Everything here is done on the window's thread; other threads hand it work with
/// <see cref="Post"/>. While nothing happens it sleeps and draws nothing.</summary>
public sealed partial class Shell : IDisposable
{
    public const string LanguageSetting = "fluxion.look.language";
    /// <summary>The ids of the plugins a person switched off, with a space between each.</summary>
    public const string PluginsOffSetting = "fluxion.shell.plugins-off";
    /// <summary>The colours that have a name, by their codes.</summary>
    private static readonly (string Code, string Name)[] PlainColors =
    [
        ("#ffffff", "white"), ("#000000", "black"), ("#808080", "grey"), ("#ff0000", "red"), ("#00ff00", "green"), ("#0000ff", "blue"), ("#ffff00", "yellow"), ("#00ffff", "cyan"), ("#ff00ff", "magenta"),
    ];

    private const string BasicsFolder = "Basics", SettingsFile = "settings.json", KeysFile = "keys.json", LayoutFile = "layout.json", LayoutsFolder = "layouts", GroundFile = "ground.txt";
    private const uint LeastWidth = 900, LeastHeight = 560;
    /// <summary>No step of a moving thing is longer, though the window slept before it.</summary>
    private const double LongestStep = 0.05;
    private const int Second = 1000;

    private readonly ShellOptions _options;
    /// <summary>Who takes the time of the window's thread.</summary>
    public WindowTimes Times { get; } = new();
    private readonly Context? _platform;
    private readonly Window? _window;
    private readonly WindowFrame? _frame;
    private readonly WindowThread _thread;
    private readonly SynchronizationContext? _threadBefore = SynchronizationContext.Current;
    private readonly InterfaceFonts _fonts = new();
    private readonly InterfaceSurface _surface;
    private readonly PanelUi _ui;
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly string? _layoutFile;
    private readonly RowFiles _files;
    private readonly Setting<string> _pluginsOff = new(PluginsOffSetting, "");
    private double _lastFrame;
    private uint _width, _height;
    private float _screenScale = 1;
    private volatile bool _needsFrame = true;
    private bool _isLaying, _layoutChanged, _isClosing, _disposed;

    private static GraphicsDevice FirstThatOpens(IReadOnlyList<RhiBackend> backends, Func<RhiBackend, GraphicsDevice> open)
    {
        for (var index = 0; ; index++)
        {
            try
            {
                return open(backends[index]);
            }
            catch (Exception failure) when (index + 1 < backends.Count)
            {
                Fluxion.Core.Diagnostics.Log.Warning($"The window cannot be drawn with {backends[index]}: {failure.Message}");
            }
        }
    }

    public Shell(ShellOptions options)
    {
        using var opening = Times.Of(TimedKind.Window, WindowTimes.Opening);
        _options = options;
        // It takes its time while the window is made and the plugins are found.
        var firstDevice = options.Software ? null : Task.Run(() => GraphicsDevice.OpenDevice(options.Backends[0]));
        if (options.Offscreen)
        {
            _screenScale = options.Scale > 0 ? options.Scale : 1;
            (_width, _height) = ((uint)(options.Width * _screenScale), (uint)(options.Height * _screenScale));
            _thread = new(() => { });
        }
        else
        {
            _platform = Context.Create();
            _thread = new(_platform.Post);
            var window = _platform.CreateWindow(new WindowOptions { Title = options.Title, Width = (uint)options.Width, Height = (uint)options.Height, Visible = false });
            _window = window;
            _frame = new((nint)window.NativeHandle) { IsTitle = IsTitleAt, Resized = ResizedInLoop, PointerLeft = PointerLeft };
            SizeWindow(options.Width, options.Height);
            _frame.Ground = LastGround();
            if (_frame.Ground is not null) ShowWindow();
            (_width, _height) = window.FramebufferSize;
        }
        // Plugins are started with work handed to this thread, whichever theirs is.
        SynchronizationContext.SetSynchronizationContext(_thread);
        Running = new(Post, Redraw, () => Now);

        var basics = Path.Combine(AppContext.BaseDirectory, BasicsFolder);
        // The words are read at the start, before there are settings: their file is asked for the language alone.
        var known = InUserFolder(SettingsFile) is { } file ? new SettingFile(file).Values : null;
        var language = known?.GetValueOrDefault(LanguageSetting)?.ToString();
        var choices = options.Plugins.Choices;
        choices = choices with { Off = new HashSet<string>([.. choices.Off, .. IdsIn(known?.GetValueOrDefault(PluginsOffSetting)?.ToString())]) };
        using (Times.Of(TimedKind.Window, WindowTimes.Rows))
            Plugins = PluginHost.Start(options.Plugins with
            {
                Language = language ?? options.Plugins.Language, Choices = choices, Folders = [new(basics, FromSource: false, Ours: true), .. options.Plugins.Folders],
                Timed = id => new WindowTimes.ForPlugin(Times, id),
            });
        using (Times.Of(TimedKind.Window, WindowTimes.Device))
            Graphics = FirstThatOpens(options.Backends, backend =>
            {
                if (options.Software) return GraphicsDevice.Offscreen(_width, _height);
                var device = backend == options.Backends[0] ? firstDevice!.GetAwaiter().GetResult() : GraphicsDevice.OpenDevice(backend);
                return GraphicsDevice.ForWindow(device, (nint)(_window?.NativeHandle ?? 0), _width, _height, capture: _window is null);
            });
        using (Times.Of(TimedKind.Window, WindowTimes.InterfaceDrawing)) _surface = new(Graphics, _fonts, Drag, Times, options.TellsSharedIds, FailedToDraw);
        _ui = _surface.Panel;
        (_ui.SquareName, _ui.WheelName, _ui.DecimalSign) = (Words["fluxion.shell.square"], Words["fluxion.shell.wheel"], Words["fluxion.shell.decimal"]);
        _ui.ColorNames = PlainColors.ToDictionary(color => color.Code, color => Words["fluxion.shell.color." + color.Name]);
        (_ui.OnWord, _ui.OffWord) = (Words["fluxion.shell.on"], Words["fluxion.shell.off"]);
        var files = _files = new RowFiles(Plugins);
        Settings = new(InUserFolder(SettingsFile));
        Settings.Add(_pluginsOff);
        Settings.Refresh(Plugins.Context, files, Words);
        Looks = new(Plugins.Context, files, Settings);
        Commands = new(Plugins.Context, () => Words) { Times = Times };
        OwnLayouts = new(this, InUserFolder(LayoutsFolder));
        Commands.Refresh();
        AddCommands();
        Keys = new(Plugins.Context, files, Commands, Settings, InUserFolder(KeysFile)) { PointerNames = act => Words["fluxion.pointer." + act] };
        _layoutFile = InUserFolder(LayoutFile);
        Layout = FirstLayout(files);
        UseTheme();

        Looks.Changed += UseTheme;
        Settings.Changed += _ => Redraw();
        Settings.FileTouched += Redraw;
        Layout.Changed += NoteLayout;
        Commands.Failed += Failed;
        Commands.Done += _ => Redraw();
        Commands.Changed += Redraw;
        // It is raised where it happened, on any thread.
        Plugins.Failed += problem =>
        {
            if (!_isTold) Post(() =>
            {
                if (!_disposed) TellFault(problem.PluginId, problem.Fault.Message);
            });
        };
        Plugins.Changed += () =>
        {
            _cards = null;
            // The last change is that all of them go.
            if (_disposed) return;
            // What is open may hold on to the code of the plugin that goes.
            CloseQuickList();
            _ui.CloseMenu();
            Drag.Cancel();
            Settings.Refresh(Plugins.Context, files, Words);
            Looks.Refresh();
            Commands.Refresh();
            DropPanels(of: null);
            Redraw();
        };
        Plugins.Together(() =>
        {
            foreach (var (id, service) in (ReadOnlySpan<(string, object)>)[("shell", this), ("settings", Settings), ("commands", Commands), ("keys", Keys), ("looks", Looks), ("running-work", Running)])
                Plugins.Context.Add("service", id, service);
        });
    }

    /// <summary>The colour of the window as it was last, for before there is a theme: null at the very first start.</summary>
    private uint? LastGround() => InUserFolder(GroundFile) is { } file && File.Exists(file) && uint.TryParse(File.ReadAllText(file), out var ground) ? ground : null;

    /// <summary>Keeps the colour of the window for the next start.</summary>
    private void KeepGround(Color ground)
    {
        const int Most = 255, GreenPlace = 8, BluePlace = 16;
        var kept = (uint)(ground.R * Most + 0.5f) | (uint)(ground.G * Most + 0.5f) << GreenPlace | (uint)(ground.B * Most + 0.5f) << BluePlace;
        if (_window is null || InUserFolder(GroundFile) is not { } file || LastGround() == kept) return;
        try { WholeFile.Write(file, kept.ToString(System.Globalization.CultureInfo.InvariantCulture)); }
        // The window is then seen a little later at the next start.
        catch (Exception error) when (IsOfFile(error)) { }
    }

    private void ShowWindow()
    {
        if (_window is not { } window || _isShown) return;
        _isShown = true;
        window.Show();
        if (_options.Maximized) window.Maximize();
        _frame!.ShowGround();
        Times.SeeWindow();
    }

    private bool _isShown;

    /// <summary>What the pictures are drawn with, for views that draw into textures of their own.</summary>
    public GraphicsDevice Graphics { get; }
    public PluginHost Plugins { get; }
    public IEditorContext Editor => Plugins.Context;
    public Words Words => Plugins.Words;
    public CommandTable Commands { get; }
    public Keys Keys { get; }
    public SettingStore Settings { get; }
    public Looks Looks { get; }
    /// <summary>Draws the fields of settings, for a panel that lets a person choose one where it is needed.</summary>
    public Pages.SettingFields SettingFields => field ??= new(this);
    public DockLayout Layout { get; private set; }
    /// <summary>The layouts the person keeps under names of their own.</summary>
    public OwnLayouts OwnLayouts { get; }
    public DragDrop Drag { get; } = new();
    /// <summary>What goes on beside the window.</summary>
    public RunningWork Running { get; }
    public PictureStore Pictures => _surface.Panel.Pictures;
    /// <summary>The faces words are written in, for one who draws words of its own.</summary>
    public InterfaceFonts Fonts => _fonts;
    /// <summary>What the title says beside the program's name, as the project's.</summary>
    public string? Subtitle { get; set; }
    /// <summary>What stands below the title for as long as it is so; null for nothing.</summary>
    public Banner? Banner { get; set; }
    /// <summary>Asked before the window closes, one after the other; false keeps it open, as while a question about unsaved work is.</summary>
    public event Func<bool>? Closing;
    /// <summary>How many frames were drawn, to see that it sleeps.</summary>
    public long FramesDrawn { get; private set; }
    /// <summary>The seconds that the last frame took with all that was done for it, without waiting for the screen: <see cref="Times"/> says who took them.</summary>
    public double LastFrameSeconds => Times.Last()?.Seconds ?? 0;

    /// <summary>A number as the language writes it, <c>0,25</c>: for what is drawn outside of a panel.</summary>
    /// <param name="places">How many places behind the sign; as many as it has where it is left out.</param>
    public string Written(double value, int? places = null) => _ui.Written(value, places);
    /// <summary>What the language writes between a number and its parts.</summary>
    public string DecimalSign => _ui.DecimalSign;
    /// <summary>How many there are, with room between the thousands.</summary>
    public string Counted(long count) => _ui.Counted(count);
    /// <summary>How much room a file takes, <c>184 KB</c>.</summary>
    public string SizeOf(long bytes)
    {
        const double Kilo = 1024;
        return bytes < Kilo ? $"{bytes} B" : bytes < Kilo * Kilo ? $"{InTenths(bytes / Kilo)} KB" : $"{InTenths(bytes / Kilo / Kilo)} MB";

        string InTenths(double size) => Written(Math.Round(size, 1));
    }
    public float Scale => _options.Scale > 0 ? _options.Scale * (float)Looks.Theme.Choices.Scale : _screenScale * (float)Looks.Theme.Choices.Scale;

    /// <summary>Whether it is a window on the screen. One that only pictures are saved of has nobody before it, and nothing is to be heard from it.</summary>
    public bool HasWindow => _window is not null;

    /// <summary>Whether another frame would show the same: nothing happened since the last one and nothing moves. A program that
    /// has no window asks it before it saves a picture.</summary>
    public bool IsStill => !_needsFrame && !_thread.HasWork && WakeAt > Now;

    /// <summary>Whether anything of the window can be seen: who asks for something only to show it asks for nothing while not.</summary>
    public bool IsInSight => _window is not { IsIconified: true };

    internal PanelUi Ui => _ui;
    /// <summary>Whether something is still to be drawn.</summary>
    internal bool WantsFrame => _needsFrame || !double.IsPositiveInfinity(WakeAt);

    /// <summary>Another panel was gone to, or the one at front closed (<see cref="PanelAtFront"/>).</summary>
    public event Action? FrontChanged;
    private Panel? _toldFront;

    /// <summary>The seconds since it was opened, which all that goes on by itself goes by.</summary>
    public double Now => _options.Clock ?? _clock.Elapsed.TotalSeconds;

    /// <summary>Has the window drawn again, from any thread. Several calls before the next frame make one frame.</summary>
    public void Redraw()
    {
        if (_needsFrame) return;
        Watched?.Invoke(new StackTrace(skipFrames: 1).ToString());
        _needsFrame = true;
        _platform?.Post();
    }

    /// <summary>Asked before a person switches a plugin, by its id: what would end with it, in words for the question whether to do it all the same; null where
    /// nothing does.</summary>
    public List<Func<string, string?>> EndsWithPlugin { get; } = [];

    /// <summary>Switches a plugin on or off, now and whenever the program is started from then on. Where something would end with it the person is
    /// asked first.</summary>
    public void SwitchPlugin(string id, bool on)
    {
        string[] ends = [.. EndsWithPlugin.Select(asked => asked(id)).OfType<string>()];
        if (ends.Length == 0) SwitchNow(id, on);
        else _ = AskThenSwitch(id, on, string.Join('\n', ends));
    }

    private async Task AskThenSwitch(string id, bool on, string ends)
    {
        var question = new Question(Words.Say(on ? "fluxion.shell.switch-on.ask" : "fluxion.shell.switch-off.ask", ("plugin", TitleOfPlugin(id))), ends,
            Words[on ? "fluxion.shell.switch-on" : "fluxion.shell.switch-off"], Words["fluxion.shell.leave-so"]);
        if (await Ask(question) == 0) SwitchNow(id, on);
    }

    private void SwitchNow(string id, bool on)
    {
        var off = IdsIn(_pluginsOff.Value).Where(other => other != id);
        _pluginsOff.Set(string.Join(' ', on ? off : off.Append(id)));
        // One whose card could not be read may have a good one by now.
        if (on && CardOf(id) is null && Plugins.Order.States.ContainsKey(id)) Plugins.Reload(id);
        else if (on) Plugins.SwitchOn(id);
        else Plugins.SwitchOff(id);
    }

    private static string[] IdsIn(string? text) => (text ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);

    /// <summary>Told who asks for a frame, by the names of the methods, to find what keeps the window awake.</summary>
    public Action<string>? Watched { get; set; }

    /// <summary>Has something done on the window's thread, before its next frame.</summary>
    public void Post(Action act) => _thread.Post(static act => ((Action)act!)(), act);

    /// <summary>Shows the window and lives until it is closed.</summary>
    public void Run()
    {
        if (_window is not { } window) throw new InvalidOperationException("a shell without a window has nothing to run; ask it for a frame");
        Frame();
        ShowWindow();
        _frame!.Ground = null;
        Times.SeePicture();
        while (!_isClosing) Step();
        SaveLayout();
    }

    /// <summary>It was closed, and ends as soon as what it does now is done.</summary>
    public bool IsClosing => _isClosing;

    /// <summary>Closes the window, unless <see cref="Closing"/> keeps it open.</summary>
    public void Close()
    {
        EndTyping();
        if (Closing?.GetInvocationList().Cast<Func<bool>>().Any(mayClose => Asked(() => !mayClose())) == true) return;
        _isClosing = true;
        _platform?.Post();
    }

    /// <summary>Why the window closed by itself: its graphics card stopped, as with its memory full or its driver made anew, and nothing can be drawn with it any
    /// more. Nobody was asked about what is not saved, so whoever runs the window begins another one that goes on with it. Null where a person closed it.</summary>
    public Exception? CardStopped { get; private set; }

    private void CardStops(Exception why)
    {
        if (CardStopped is not null) return;
        Fluxion.Core.Diagnostics.Log.Error($"The graphics card stopped: {why.Message}");
        (CardStopped, _isClosing) = (why, true);
    }

    /// <summary>Waits until something happens and answers it.</summary>
    internal void Step()
    {
        var wait = WaitTime();
        var mayRest = (wait < 0 || wait > UnusedMemory.RestsAfter) && _unused.IsWorthIt;
        var restsAt = Now + UnusedMemory.RestsAfter / Second;
        _platform!.PumpWait(mayRest ? UnusedMemory.RestsAfter : wait);
        while (_platform.Poll(out var happened))
        {
            mayRest = false;
            try { Answer(happened); }
            catch (Exception fault) { Failed(fault); }
        }
        if (mayRest && Now >= restsAt && !_thread.HasWork && !_needsFrame) _unused.GiveBack();
        DoPosted();
        if (Settings.ReadChanges()) _needsFrame = true;
        if (Now >= _ui.WakeAt) _needsFrame = true;
        if ((_needsFrame || Now >= PicturesAt) && _window is { IsIconified: false }) DrawWhileItCan(DrawWanted);
        else Times.EndFrame(isDrawn: false);
    }

    /// <summary>The panels with a picture that goes on by itself, and when.</summary>
    private readonly Dictionary<Panel, double> _pictures = [];
    private double PicturesAt
    {
        get
        {
            var first = _drawsOwn.Count > 0 ? 0 : double.PositiveInfinity;
            foreach (var at in _pictures.Values) first = Math.Min(first, at);
            foreach (var at in _drawingsAt.Values) first = Math.Min(first, at);
            return first;
        }
    }
    /// <summary>When something is to be drawn though nothing happens.</summary>
    private double WakeAt => Math.Min(_ui.WakeAt, PicturesAt);

    internal void WakePicture(Panel panel, double seconds) => _pictures[panel] = Math.Min(_pictures.GetValueOrDefault(panel, double.PositiveInfinity), Now + seconds);

    /// <summary>The panels whose own drawings are to be drawn anew, and nothing else.</summary>
    private readonly HashSet<DockTab> _drawsOwn = [];

    internal void DrawOwnAgain(Panel panel) => _drawsOwn.Add(panel.Tab);

    /// <summary>Single own drawings that are to be drawn anew, and when.</summary>
    private readonly Dictionary<IOwnDrawing, double> _drawingsAt = [];

    /// <summary>Has one thing that a panel draws by itself (<see cref="PanelUi.Own"/>) drawn anew after so many seconds, and all else in the window left as it was, what the same panel draws beside it too:
    /// for what lies over a large drawing and changes often. It is for once, and nothing is done for one that is not in sight. To be called on the window's thread.</summary>
    public void DrawAgain(IOwnDrawing drawing, double seconds = 0)
    {
        if (_ui.OwnDrawings.Exists(each => each.Drawing == drawing)) _drawingsAt[drawing] = Math.Min(_drawingsAt.GetValueOrDefault(drawing, double.PositiveInfinity), Now + seconds);
    }

    /// <summary>Draws in the running window, which ends with its card.</summary>
    private void DrawWhileItCan(Action draw)
    {
        try { draw(); }
        catch (Exception stopped) when (StoppedCard.IsWhy(stopped)) { CardStops(stopped); }
    }

    private void DrawWanted()
    {
        if (_needsFrame || !DrawPictures()) Frame();
    }

    /// <summary>Draws the pictures that go on by themselves, and the window around them as it is.</summary>
    /// <returns>False where one of them wants more to be drawn than itself.</returns>
    private bool DrawPictures()
    {
        using (Times.Of(TimedKind.Window, WindowTimes.Window))
        {
            var now = Now;
            foreach (var (panel, at) in _pictures.ToArray())
            {
                if (at > now) continue;
                _pictures.Remove(panel);
                using var timed = Times.Of(TimedKind.Panel, panel.Tab.Panel);
                Guarded(panel, static each =>
                {
                    each.DrawPicture();
                    return true;
                });
            }
            var drawn = _drawingsAt.Where(each => each.Value <= now).Select(static each => each.Key).ToHashSet();
            // The words of all those times are let go of when the window is laid out.
            if (_needsFrame || _drawsOwn.Count + drawn.Count > 0 && _ui.HasManyWords) return false;
            foreach (var drawing in drawn) _drawingsAt.Remove(drawing);
            if (_drawsOwn.Count + drawn.Count > 0) _surface.Fill((drawing, tab) => drawn.Contains(drawing) || tab is not null && _drawsOwn.Contains(tab));
            _drawsOwn.Clear();
            if (_needsFrame) return false;
            Show();
        }
        Times.EndFrame(isDrawn: true);
        return true;
    }

    /// <summary>Draws what was laid out, and shows it.</summary>
    private void Show()
    {
        using var timed = Times.Of(TimedKind.Window, WindowTimes.Drawing);
        Graphics.DrawFrame();
        Times.Waits(Graphics.SecondsToShow);
        FramesDrawn++;
    }

    /// <summary>Does what other threads, and waits that are over, handed to the window's.</summary>
    private void DoPosted()
    {
        if (_thread.HasWork) _thread.Work(Failed, Times);
    }

    /// <summary>Does what the window does while nobody touches it, for a shell without one: the work that was handed to its
    /// thread, and a frame only where one is wanted.</summary>
    /// <returns>Whether a frame was drawn.</returns>
    public bool Turn()
    {
        DoPosted();
        if (Settings.ReadChanges()) Redraw();
        // Something said when it is to be drawn again, as a notice that goes.
        if (Now >= _ui.WakeAt) Redraw();
        if (!_needsFrame && Now < PicturesAt)
        {
            Times.EndFrame(isDrawn: false);
            return false;
        }
        DrawWanted();
        return true;
    }

    private static readonly TimeSpan ShortTurn = TimeSpan.FromMilliseconds(6), LongTurn = TimeSpan.FromMilliseconds(40);
    /// <summary>The seconds after which who moved the pointer or pressed a key is taken to wait.</summary>
    private const double Attends = 0.5;
    private double _attendedAt = double.NegativeInfinity;

    /// <summary>How long what is opened a little each frame may go on before the window has to live again: a part of a frame while the person does something,
    /// and several while they only wait for it, as the rest of each frame is spent on waiting for the screen. For what is opened while nothing else in the window
    /// moves.</summary>
    public TimeSpan TurnOfOpening => Now - _attendedAt < Attends ? ShortTurn : LongTurn;

    /// <summary>In milliseconds; -1 is for as long as nothing happens.</summary>
    private int WaitTime()
    {
        if (_thread.HasWork || _isClosing) return 0;
        if (_window is { IsIconified: true }) return -1;
        if (_needsFrame) return 0;
        return double.IsPositiveInfinity(WakeAt) ? -1 : Math.Max(0, (int)Math.Ceiling((WakeAt - Now) * Second));
    }

    private readonly UnusedMemory _unused = new();
    private bool _isLoadedAhead;

    /// <summary>A whole frame was drawn, and with it all that changed in the editor. Who follows the whole of it, as a lesson does, looks again then, and has nothing to do while
    /// nobody does anything.</summary>
    public event Action? FrameDrawn;

    /// <summary>Lays the window out and draws it.</summary>
    public void Frame()
    {
        if (_isLaying || _disposed) return;
        using (Times.Of(TimedKind.Window, WindowTimes.Window))
        {
            _needsFrame = false;
            DoPosted();
            Lay();
            TakeBackIfNeeded();
            Show();
            if (PanelAtFront is var front && front != _toldFront)
            {
                _toldFront = front;
                Safely(() => FrontChanged.Tell());
            }
            if (_ui.Raw.Animating()) _ui.Wake(0);
            if (_layoutChanged && !_ui.PointerDown)
                using (Times.Of(TimedKind.Window, WindowTimes.Keeping)) SaveLayout();
            if (_window is { } window) UseCursor(window);
        }
        Times.EndFrame(isDrawn: true);
        if (FrameDrawn is { } drawn) Safely(drawn.Tell);
        if (_isLoadedAhead) return;
        // The window is seen first, and does not wait for what is asked for later.
        _isLoadedAhead = true;
        _ = Plugins.LoadAhead();
    }

    private void Lay()
    {
        if (_isLaying) return;
        (_isLaying, _mayHaveOpened) = (true, false);
        try
        {
            var now = Now;
            _ui.Now = now;
            _surface.Lay(_width, _height, Scale, (float)Math.Min(now - _lastFrame, LongestStep), TakeInput(), Draw);
            _lastFrame = now;
        }
        finally { _isLaying = false; }
    }

    /// <summary>Writes the last frame of a shell without a window as a PNG.</summary>
    public void SavePicture(string file) => Graphics.SaveCapture(file);

    /// <summary>Makes the window another size, in units: for one without a window.</summary>
    internal void Resize(int width, int height)
    {
        (_width, _height) = ((uint)(width * _screenScale), (uint)(height * _screenScale));
        Graphics.Resize(_width, _height);
        _needsFrame = true;
    }

    private void SizeWindow(float width, float height)
    {
        if (_window is not { } window) return;
        _screenScale = window.ContentScale.X;
        var monitors = _platform!.Monitors;
        var (mostWidth, mostHeight) = (float.PositiveInfinity, float.PositiveInfinity);
        if ((uint)window.Monitor < monitors.Length) (mostWidth, mostHeight) = (monitors[window.Monitor].WorkArea.Width, monitors[window.Monitor].WorkArea.Height);
        window.SetSizeLimits((uint)Math.Min(LeastWidth * _screenScale, mostWidth), (uint)Math.Min(LeastHeight * _screenScale, mostHeight));
        if (window.IsMaximized) return;
        var (wide, high) = ((uint)Math.Min(width * _screenScale, mostWidth), (uint)Math.Min(height * _screenScale, mostHeight));
        window.SetSize(wide, high);
        // It counts with a title of the system's, whose height the window has got instead.
        if (window.FramebufferSize.Height is var got && got > high) window.SetSize(wide, high - (got - high));
    }

    private void ResizedInLoop(uint width, uint height)
    {
        if (_isLaying || width == _width && height == _height) return;
        (_width, _height) = (width, height);
        DrawWhileItCan(() =>
        {
            Graphics.Resize(width, height);
            Frame();
        });
    }

    private void UseTheme()
    {
        _ui.Shades = new Shades(Looks.Theme);
        _surface.LetterWeight = Looks.Theme.SizeOf(Look.Size.LetterWeight) is > 0 and var weight ? (float)weight : 1;
        var ground = _ui.Shades.Window;
        Graphics.ClearColor = new(ground.R, ground.G, ground.B, 1);
        KeepGround(ground);
        Redraw();
    }

    /// <summary>Does something that is not the shell's own. What it throws is told of, and the window goes on.</summary>
    private void Safely(Action act)
    {
        try { act(); }
        catch (Exception fault) { Failed(fault); }
    }

    /// <summary>The same for a question, whose answer is no where it throws.</summary>
    private bool Asked(Func<bool> ask)
    {
        var answer = false;
        Safely(() => answer = ask());
        return answer;
    }

    private string? InUserFolder(string file) => _options.UserFolder is { } folder ? Path.Combine(folder, file) : null;

    private DockLayout FirstLayout(RowFiles files)
    {
        try
        {
            if (_layoutFile is not null && WholeFile.Read(_layoutFile) is { Length: > 0 } text) return DockLayout.FromJson(text);
        }
        catch (Exception error) when (IsOfFile(error))
        {
            // The first layout does for it until the person has made another; theirs is kept beside it.
            if (error is not IOException) Safely(() => WholeFile.PutAside(_layoutFile!));
        }
        return LayoutOf(_options.Layout, files) ?? new();
    }

    private static bool IsOfFile(Exception error) => error is FormatException or IOException or UnauthorizedAccessException or System.Text.Json.JsonException;

    /// <summary>The layout a plugin's row names; null where there is none or it cannot be read, which is then told.</summary>
    private DockLayout? LayoutOf(string id, RowFiles files)
    {
        try { return Editor.FindRow(id) is { } row && files.PathOf(row) is { } file ? DockLayout.FromJson(File.ReadAllText(file)) : null; }
        catch (Exception error) when (IsOfFile(error))
        {
            Failed(error);
            return null;
        }
    }

    /// <summary>Takes the layout of a plugin's row, by its whole id.</summary>
    /// <returns>Whether there is one that can be read.</returns>
    public bool UseLayout(string id)
    {
        if (LayoutOf(id, _files) is not { } layout) return false;
        layout.From = id;
        Arrange(layout);
        // What it is for is taken up once its panels are there.
        if (Editor.FindRow(id)?.Text("then") is { } then)
            Post(() =>
            {
                if (Commands.Find(then) is { } command && Commands.StateOf(command).HasFlag(CommandState.CanRun)) Commands.Run(then);
            });
        return true;
    }

    /// <summary>Arranges the panels as a layout says. What is open and shows something of its own, as a scene, stays open and
    /// goes to where its kind is at home, and what of it was seen there is seen again.</summary>
    public void Arrange(DockLayout layout)
    {
        Fitting(layout);
        KeepStates();
        var own = Layout.Tabs.Where(ShowsItsOwn).Where(tab => !layout.Tabs.Any(other => other.Panel == tab.Panel && other.State == tab.State)).ToArray();
        foreach (var there in own.GroupBy(HomeOf))
        {
            // The middle is for what is worked on; elsewhere the layout's own panel is seen where none of these was.
            var front = there.Key == DockHome.Middle ? null : layout.Stacks.FirstOrDefault(stack => stack.Home == there.Key)?.Active;
            var isFound = false;
            foreach (var tab in there)
            {
                var moved = layout.Open(tab.Panel, there.Key, another: true);
                moved.State = tab.State;
                if (!tab.IsActive || isFound && tab.Stack.Home != there.Key) continue;
                (front, isFound) = (moved, true);
            }
            if (front is not null) layout.Activate(front);
        }
        UseLayout(layout);
    }

    /// <summary>Whether a tab is of a kind that is open once for each thing it shows, as one for each scene.</summary>
    private bool ShowsItsOwn(DockTab tab) => tab.State is not null && (Editor.FindRow(tab.Panel) is { } row ? row.Yes("several") : tab.Stack.Home == DockHome.Middle);

    private DockHome HomeOf(DockTab tab) => Editor.FindRow(tab.Panel)?.Choice("home", DockHome.Middle) ?? DockHome.Middle;

    /// <summary>The arrangement alone, to be kept under a name: without what was open in it and what was closed.</summary>
    public string ArrangementText()
    {
        var bare = DockLayout.FromJson(LayoutText());
        foreach (var tab in bare.Tabs.ToArray())
            if (ShowsItsOwn(tab)) bare.Close(tab);
            else tab.State = null;
        bare.ForgetClosed();
        bare.From = null;
        return bare.ToJson();
    }

    /// <summary>Takes another layout. Panels that are in it too show what they showed; the others are let go of.</summary>
    public void UseLayout(DockLayout layout)
    {
        EndTyping();
        KeepStates();
        foreach (var tab in layout.Tabs) tab.Panel = PanelPlace(tab.Panel);
        foreach (var tab in layout.Tabs)
            if (tab.State is null) tab.State = Layout.Of(tab.Panel).FirstOrDefault()?.State;
        DropPanels(of: null);
        Layout.Changed -= NoteLayout;
        Layout = layout;
        Layout.Changed += NoteLayout;
        NoteLayout();
    }

    /// <summary>The panels stay as they are, and count from now on as those of that arrangement.</summary>
    internal void TakesFrom(string id)
    {
        Layout.From = id;
        NoteLayout();
    }

    private void NoteLayout()
    {
        (_layoutChanged, _arrangementIsOld) = (true, true);
        Redraw();
    }

    /// <summary>The panels were moved, opened or closed, and the layout was written.</summary>
    public event Action? LayoutKept;

    private void SaveLayout()
    {
        _layoutChanged = false;
        if (_layoutFile is not { } file) return;
        KeepStates();
        Safely(() => WholeFile.Write(file, Layout.ToJson()));
        Safely(() => LayoutKept.Tell());
    }

    /// <summary>The layout as it is now, with what each panel shows, to take it again with <see cref="DockLayout.FromJson"/>.</summary>
    public string LayoutText()
    {
        KeepStates();
        return Layout.ToJson();
    }

    /// <summary>Has every panel say what it needs to be made anew as it is.</summary>
    private void KeepStates()
    {
        foreach (var open in _panels.Values) KeepState(open.Panel);
    }

    private void KeepState(Panel? panel) => Guarded(panel, each => (each.Tab.State = each.Save() ?? each.Tab.State) is not null);

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        DropPanels(of: null);
        // Who still waits for an answer gets none, so that nothing is left hanging.
        _dialog?.Answer.TrySetResult(NoAnswer);
        foreach (var waiting in _dialogs) waiting.Answer.TrySetResult(NoAnswer);
        _askedFiles.Answer?.TrySetResult([]);
        Plugins.Dispose();
        Settings.Dispose();
        _surface.Dispose();
        _fonts.Dispose();
        Graphics.Dispose();
        _frame?.Dispose();
        _platform?.Dispose();
        SynchronizationContext.SetSynchronizationContext(_threadBefore);
    }
}
