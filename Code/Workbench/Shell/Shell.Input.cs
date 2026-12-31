// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Plugins.Kernel;
using System.Numerics;
using System.Text;
using Fluxion.Platform;
using Fluxion.RendererCore.UI;
using Fluxion.Workbench.Commands;
using Fluxion.Workbench.Interface;
using Fluxion.Workbench.Timing;
using Event = Fluxion.Platform.Event;

namespace Fluxion.Workbench;

public sealed partial class Shell
{
    private const float WheelRows = 3;
    private static readonly Vector2 Nowhere = new(-1, -1);
    private static readonly Dictionary<Key, byte> Moves = new()
    {
        [Key.Left] = MoveTo.Left, [Key.Right] = MoveTo.Right, [Key.Up] = MoveTo.Up, [Key.Down] = MoveTo.Down, [Key.Home] = MoveTo.Start, [Key.End] = MoveTo.End,
    };

    private Vector2 _pointer = Nowhere;
    private bool _leftDown;
    private FrameInput _pending;
    /// <summary>The panel that took a press, and the buttons it took and that are still down.</summary>
    private Panel? _pressedPanel;
    private readonly HashSet<MouseButton> _taken = [];
    /// <summary>The keys that are down, and the panels that were told so and are to be told when they come up.</summary>
    private readonly Dictionary<Key, Panel> _keysOf = [];
    /// <summary>A key's letter comes after it; that of a key that did something is not to be typed.</summary>
    private bool _dropsLetter;

    /// <summary>Answers what the window tells of. Tests and what drives the program from outside make it up.</summary>
    public void Answer(in Event happened)
    {
        if (happened.Kind is EventKind.Cursor or EventKind.MouseButton or EventKind.Scroll or EventKind.Key or EventKind.Char) _attendedAt = Now;
        if (GivesAway(happened)) return;
        switch (happened.Kind)
        {
            case EventKind.Close:
                Close();
                break;
            case EventKind.FramebufferResize when happened.Size is { Width: > 0, Height: > 0 } && (happened.Size.Width, happened.Size.Height) != (_width, _height):
                (_width, _height) = (happened.Size.Width, happened.Size.Height);
                Graphics.Resize(_width, _height);
                Redraw();
                break;
            case EventKind.Scale:
                SizeWindow(_width / _screenScale, _height / _screenScale);
                Redraw();
                break;
            case EventKind.Focus:
                if (!happened.State.Value) LetGo();
                Redraw();
                break;
            case EventKind.Cursor:
                PointerMoved((float)happened.Cursor.X, (float)happened.Cursor.Y);
                break;
            case EventKind.MouseButton:
                PointerMoved((float)happened.Button.X, (float)happened.Button.Y);
                PointerButton(happened.Button.Button, happened.Button.Action != KeyAction.Release, happened.Button.Mods, happened.Button.DoubleClick);
                break;
            case EventKind.Scroll:
                Wheel((float)happened.Scroll.X, (float)happened.Scroll.Y, happened.Scroll.Mods);
                break;
            case EventKind.Key:
                KeyTurned(happened.Key.Key, happened.Key.Action, happened.Key.Mods);
                break;
            case EventKind.Char when Rune.IsValid(happened.Character.Codepoint):
                Typed(new Rune(happened.Character.Codepoint).ToString());
                break;
            case EventKind.Drop:
                DropFiles([.. happened.Paths.ToArray()], (float)happened.Paths.X, (float)happened.Paths.Y);
                break;
            case EventKind.FileDialog when happened.Paths.Dialog == _askedFiles.Dialog && _askedFiles.Answer is { } asked:
                _askedFiles = default;
                asked.TrySetResult(happened.Paths.ToArray());
                Redraw();
                break;
        }
    }

    /// <summary>Files were dropped on the window from outside, and nothing under the pointer took them. A row, a tile or a view takes them
    /// with <c>ui.Drops&lt;FilesDropped&gt;(…)</c>, as it takes what is carried within the window.</summary>
    public event Action<FilesDropped>? Dropped;

    /// <summary>What the window does when files are dropped on it: the pointer is there from then on, as while they were carried over it nothing
    /// was told of it.</summary>
    /// <param name="x">In pixels, as <see cref="PointerMoved"/>.</param>
    public void DropFiles(IReadOnlyList<string> files, float x, float y)
    {
        PointerMoved(x, y);
        using var timed = Times.Of(TimedKind.Window, WindowTimes.Events);
        // A question is answered first.
        if (files.Count == 0 || _dialog is not null) return;
        if (_pending.Pressed || _pending.Released || _pending.RightPressed) Lay();
        EndTyping();
        var dropped = new FilesDropped(files, _pointer / Scale);
        _focused = PanelAtPointer() ?? _focused;
        Drag.Start(dropped, "");
        _pending = _pending with { Released = true };
        // The first frame lays out what the pointer is over, and hands it to that.
        Lay();
        Redraw();
        if (!Drag.WasTaken) Safely(() => Dropped.Tell(dropped));
    }

    /// <summary>The text others can paste. Without a window it is the shell's own.</summary>
    public string Clipboard
    {
        get => _platform?.ClipboardText ?? _clipboard;
        set
        {
            if (_platform is null) (_clipboard, _clipboardFiles) = (value, []);
            else _platform.ClipboardText = value;
        }
    }
    private string _clipboard = "";

    /// <summary>The files and folders on it, each whole, as they are copied in a window of files. Others that take no files are given their paths.</summary>
    public IReadOnlyList<string> ClipboardFiles
    {
        get => _window is null ? _clipboardFiles : FilesOnClipboard.Read();
        set
        {
            if (_window is not { } window) (_clipboard, _clipboardFiles) = (string.Join('\n', value), value);
            else if (!FilesOnClipboard.Write((nint)window.NativeHandle, value)) Clipboard = string.Join('\n', value);
        }
    }
    private IReadOnlyList<string> _clipboardFiles = [];

    /// <summary>Whether there are any, which costs next to nothing to ask.</summary>
    public bool HasClipboardFiles => _window is null ? _clipboardFiles.Count > 0 : FilesOnClipboard.AreThere;

    // ---- What the window tells of, one by one, for the window itself. Places are in pixels.

    public void PointerMoved(float x, float y)
    {
        if (_pointer == new Vector2(x, y)) return;
        using var timed = Times.Of(TimedKind.Window, WindowTimes.Events);
        _pointer = new(x, y);
        var isPulling = _leftDown || _pressedPanel is not null || Drag.Payload is not null;
        var isOther = _ui.MovePointer(_pointer, _leftDown);
        if (Tell(new(PanelInputKind.Moved, _pointer / Scale, Held)) | isOther | isPulling) Redraw();
    }

    public void PointerButton(MouseButton button, bool down, Mods held = Mods.None, bool isDouble = false)
    {
        using var timed = Times.Of(TimedKind.Window, WindowTimes.Events);
        // One frame answers one press or one release: the one before it is answered first.
        if (_pending.Pressed || _pending.Released || _pending.RightPressed) Lay();
        if (AsksWhatIsThis(button, down, held)) return;
        // What is typed in a field counts before what is pressed outside of it.
        if (down && !_ui.IsTypingAt()) EndTyping();
        // Where something is dropped the work goes on, as with a press.
        if (down || _ui.Drag is { Payload: not null, IsTaken: true }) _focused = PanelAtPointer() ?? _focused;
        var input = new PanelInput(down ? PanelInputKind.Pressed : PanelInputKind.Released, _pointer / Scale, held, button, IsDouble: isDouble);
        Redraw();
        if (down && Tell(input))
        {
            // Another may have been given the mouse by it, and hears of the release itself.
            if (_taker is null) _taken.Add(button);
            else _pressedPanel = null;
            return;
        }
        // A button comes up where it went down: with the panel that took it, or with what it was pressed on there.
        if (!down && _taken.Contains(button))
        {
            Tell(input);
            _taken.Remove(button);
            if (_taken.Count == 0) _pressedPanel = null;
            return;
        }
        if (!down && _pressedPanel is null) Tell(input);
        if (button == MouseButton.Left)
        {
            _leftDown = down;
            _ui.Raw.SetPointer(_pointer.X, _pointer.Y, down);
            _pending = _pending with { Pressed = down, Released = !down, DoubleClicked = down && isDouble };
        }
        else if (down && button == MouseButton.Right) _pending = _pending with { RightPressed = true };
        else if (down && button == MouseButton.Middle) CloseTabAtPointer();
    }

    /// <param name="x">The notches to the right.</param>
    /// <param name="y">The notches up.</param>
    public void Wheel(float x, float y, Mods held = Mods.None)
    {
        using var timed = Times.Of(TimedKind.Window, WindowTimes.Events);
        Redraw();
        if (_ui.TurnWheel(y)) return;
        if (Tell(new(PanelInputKind.Wheel, _pointer / Scale, held, Wheel: new(x, y)))) return;
        var notch = WheelRows * _ui.Shades.RowHeight * Scale;
        if (held.HasFlag(Mods.Shift) && x == 0) (x, y) = (-y, 0);
        _ui.Wheel(new Vector2(x, -y) * notch);
    }

    public void KeyTurned(Key key, KeyAction action, Mods held = Mods.None)
    {
        using var timed = Times.Of(TimedKind.Window, WindowTimes.Events);
        _dropsLetter = false;
        if (action == KeyAction.Release)
        {
            if (_keysOf.Remove(key, out var told)) Guarded(told, panel => panel.Handle(new(PanelInputKind.KeyUp, _pointer / Scale, held, Key: key)));
            return;
        }
        Redraw();
        // Who types on at once finds the field that the key before has opened.
        if (_mayHaveOpened && action == KeyAction.Press) Lay();
        if (_ui.IsMenuOpen && key != Key.Escape)
        {
            _dropsLetter = key == Key.Space;
            _barStep = _ui.MenuKey(key);
            return;
        }
        if (_ui.ChoiceKey(key)) return;
        if (_asksNext && key == Key.Escape)
        {
            _asksNext = false;
            return;
        }
        if (_ui.IsTyping && KeyInField(key, held)) return;
        if (QuickKey(key, action)) return;
        if (key == Key.Escape && (_dialog is not null || _quick is not null || _ui.IsMenuOpen || _ui.IsPopupOpen || Drag.Payload is not null))
        {
            _pending = _pending with { Escape = true };
            return;
        }
        if (_dialog is not null)
        {
            if (key is Key.Enter or Key.KpEnter) _pending = _pending with { Enter = true };
            return;
        }
        if (NextChord is { } next && key is not Key.Unknown && !IsHolding(key))
        {
            NextChord = null;
            _dropsLetter = true;
            Safely(() => next(new(key, held)));
            return;
        }
        var chord = new Chord(key, held);
        // Letters alone are typed while a field takes them.
        if (_ui.IsTyping && (held & (Mods.Control | Mods.Alt)) == 0 && key is < Key.F1 or > Key.F25) return;
        if (!_ui.IsTyping && PanelAtFront is { } front)
        {
            _keysOf[key] = front;
            if (Guarded(front, panel => panel.Handle(new(PanelInputKind.Key, _pointer / Scale, held, Key: key, Repeats: action == KeyAction.Repeat))))
            {
                _mayHaveOpened = true;
                return;
            }
        }
        if (Keys.Map.Find(chord, [.. KeyPlaces()]) is not { } command) return;
        _dropsLetter = true;
        // What stands in a text that is worked in counts already, and the caret stays there.
        if (_ui.CodeAtKeys is null) EndTyping();
        Commands.Run(command);
        _mayHaveOpened = true;
    }

    /// <summary>A key did something since the window was laid out: what it opened is not there yet.</summary>
    private bool _mayHaveOpened;

    /// <summary>Is given the next keys that are pressed, once, in place of the command they do: to choose keys for one.</summary>
    public Action<Chord>? NextChord { get; set; }

    /// <summary>Keys that only change what others mean.</summary>
    private static bool IsHolding(Key key) => key is Key.LeftShift or Key.RightShift or Key.LeftControl or Key.RightControl or Key.LeftAlt or Key.RightAlt or Key.LeftSuper or Key.RightSuper;

    public void Typed(string letter)
    {
        if (_dropsLetter || letter.Length == 0 || char.IsControl(letter[0])) return;
        using var timed = Times.Of(TimedKind.Window, WindowTimes.Events);
        Redraw();
        if (_ui.IsMenuOpen) _ui.MenuLetter(letter);
        else if (_ui.CodeAtKeys is { } code) code.Type(letter);
        else if (_ui.IsTyping) _ui.Raw.TypeText(Encoding.UTF8.GetBytes(letter));
        else if (_dialog is null) Guarded(PanelAtFront, panel => panel.Handle(new(PanelInputKind.Typed, _pointer / Scale, Held, Letter: letter)));
    }

    private void PointerLeft()
    {
        if (_leftDown) return;
        PointerMoved(Nowhere.X, Nowhere.Y);
    }

    /// <summary>What is held down with the other hand, as Alt while a button is pressed.</summary>
    public Mods Held => _platform?.Mods ?? _madeUpHeld;
    /// <summary>What is held down, for tests.</summary>
    internal Mods _madeUpHeld;

    /// <summary>What happened since the last frame, answered by the next one.</summary>
    private FrameInput TakeInput()
    {
        var input = _pending with { Pointer = _pointer / Scale, Down = _leftDown, IsTaken = _taken.Count > 0 };
        _pending = default;
        (_ui.Control, _ui.Shift, _ui.Alt) = (Held.HasFlag(Mods.Control), Held.HasFlag(Mods.Shift), Held.HasFlag(Mods.Alt));
        return input;
    }

    /// <summary>Where keys count now besides everywhere: in what the panel at front does, and in that panel.</summary>
    public IReadOnlyList<string> KeyPlacesNow => [.. KeyPlaces().Distinct()];

    /// <summary>What such a place is called: "in the view". A plugin names one of its own with its word <c>place.</c> and the place.</summary>
    public string TitleOfKeyPlace(string place) => Words.Find("fluxion.place." + place)
        ?? PluginsWithKeysIn(place).Select(plugin => Words.Find(plugin + ".place." + place)).FirstOrDefault(title => title is not null)
        ?? Editor.FindRow(place)?.Title(Words) ?? place;

    /// <summary>The plugins that have a command for the keys of a place, or a panel where they count.</summary>
    private IEnumerable<string> PluginsWithKeysIn(string place) => Commands.All.Where(command => command.In == place).Select(command => command.PluginId)
        .Concat(Editor.Rows<PanelAttribute>().Where(row => row.Text("keyPlace") == place).Select(row => row.PluginId));

    private readonly List<string> _firstPlaces = [];
    /// <summary>Has the keys of a place count before those of the panel in front, whichever that is: as the one that ends what all of the window is in the midst of. What a panel takes itself, as
    /// <c>Esc</c> in a drag, comes before that.</summary>
    /// <returns>To be let go of once they are to count no more.</returns>
    public IDisposable CountKeysFirst(string place)
    {
        _firstPlaces.Insert(0, place);
        return new Undoing(() => _firstPlaces.Remove(place));
    }

    private IEnumerable<string> KeyPlaces()
    {
        foreach (var place in _firstPlaces) yield return place;
        if (PanelAtFront is not { } front) yield break;
        IReadOnlyList<string> own = [];
        Guarded(front, panel => (own = panel.KeyPlaces).Count > 0);
        foreach (var place in own) yield return place;
        if (Editor.FindRow(front.Tab.Panel) is not { } row) yield break;
        if (row.Text("keyPlace") is { } named) yield return named;
        yield return row.Id;
    }

    /// <summary>A key in a field: it moves the caret, takes something away or ends the typing.</summary>
    private unsafe bool KeyInField(Key key, Mods held)
    {
        if (_ui.CodeAtKeys is { } code) return code.Press(key, held, () => Clipboard, words => Clipboard = words);
        var raw = _ui.Raw;
        var (isControl, isShift) = (held.HasFlag(Mods.Control), held.HasFlag(Mods.Shift));
        if (Moves.TryGetValue(key, out var way))
        {
            if (isControl) way = key switch { Key.Left => (byte)MoveTo.WordLeft, Key.Right => (byte)MoveTo.WordRight, Key.Home => (byte)MoveTo.TextStart, Key.End => (byte)MoveTo.TextEnd, _ => way };
            // The rows of an open list are gone through while its field is typed in.
            if (_quick is not null && key is Key.Up or Key.Down) return false;
            raw.TextAction(new EditAction { Kind = EditKind.Move, To = way, Select = isShift });
            return true;
        }
        switch (key)
        {
            case Key.Backspace: Act(isControl ? EditKind.BackspaceWord : EditKind.Backspace); return true;
            case Key.Delete: Act(isControl ? EditKind.DeleteWord : EditKind.Delete); return true;
            case Key.A when isControl: Act(EditKind.SelectAll); return true;
            case Key.Z when isControl: Act(isShift ? EditKind.Redo : EditKind.Undo); return true;
            case Key.Y when isControl: Act(EditKind.Redo); return true;
            case Key.C when isControl: Copy(EditKind.Copy); return true;
            case Key.X when isControl: Copy(EditKind.Cut); return true;
            case Key.V when isControl:
            {
                var text = Encoding.UTF8.GetBytes(Clipboard.ReplaceLineEndings(_ui.TypesLines ? "\n" : " "));
                fixed (byte* bytes = text) raw.TextAction(new EditAction { Kind = EditKind.Paste, Text = new Str(bytes, (nuint)text.Length) });
                return true;
            }
            case Key.Enter or Key.KpEnter when _quick is null:
                if (_ui.TypesLines && !isControl) raw.TypeText("\n"u8);
                else
                {
                    raw.SubmitFocused();
                    // In a question it is the answer too, as after a name was typed.
                    if (_dialog is not null) _pending = _pending with { Enter = true };
                }
                return true;
            case Key.Escape when _quick is null:
                _pending = _pending with { Escape = true };
                return true;
            case Key.Tab when _ui.TellsTab(isShift ? -1 : 1):
                EndTyping();
                return true;
            case Key.Tab:
                raw.Navigate(isShift ? (byte)Way.Previous : (byte)Way.Next);
                return true;
            default: return false;
        }
        void Act(int kind) => raw.TextAction(new EditAction { Kind = (byte)kind });
        void Copy(int kind)
        {
            var taken = raw.TextAction(new EditAction { Kind = (byte)kind });
            if (taken.Len > 0) Clipboard = taken.ToString();
        }
    }

    /// <summary>Tells the panel under the pointer, or the one a button went down in for as long as it is held.</summary>
    private bool Tell(PanelInput input)
    {
        var panel = _pressedPanel ?? PanelAtPointer();
        if (panel is null) return false;
        using var timed = Times.Of(TimedKind.Panel, panel.Tab.Panel);
        var taken = Guarded(panel, each => each.Handle(input));
        if (input.Kind == PanelInputKind.Pressed && taken) _pressedPanel = panel;
        return taken;
    }

    /// <summary>What is typed in a field counts from now on, as before a command is done that reads it.</summary>
    private void EndTyping()
    {
        if (!_ui.IsTyping || _isLaying) return;
        _ui.Raw.ClearFocus();
        Lay();
    }

    /// <summary>The window is no longer the one in front: what is still held down comes up elsewhere and is not told here.</summary>
    private void LetGo()
    {
        foreach (var button in _taken.ToArray()) PointerButton(button, false);
        if (_leftDown) PointerButton(MouseButton.Left, false);
        foreach (var key in _keysOf.Keys.ToArray()) KeyTurned(key, KeyAction.Release);
    }

    private void UseCursor(Window window)
    {
        UsePointerOf(_taker, window);
        var shape = _ui.Raw.Cursor();
        window.CursorShape = _asksNext ? CursorShape.PointingHand : _ui.PointerShape ?? (shape == 0 ? CursorShape.Arrow : (CursorShape)(shape - 1));
        var isTyping = _ui.IsTyping || _taker?.Typing is not null;
        if (window.TextInput != isTyping) window.TextInput = isTyping;
        if (isTyping && (_taker?.Typing ?? (_ui.CodeCaretBox is { } its ? its : _ui.Raw.Caret(out var typed) ? typed : (Box?)null)) is { } caret)
            window.SetTextInputArea((int)caret.X, (int)caret.Y, (uint)Math.Max(1, caret.Width), (uint)Math.Max(1, caret.Height));
    }
}
