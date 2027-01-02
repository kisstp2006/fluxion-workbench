// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Plugins.Kernel;
using System.Diagnostics;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Runtime.CompilerServices;
using Fluxion.Platform;
using Fluxion.RendererCore.UI;
using Fluxion.Workbench.Docking;
using Fluxion.Workbench.Look;
using FontFace = Fluxion.RendererCore.Fonts.Font;
using UiColor = Fluxion.RendererCore.UI.Color;
using UiImage = Fluxion.RendererCore.UI.Image;

namespace Fluxion.Workbench.Interface;

/// <summary>A part of the interface that is open until it is disposed: <c>using (ui.Row()) { … }</c>.</summary>
public readonly struct Part : IDisposable
{
    private readonly PanelUi? _ui;
    private readonly int _depth;
    private readonly ulong _scope;

    internal Part(PanelUi ui, int depth, ulong scope) => (_ui, _depth, _scope) = (ui, depth, scope);

    public void Dispose() => _ui?.CloseTo(_depth, _scope);
}

/// <summary>What the pointer and the keys did since the last frame.</summary>
internal readonly record struct FrameInput(Vector2 Pointer, bool Down, bool Pressed, bool Released, bool RightPressed, bool DoubleClicked, bool Escape, bool Enter)
{
    /// <summary>A panel has the mouse itself, as for a drag in a view, and no field or button knows of it.</summary>
    public bool IsTaken { get; init; }
}

/// <summary>What a panel draws with: words, buttons, fields and rows, laid out one after the other and drawn anew each
/// time. A thing that is used has an id, which is its own within the scope that is open: two panels of a kind do not clash,
/// and a list opens a scope for each of its rows. Lengths are in the window's units, one pixel at a scale of one.</summary>
public sealed unsafe partial class PanelUi : IDisposable
{
    internal const int IconSize = 16;
    private int TextSize => Shades.TextSize;
    private int SmallTextSize => Shades.SmallTextSize;
    private const float DragStart = 3, BadgeVeil = 0.12f;
    internal const ushort PlainFont = 0, StrongFont = 1, IconFont = 2, CodeFont = 3, SlantedFont = 4;
    private const ulong FirstScope = 0xCBF29CE484222325, HashStep = 0x100000001B3;

    private readonly TextCache _text = new();
    private readonly Scrollbar* _scrollbar = (Scrollbar*)NativeMemory.AllocZeroed((nuint)sizeof(Scrollbar));
    private ulong _scope = FirstScope;
    private int _depth;
    /// <summary>What the left button went down on, until it comes up.</summary>
    private ulong _held;
    private Vector2 _heldAt;
    private bool _pulled;
    private FrameInput _input;
    private bool _again;
    /// <summary>Where the pointer was in the frame before.</summary>
    private Vector2 _last;

    internal PanelUi(Ui raw, PictureStore pictures, DragDrop drag, FontFace[] faces) => (Raw, Pictures, Drag, Faces, OwnPass) = (raw, pictures, drag, faces, new(_text, pictures, faces));

    /// <summary>The interface beneath, for what is not here. What is opened there is to be closed there.</summary>
    public Ui Raw { get; }
    public PictureStore Pictures { get; }
    public DragDrop Drag { get; }
    public Shades Shades { get; internal set; } = new(Theme.Of(Theme.BuiltIn));
    /// <summary>The pixels to a unit.</summary>
    public float Scale { get; internal set; } = 1;
    /// <summary>The window, in units.</summary>
    public Vector2 WindowSize { get; internal set; }
    /// <summary>The tab whose panel is drawn now.</summary>
    internal DockTab? DrawnTab { get; set; }
    /// <summary>The panel that is drawn, in units: how much room there is for it.</summary>
    public Vector2 Room { get; internal set; }
    /// <summary>Seconds since the program began.</summary>
    public double Now { get; internal set; }

    // ---- What the pointer and the keys do now

    /// <summary>Where it is, in units. What is drawn by it is drawn again whenever it moves; the window rests otherwise while the pointer
    /// moves over the same thing.</summary>
    public Vector2 Pointer
    {
        get
        {
            _placeCounts = true;
            return _input.Pointer;
        }
    }
    /// <summary>Whether the place of the pointer was asked for in what is drawn now, and not only what it is over.</summary>
    private bool _placeCounts;
    /// <summary>What was asked about being under the pointer, and the answers that the frame was drawn by.</summary>
    private readonly List<(ulong Id, bool Within, bool Answer)> _asked = [];

    /// <summary>Tells the interface where the pointer is now.</summary>
    /// <returns>Whether the last frame would be another with it there.</returns>
    internal bool MovePointer(Vector2 place, bool isDown)
    {
        var before = Raw.PointerOver();
        Span<uint> over = stackalloc uint[Math.Min(before.Length, MostUnderPointer)];
        before[..over.Length].CopyTo(over);
        Raw.SetPointer(place.X, place.Y, isDown);
        if (_placeCounts || !Raw.PointerOver().SequenceEqual(over)) return true;
        foreach (var (id, within, answer) in _asked)
            if (answer != (within ? Raw.IsPointerWithin(_text[id]) : Raw.IsPointerOver(_text[id]))) return true;
        return false;
    }
    private const int MostUnderPointer = 64;

    private bool Asked(ulong id, bool within)
    {
        var answer = within ? Raw.IsPointerWithin(_text[id]) : Raw.IsPointerOver(_text[id]);
        _asked.Add((id, within, answer));
        return answer;
    }
    public bool PointerDown => _input.Down;
    /// <summary>What was drawn in this frame that says which row it is of.</summary>
    private readonly List<(ulong Drawn, string Id, string Title, DockTab? In)> _owners = [];

    /// <summary>Says of something that is drawn which row it is of, by its whole id, for a person who asks what it is, and for one who is shown where it is.</summary>
    /// <param name="id">What it was drawn with.</param>
    /// <param name="row">For one thing of a panel the panel's id, <c>#</c> and a name that stays: <c>fluxion.files.files#Assets/Balloon.png</c>.</param>
    public void IsOf(string id, string row, string title) => IsOf(IdOf(id), row, title);

    /// <param name="id">The number it was drawn with, as <see cref="NumberOfField"/> gives that of a field.</param>
    /// <inheritdoc cref="IsOf(string, string, string)"/>
    public void IsOf(ulong id, string row, string title) => _owners.Add((id, row, title, DrawnTab));

    /// <summary>Where what says that it is of a row was drawn, and in which tab; the largest where several do, as a panel and its tab.</summary>
    internal (Box Box, DockTab? In)? BoxOfOwner(string row)
    {
        (Box Box, DockTab? In)? largest = null;
        foreach (var owner in _owners)
            if (owner.Id == row && BoxOf(owner.Drawn) is { } box && box.Width * box.Height > (largest is { } known ? known.Box.Width * known.Box.Height : 0)) largest = (box, owner.In);
        return largest;
    }

    /// <summary>The innermost of those under the pointer.</summary>
    internal (string Id, string Title)? OwnerAtPointer
    {
        get
        {
            for (var index = _owners.Count - 1; index >= 0; index--)
                if (IsWithin(_owners[index].Drawn)) return (_owners[index].Id, _owners[index].Title);
            return null;
        }
    }

    /// <summary>Whether it is elsewhere than in the last frame.</summary>
    internal bool PointerMoved => Pointer != _last;
    /// <summary>Whether the button went down, or came up, since the last frame.</summary>
    public bool PointerPressed => _input.Pressed;
    public bool PointerReleased => _input.Released;
    /// <summary>The pointer's shape in this frame where a panel wants another than what is under it has, as a cross to point at something: set it
    /// while the pointer is over the part it is for.</summary>
    public CursorShape? PointerShape { get; set; }
    internal bool EscapePressed => _input.Escape;
    internal bool EnterPressed => _input.Enter;
    public bool Control { get; internal set; }
    public bool Shift { get; internal set; }
    public bool Alt { get; internal set; }
    /// <summary>Whether something is still being changed: a button is held, in whichever panel, or a field is typed in. What is changed until
    /// then is one step to undo.</summary>
    public bool IsEditing => PointerDown || _input.IsTaken || _typing != 0;
    /// <summary>When the window is to be drawn again though nothing happens.</summary>
    internal double WakeAt { get; private set; }

    /// <summary>Has the frame laid out once more before it is shown, for what something in it changed.</summary>
    public void Again()
    {
        _again = true;
        Times?.AsksAgain();
    }

    /// <summary>Who took the time of the frame.</summary>
    internal Timing.WindowTimes? Times { get; init; }

    /// <summary>Looks for things with the same id; null where nobody is told of them.</summary>
    internal SharedIds? SharedIds { get; init; }

    /// <summary>Has the window drawn after so many seconds, for what changes by itself.</summary>
    public void Wake(double seconds) => WakeAt = Math.Min(WakeAt, Now + seconds);

    /// <summary>Begins to lay a frame out.</summary>
    internal void Begin(in FrameInput input)
    {
        _input = input;
        (_again, WakeAt, PointerShape, _placeCounts) = (false, double.PositiveInfinity, null, false);
        _asked.Clear();
        SharedIds?.Begin();
        (_scope, _depth) = (FirstScope, 0);
        _scrolls.Clear();
        _wheeled.Clear();
        _lists.Clear();
        _owners.Clear();
        OwnDrawings.Clear();
        *_scrollbar = new Scrollbar
        {
            Width = 6, CornerRadius = 3, MinThumbSize = 24, ThumbColor = Of(Color.Mix(Shades.Hover, Shades.Off, 0.35f)),
        };
        if (input.Pressed) (_held, _heldAt, _pulled) = (0, input.Pointer, false);
        if (input.Down && _held != 0 && Vector2.Distance(input.Pointer, _heldAt) > DragStart) _pulled = true;
        if (input.Escape && _typing != 0) CancelTyping();
        else if (input.Escape && (Drag.Cancel() || CloseMenu() || ClosePopup())) _input = input with { Escape = false };
        if (input.Pressed) LeavePopup();
    }

    /// <summary>Ends what a frame laid out. True where it is to be laid out again at once.</summary>
    internal bool End()
    {
        CloseTo(0, FirstScope);
        EndPopup();
        EndDrag();
        EndTyping();
        EndCode();
        if (_input.Released)
        {
            if (_pulled && _typing == 0 && CodeAtKeys is null) Raw.ClearFocus();
            (_held, _pulled) = (0, false);
        }
        _last = _input.Pointer;
        _turned = default;
        return _again;
    }

    /// <summary>So many words were written since the window was laid out that it is time to let go of them.</summary>
    internal bool HasManyWords => _text.IsFull;

    /// <summary>Before the first of a frame's passes.</summary>
    internal void BeginFrame()
    {
        _spared = SparedSeconds;
        _text.Trim();
    }

    // ---- What takes longer than a frame may

    /// <summary>In seconds: how long a frame goes on with work that is done bit by bit, as finding among many thousands. All panels and
    /// passes have it together, so that the window stays quick.</summary>
    private const double SparedSeconds = 0.006;
    private double _spared;

    /// <summary>The time that this frame has left for work that is done bit by bit; it is used up until what is returned is disposed. Where
    /// something is left to do afterwards, the next frame is asked for with <see cref="Wake"/>.
    /// <code>using (var spared = ui.Spare()) do FindOne(); while (IsFinding &amp;&amp; spared.IsLeft);</code></summary>
    public Spared Spare() => new(this);

    public readonly ref struct Spared
    {
        private readonly PanelUi _ui;
        private readonly long _began = Stopwatch.GetTimestamp();

        internal Spared(PanelUi ui) => _ui = ui;

        public TimeSpan Left => TimeSpan.FromSeconds(Math.Max(0, _ui._spared - Stopwatch.GetElapsedTime(_began).TotalSeconds));
        public bool IsLeft => Left > TimeSpan.Zero;

        public void Dispose() => _ui._spared -= Stopwatch.GetElapsedTime(_began).TotalSeconds;
    }

    public void Dispose() => NativeMemory.Free(_scrollbar);

    // ---- Ids and what is open

    /// <summary>The number of a thing with this id in the scope that is open.</summary>
    public ulong IdOf(string name)
    {
        var hash = _scope;
        foreach (var letter in name) hash = (hash ^ letter) * HashStep;
        return hash;
    }

    internal static ulong Sub(ulong id, uint number) => (id ^ number + 1) * HashStep;

    internal static UiColor Of(Color color) => Unsafe.BitCast<Color, UiColor>(color);

    /// <summary>Opens a scope: ids within it are apart from the same ones elsewhere.</summary>
    public Part Scope(string id)
    {
        var part = new Part(this, _depth, _scope);
        _scope = IdOf(id);
        return part;
    }

    public Part Scope(long id)
    {
        var part = new Part(this, _depth, _scope);
        _scope = (_scope ^ (ulong)id) * HashStep ^ (ulong)id >> 7;
        return part;
    }

    internal Str Name(ulong id) => Str.Of(_text[id]);

    private void Open(in Declaration declaration)
    {
        SharedIds?.Look(declaration);
        Raw.Open(declaration);
        _depth++;
    }

    private void Close()
    {
        Raw.Close();
        _depth--;
    }

    internal int Depth => _depth;
    internal ulong ScopeNow => _scope;

    /// <summary>Has something that a plugin gave draw here. Where it throws, now or before, it is left out until its plugin is started anew, and
    /// the panel goes on.</summary>
    /// <param name="thing">What draws, by whose code its plugin is known.</param>
    /// <param name="doing">What it does, as "drawing a field": it stands with the fault among the problems.</param>
    /// <returns>False where it did not draw, for something plain in its place.</returns>
    public bool Guarded(object thing, string doing, Action<PanelUi> draw)
    {
        if (PluginCalls.IsLeftOut(thing)) return false;
        var (depth, scope) = (_depth, _scope);
        if (PluginCalls.Use(thing, doing, () => draw(this))) return true;
        CloseTo(depth, scope);
        // What it drew half is not to be seen.
        Again();
        return false;
    }

    /// <summary>Has something draw here, and closes what it left open where it throws. The fault goes on to whoever asked.</summary>
    public void Within(Action<PanelUi> draw)
    {
        var (depth, scope) = (_depth, _scope);
        try { draw(this); }
        catch
        {
            CloseTo(depth, scope);
            throw;
        }
    }

    /// <summary>Closes all that was opened since, so that a panel that failed half way leaves nothing open.</summary>
    internal void CloseTo(int depth, ulong scope)
    {
        while (_depth > depth) Close();
        _scope = scope;
    }

    internal Part Opened(in Declaration declaration)
    {
        var part = new Part(this, _depth, _scope);
        Open(declaration);
        return part;
    }

    // ---- What is pointed at and pressed

    internal bool IsOver(ulong id) => Drag.Payload is null && Asked(id, within: false);
    internal bool IsWithin(ulong id) => Asked(id, within: true);
    /// <summary>Whether the pointer is over something that was drawn, or over what is in it. A panel that keeps what is under the pointer by itself is not told that the pointer left it, and asks this.</summary>
    public bool IsPointerWithin(string id) => IsWithin(IdOf(id));

    /// <summary>Whether the pointer is over a thing of the last frame, or over something in it.</summary>
    public bool IsPointedAt(string id) => IsWithin(IdOf(id));

    /// <summary>Where a thing was in the last frame, in units.</summary>
    public Box? BoxOf(string id) => BoxOf(IdOf(id));

    internal Box? BoxOf(ulong id) => Raw.BoxOf(_text[id], out var box)
        ? new Box { X = box.X / Scale, Y = box.Y / Scale, Width = box.Width / Scale, Height = box.Height / Scale } : null;

    /// <summary>Whether a thing was clicked: pressed, and let go of over it.</summary>
    internal bool Clicks(ulong id)
    {
        if (_input.Pressed && IsOver(id)) _held = id;
        if (!_input.Released || _held != id || _pulled && !IsOver(id) || !IsOver(id)) return false;
        Again();
        return true;
    }

    internal bool IsHeld(ulong id) => _held == id;

    /// <summary>Whether a field is typed in or dragged, or one of the numbers that it is made of.</summary>
    public bool IsWorkedIn(string id)
    {
        var field = IdOf(id);
        bool Is(ulong part) => _typing == part || _held == part && PointerDown;
        for (var number = 0u; number < FieldParts; number++)
            if (Is(Sub(field, number))) return true;
        return Is(field);
    }
    /// <summary>More parts than any field has.</summary>
    private const uint FieldParts = 16;

    /// <summary>Whether it was clicked with the right button, for its menu: also a field, by its name, anywhere in its line.</summary>
    public bool RightClicked(string id) => _input.RightPressed && (IsWithin(IdOf(id)) || IsWithin(Sub(IdOf(id), FieldLine)));

    // ---- Lying out

    /// <summary>A part whose things stand beside each other.</summary>
    /// <param name="height">Its height; 0 is as high as what is in it.</param>
    /// <param name="gap">The room between its things.</param>
    /// <param name="grow">Whether it takes what room is left along its parent.</param>
    /// <param name="fills">Whether it takes all of the height there is, its things at the top.</param>
    /// <param name="least">The least height where it is as high as what is in it.</param>
    /// <param name="right">Whether its things stand at its right end.</param>
    public Part Row(float height = 0, int gap = 6, int padding = 0, Color fill = default, bool grow = true, bool right = false, float width = 0, float round = 0, bool fills = false, float least = 0) => Opened(new Declaration
    {
        Width = width > 0 ? Sizing.Fixed(width) : grow ? Sizing.Grow() : Sizing.Fit(), Height = height > 0 ? Sizing.Fixed(height) : fills ? Sizing.Grow() : Sizing.Fit(least), Gap = (ushort)gap,
        Padding = Padding.Xy((ushort)padding, 0), AlignY = fills ? (byte)AlignY.Top : (byte)AlignY.CenterY, AlignX = (byte)(right ? AlignX.Right : AlignX.Left), BackgroundColor = Of(fill), CornerRadius = Corners.All(round),
    });

    /// <summary>A part whose things stand below each other.</summary>
    /// <param name="width">Its width; 0 takes the room there is.</param>
    /// <param name="fills">Whether it takes all of the height too.</param>
    /// <param name="height">Its height; 0 is as high as what is in it.</param>
    /// <param name="line">The colour of a line round it; none where it is left out.</param>
    public Part Column(float width = 0, int gap = 0, int padding = 0, Color fill = default, bool fills = false, float round = 0, float height = 0, Color line = default) => Opened(new Declaration
    {
        Direction = Direction.TopToBottom, Width = width > 0 ? Sizing.Fixed(width) : Sizing.Grow(), Height = height > 0 ? Sizing.Fixed(height) : fills ? Sizing.Grow() : Sizing.Fit(), Gap = (ushort)gap,
        Padding = Padding.All((ushort)padding), BackgroundColor = Of(fill), CornerRadius = Corners.All(round), Border = line.A > 0 ? new Border { Color = Of(line), Width = Padding.All(1) } : default,
        Clip = new Clip { Horizontal = true, NoDragScroll = true },
    });

    /// <summary>A name that was found, with the letters that were typed in the accent's colour.</summary>
    /// <param name="onlyMeant">It may have been found by something else than its name, which is marked only where it has what was typed.</param>
    public void Matched(string name, string typed, bool onlyMeant = false, Color? color = null)
    {
        var places = QuickMatch.Places(typed, name, onlyMeant);
        using var words = Row(gap: 0, grow: false);
        for (var (from, next) = (0, 0); from < name.Length; from = next)
        {
            var isTyped = places.Contains(from);
            for (next = from + 1; next < name.Length && places.Contains(next) == isTyped; next++) { }
            Text(name[from..next], isTyped ? Shades.AccentText : color ?? Shades.Text);
        }
    }

    /// <summary>Things beside each other that go on in a new line where they do not fit.</summary>
    public Part Wrapped(int gap = 6, int lineGap = 6, int padding = 0) => Opened(new Declaration
    {
        Width = Sizing.Grow(), Wrap = true, Gap = (ushort)gap, WrapGap = (ushort)lineGap, Padding = Padding.All((ushort)padding), AlignY = AlignY.CenterY,
    });

    /// <summary>A part with other room on each of its sides than its things have between them.</summary>
    public Part Inset(int left, int top, int right, int bottom, bool fills = false) => Opened(new Declaration
    {
        Direction = Direction.TopToBottom, Width = Sizing.Grow(), Height = fills ? Sizing.Grow() : Sizing.Fit(),
        Padding = new Padding { Left = (ushort)left, Top = (ushort)top, Right = (ushort)right, Bottom = (ushort)bottom },
    });

    /// <summary>Takes the room that is left, so that what follows stands at the end.</summary>
    public void Spring() => Raw.Empty(new Declaration { Width = Sizing.Grow(), Height = Sizing.Grow() });

    /// <summary>The same, and how much room it had when the panel was laid out last: nought in a bar that is too full, null at first.</summary>
    public float? Spring(string id)
    {
        Raw.Empty(new Declaration { Id = Name(IdOf(id)), Width = Sizing.Grow(), Height = Sizing.Grow() });
        return BoxOf(id)?.Width;
    }

    /// <summary>Room of a size, across and down.</summary>
    public void Space(float size) => Raw.Empty(new Declaration { Width = Sizing.Fixed(size), Height = Sizing.Fixed(size) });

    /// <summary>A line between groups of a bar.</summary>
    public void Divider()
    {
        using (Row(18, 0, 4, grow: false)) Raw.Empty(new Declaration { Width = Sizing.Fixed(1), Height = Sizing.Fixed(18), BackgroundColor = Of(Shades.Line) });
    }

    /// <summary>A line between two parts beside each other, as high as they are.</summary>
    public void Upright() => Raw.Empty(new Declaration { Width = Sizing.Fixed(1), Height = Sizing.Grow(), BackgroundColor = Of(Shades.Window) });

    /// <summary>A line across.</summary>
    public void Rule() => Raw.Empty(new Declaration { Width = Sizing.Grow(), Height = Sizing.Fixed(1), BackgroundColor = Of(Shades.Line) });

    // ---- Words, icons, pictures

    internal FontFace[] Faces { get; }
    internal OwnPass OwnPass { get; }

    /// <summary>How wide words are drawn, where no window is too small for them.</summary>
    public float WidthOf(string words, bool strong = false) => WidthOf(words, strong ? StrongFont : PlainFont);

    private float WidthOf(string words, ushort face)
    {
        if (Faces.Length == 0) return 0;
        const int MostBytesOfALetter = 3;
        Span<byte> text = stackalloc byte[words.Length * MostBytesOfALetter];
        var font = Faces[face];
        return MathF.Ceiling(font.Measure(font.ScaleFor(Shades.TextSize), text[..System.Text.Encoding.UTF8.GetBytes(words, text)]));
    }

    /// <summary>Words on one line.</summary>
    /// <param name="color">Their colour; that of ordinary words where it is left out.</param>
    public void Text(string words, Color? color = null, bool strong = false, int size = 0) => Say(words, color ?? Shades.Text, strong ? StrongFont : PlainFont, size);

    /// <summary>Words of less weight: units, hints, what is beside the point.</summary>
    public void Quiet(string words) => Say(words, Shades.Quiet, PlainFont, TextSize);

    /// <summary>Text in the face for code, whose letters are all as wide.</summary>
    public void Code(string words, Color? color = null, int size = 0) => Say(words, color ?? Shades.Text, CodeFont, size);

    /// <summary>Words that go on in new lines where they do not fit.</summary>
    public void Paragraph(string words, Color? color = null, int size = 0, bool strong = false)
    {
        using (Opened(new Declaration { Width = Sizing.Grow() }))
            Raw.Text(_text[words], new TextStyle { Color = Of(color ?? (strong ? Shades.Text : Shades.Quiet)), FontSize = (ushort)(size > 0 ? size : TextSize), Font = strong ? StrongFont : PlainFont, Wrap = WrapMode.Words });
    }

    public void Title(string words) => Say(words, Shades.Text, StrongFont, 22);
    public void Heading(string words) => Say(words, Shades.Text, StrongFont, Shades.HeadTextSize);

    internal void Say(string words, Color color, ushort font, int size)
    {
        if (words.Length > 0) Raw.Text(_text[words], new TextStyle { Color = Of(color), FontSize = (ushort)(size > 0 ? size : TextSize), Font = font, Wrap = WrapMode.None });
    }

    /// <summary>Words that give way: they take the room there is, and what does not fit is cut off.</summary>
    /// <param name="grows">It takes more room than its words need, so that what follows stands at the far end.</param>
    public void Fitting(string words, Color? color = null, bool strong = false, bool centred = false, int size = 0, bool right = false, bool grows = true, bool slanted = false)
    {
        var width = Sizing.Grow();
        // So many letters fill any window, and need not be measured.
        const int MostMeasured = 1000;
        if (!grows && words.Length < MostMeasured && WidthOf(words, strong) is > 0 and var needed) width.Max = needed + 1;
        Open(new Declaration { Width = width, AlignX = (byte)(centred ? AlignX.CenterX : right ? AlignX.Right : AlignX.Left), Clip = new Clip { Horizontal = true, NoDragScroll = true } });
        Say(words, color ?? Shades.Text, strong ? StrongFont : slanted ? SlantedFont : PlainFont, size);
        Close();
    }

    /// <summary>An icon: one of the engine's <c>Icons</c>, or what a plugin's row names.</summary>
    public void Icon(string? icon, Color? color = null, int size = IconSize)
    {
        Open(new Declaration { Width = Sizing.Fixed(size), Height = Sizing.Fixed(size), AlignX = AlignX.CenterX, AlignY = AlignY.CenterY });
        if (!string.IsNullOrEmpty(icon)) Say(IconNames.Letter(icon), color ?? Shades.Quiet, IconFont, size);
        Close();
    }

    /// <summary>A round spot, as beside what is not saved.</summary>
    public void Spot(Color color, float size = 7) => Raw.Empty(new Declaration { Width = Sizing.Fixed(size), Height = Sizing.Fixed(size), CornerRadius = Corners.All(size / 2), BackgroundColor = Of(color) });

    /// <summary>A picture, as large as asked for; 0 takes the room there is.</summary>
    /// <param name="covers">It fills all of that, and what does not fit is cut off.</param>
    public void Picture(PictureId picture, float width = 0, float height = 0, float round = 0, bool covers = false)
    {
        if (!covers) picture = Pictures.For(picture, (int)MathF.Round(width * Scale));
        // One that covers its place is larger than that, and is cut at its edges.
        Open(new Declaration { Width = width > 0 ? Sizing.Fixed(width) : Sizing.Grow(), Height = height > 0 ? Sizing.Fixed(height) : Sizing.Grow(), Clip = new Clip { Horizontal = covers, Vertical = covers, NoDragScroll = true } });
        Paint(picture, round, covers);
        Close();
    }

    /// <summary>A picture over all of the open part.</summary>
    private void Paint(PictureId picture, float round, bool covers = false)
    {
        if (picture.IsNone) return;
        if (picture.Opaque)
        {
            Raw.Empty(new Declaration { Width = Sizing.Grow(), Height = Sizing.Grow(), Custom = PictureStore.FirstCustom + (uint)picture.Number });
            return;
        }
        var (width, height) = Pictures.SizeOf(picture);
        var image = new UiImage { Texture = (uint)picture.Number };
        var shape = height > 0 ? (float)width / height : 1;
        Raw.Empty(new Declaration
        {
            Width = Sizing.Grow(), Height = Sizing.Grow(), Contain = covers ? 0 : shape, Cover = covers ? shape : 0, CornerRadius = Corners.All(round), Image = &image,
        });
    }

    /// <summary>A word with a ground of its own among others: keys, counts, marks. It is as large as those, so that all stand on one line.</summary>
    /// <param name="fill">Its ground; a veil of the text's colour when null, which is seen on whatever it stands on.</param>
    /// <param name="size">Another size, for one that stands alone.</param>
    public void Badge(string words, Color? color = null, Color? fill = null, int size = 0)
    {
        using (Opened(new Declaration { Padding = Padding.Xy(5, 1), CornerRadius = Corners.All(3), BackgroundColor = Of(fill ?? Shades.Text with { A = BadgeVeil }) })) Say(words, color ?? Shades.Quiet, PlainFont, size);
    }

    /// <summary>A line between two points of the open part, over what is in it.</summary>
    public void Line(Vector2 from, Vector2 to, float width, Color color)
    {
        var way = to - from;
        var turn = new Rotation { Radians = MathF.Atan2(way.Y, way.X), Pivot = new Vector2(0, 0.5f) };
        var place = new Floating { Attach = Attach.Parent, Offset = from - new Vector2(0, width / 2), Clip = FloatClip.LikeChildren };
        Raw.Empty(new Declaration
        {
            Width = Sizing.Fixed(way.Length()), Height = Sizing.Fixed(width), BackgroundColor = Of(color), CornerRadius = Corners.All(width / 2), RotateShape = &turn, Floating = &place, Passthrough = true,
        });
    }

    /// <summary>Things at a place of the open part, over what is in it and without a ground; they stand about it when they are
    /// centred.</summary>
    /// <param name="above">They stand on the place instead of hanging from it.</param>
    public Part At(float x, float y, bool centred = false, bool above = false)
    {
        var anchor = centred ? new Anchor { ElementX = AlignX.CenterX, ElementY = AlignY.CenterY } : above ? new Anchor { ElementY = AlignY.Bottom } : default;
        var place = new Floating { Attach = Attach.Parent, Offset = new Vector2(x, y), Anchor = anchor, Clip = FloatClip.LikeChildren };
        return Opened(new Declaration { Floating = &place, Gap = 4, AlignY = AlignY.CenterY, Passthrough = true });
    }

    /// <summary>A place of the open part that a <see cref="Popup"/> of the same id opens at, where nothing else stands that it could belong to.</summary>
    public void Peg(string id, float x, float y)
    {
        using (At(x, y)) Raw.Empty(new Declaration { Id = Name(IdOf(id)), Width = Sizing.Fixed(1), Height = Sizing.Fixed(1), Passthrough = true });
    }

    /// <summary>A bar that says how much of something is done.</summary>
    /// <param name="part">Of the whole, from 0 to 1.</param>
    public void Progress(float part, float width, float height = 4)
    {
        using (Row(height, 0, 0, Shades.Hover, grow: false, width: width, round: height / 2))
            using (Row(height, 0, 0, Shades.Accent, grow: false, width: Math.Clamp(width * part, height, width), round: height / 2)) { }
    }

    /// <summary>An edge round a box of the open part, over what is in it, as round what the keys go to.</summary>
    public void Edge(float x, float y, float width, float height, Color color, int thickness = 2)
    {
        var place = new Floating { Attach = Attach.Parent, Offset = new Vector2(x, y), Clip = FloatClip.LikeChildren };
        Raw.Empty(new Declaration
        {
            Floating = &place, Width = Sizing.Fixed(width), Height = Sizing.Fixed(height), Passthrough = true, Border = new Border { Color = Of(color), Width = Padding.All((ushort)thickness) },
        });
    }

    /// <summary>Words on a plate at a place of the open part, as over a view.</summary>
    /// <param name="ends">It ends at the place instead of beginning there, for one beside what stands at a right edge.</param>
    public Part Plate(float x, float y, bool ends = false)
    {
        var place = new Floating { Attach = Attach.Parent, Offset = new Vector2(x, y), Anchor = ends ? new Anchor { ElementX = AlignX.Right } : default, Clip = FloatClip.LikeChildren };
        return Opened(PlateLook with { Floating = &place });
    }

    /// <summary>A plate among others, as in <see cref="PlatesAtFoot"/>: a <see cref="Paragraph"/> on it goes on in new lines where it does not fit.</summary>
    public Part Plate() => Opened(PlateLook);

    private const int PlateSide = 9, PlateTop = 4;
    private Declaration PlateLook => new() { Padding = Padding.Xy(PlateSide, PlateTop), Gap = 8, AlignY = AlignY.CenterY, CornerRadius = Corners.All(Shades.SmallRound), BackgroundColor = Of(Shades.Plate) };

    /// <summary>How high a plate with one <see cref="Paragraph"/> becomes, for who has to know it before the plate is laid out.</summary>
    public float PlateHeight(string words, float width)
    {
        if (Faces.Length == 0) return 0;
        var (font, room, space, lines) = (Faces[PlainFont], width - 2 * PlateSide, WidthOf(" "), 0);
        foreach (var paragraph in words.Split('\n'))
        {
            var filled = 0f;
            lines++;
            foreach (var word in paragraph.Split(' '))
            {
                var its = WidthOf(word);
                if (filled > 0 && filled + space + its > room) (filled, lines) = (0, lines + 1);
                filled += (filled > 0 ? space : 0) + its;
            }
        }
        return lines * font.LineHeight(font.ScaleFor(Shades.TextSize)) + 2 * PlateTop;
    }

    /// <summary>A pile of plates that stands on the foot of the open part, as over a picture.</summary>
    /// <param name="width">So wide its plates may become.</param>
    public Part PlatesAtFoot(float edge, float width)
    {
        var place = new Floating
        {
            Attach = Attach.Parent, Anchor = new Anchor { ElementY = AlignY.Bottom, ParentY = AlignY.Bottom }, Offset = new Vector2(edge, -edge), Clip = FloatClip.LikeChildren,
        };
        return Opened(new Declaration { Floating = &place, Direction = Direction.TopToBottom, Width = Sizing.Fixed(width), Gap = 4, Passthrough = true });
    }
}
