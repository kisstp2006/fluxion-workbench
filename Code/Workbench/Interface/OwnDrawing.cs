// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using System.Runtime.InteropServices;
using Fluxion.Core.Graphics;
using Fluxion.RendererCore.UI;
using Fluxion.Workbench.Docking;
using Fluxion.Workbench.Timing;
using Clip = Fluxion.RendererCore.UI.Clip;
using CommandKind = Fluxion.RendererCore.UI.CommandKind;
using FontFace = Fluxion.RendererCore.Fonts.Font;
using Rect = Fluxion.Rhi.Rect;
using UiCommand = Fluxion.RendererCore.UI.Command;

namespace Fluxion.Workbench.Interface;

/// <summary>Something that draws a part of a panel by itself, where boxes laid out one by one would be too many or could not stand where they are
/// to: the sheet of a graph, a line of time. It is shown with <see cref="PanelUi.Own"/>.</summary>
public interface IOwnDrawing
{
    /// <summary>Called each time the window is laid out or <see cref="Panel.DrawOwnAgain"/> or <see cref="Shell.DrawAgain"/> asks for it, and never while nothing changes.</summary>
    void Draw(OwnPass pass);
}

/// <summary>Something among the boxes and words of an <see cref="IOwnDrawing"/> that has shaders of its own.</summary>
public interface IOwnShading
{
    void Draw(GraphicsDevice graphics, in OwnPlace place);
}

/// <summary>Where an <see cref="IOwnShading"/> draws, all of it in pixels.</summary>
/// <param name="At">The upper left of the part it is in.</param>
/// <param name="Cut">Nothing is to be drawn outside of it.</param>
/// <param name="Scale">The pixels to a unit.</param>
public readonly record struct OwnPlace(RenderTarget Target, Vector2 At, Vector2 Size, Rect Cut, float Scale);

/// <summary>What an <see cref="IOwnDrawing"/> draws with: what comes later lies over what came before. Places are in units from the upper left of its
/// part, and what is beyond it is cut off.</summary>
public sealed unsafe class OwnPass
{
    /// <summary>Custom draws from this number on are those of own drawings.</summary>
    internal const uint FirstCustom = 1u << 25;
    private const int FirstRoom = 256;
    /// <summary>Letters smaller than so many pixels cannot be read.</summary>
    private const float LeastLetters = 4;

    private readonly TextCache _text;
    private readonly PictureStore _pictures;
    private readonly FontFace[] _faces;
    private readonly List<(IOwnShading Shading, DockTab? Tab)> _shadings = [];
    /// <summary>What is drawn: it never moves in memory, as the renderer reads it there.</summary>
    private UiCommand[] _commands = NewRoom(FirstRoom), _before = NewRoom(FirstRoom);
    private int _count;
    private Vector2 _at;
    private PanelUi _ui = null!;
    /// <summary>Whose drawing is drawn.</summary>
    private DockTab? _tab;
    /// <summary>Which of the commands and shadings each drawing gave, by its place among all of them.</summary>
    private readonly List<(int Command, int Commands, int Shading, int Shadings)> _given = [];
    private readonly List<(IOwnShading Shading, DockTab? Tab)> _shadingsBefore = [];

    internal OwnPass(TextCache text, PictureStore pictures, FontFace[] faces) => (_text, _pictures, _faces) = (text, pictures, faces);

    /// <summary>How large the part is.</summary>
    public Vector2 Size { get; private set; }
    /// <summary>The pixels to a unit.</summary>
    public float Scale { get; private set; } = 1;

    private static UiCommand[] NewRoom(int commands) => GC.AllocateUninitializedArray<UiCommand>(commands, pinned: true);

    /// <summary>The window's commands with all that own drawings draw in place of the command that stands for each.</summary>
    /// <param name="only">Those that it fits draw anew, and the others are as they were; all of them where it is left out, as after the window was laid out.</param>
    internal ReadOnlySpan<UiCommand> Filled(ReadOnlySpan<UiCommand> commands, PanelUi ui, Func<IOwnDrawing, DockTab?, bool>? only = null)
    {
        (_ui, _count, Scale, _commands, _before) = (ui, 0, ui.Scale, _before, _commands);
        _shadingsBefore.Clear();
        _shadingsBefore.AddRange(_shadings);
        _shadings.Clear();
        if (only is null) _given.Clear();
        foreach (ref readonly var command in commands)
        {
            if (command.Kind != CommandKind.Custom || command.As.Custom.Data < FirstCustom)
            {
                Next() = command;
                continue;
            }
            var (place, number) = (command.Box, (int)(command.As.Custom.Data - FirstCustom));
            var ((drawing, tab), first) = (ui.OwnDrawings[number], (Command: _count, Shading: _shadings.Count));
            if (only?.Invoke(drawing, tab) == false) Keep(_given[number]);
            else
            {
                (_tab, _at, Size) = (tab, new(place.X, place.Y), new Vector2(place.Width, place.Height) / Scale);
                try
                {
                    Cut(new Box { Width = Size.X, Height = Size.Y });
                    using (Timed(tab)) drawing.Draw(this);
                    EndCut();
                }
                catch (Exception fault)
                {
                    // What it drew half is not to be seen.
                    _count = first.Command;
                    _shadings.RemoveRange(first.Shading, _shadings.Count - first.Shading);
                    ui.OwnFailed?.Invoke(tab, fault);
                }
            }
            while (_given.Count <= number) _given.Add(default);
            _given[number] = (first.Command, _count - first.Command, first.Shading, _shadings.Count - first.Shading);
        }
        return _commands.AsSpan(0, _count);
    }

    /// <summary>Has what a drawing gave the last time stand here again.</summary>
    private void Keep((int Command, int Commands, int Shading, int Shadings) given)
    {
        var moved = _shadings.Count - given.Shading;
        foreach (ref readonly var command in _before.AsSpan(given.Command, given.Commands))
        {
            ref var again = ref Next();
            again = command;
            if (command.Kind == CommandKind.Custom) again.As.Custom.Data = (uint)(command.As.Custom.Data + moved);
        }
        _shadings.AddRange(_shadingsBefore[given.Shading..(given.Shading + given.Shadings)]);
    }

    /// <summary>Draws what has shaders of its own, when the renderer comes to it.</summary>
    internal void Draw(GraphicsDevice graphics, in UiCommand command, Rect? cut, in RenderTarget target)
    {
        var (box, (shading, tab)) = (command.Box, _shadings[(int)(command.As.Custom.Data - FirstCustom)]);
        try { using (Timed(tab)) shading.Draw(graphics, new(target, new(box.X, box.Y), new(box.Width, box.Height), cut ?? new Rect(0, 0, target.Width, target.Height), Scale)); }
        catch (Exception fault) { _ui.OwnFailed?.Invoke(tab, fault); }
    }

    /// <summary>What a panel draws by itself has a time of its own, beside that of laying it out.</summary>
    private WindowTimes.Timed Timed(DockTab? tab) => _ui.Times is { } times && tab is not null ? times.Of(TimedKind.Own, tab.Panel) : default;

    private ref UiCommand Next()
    {
        if (_count == _commands.Length)
        {
            var larger = NewRoom(_count * 2);
            _commands.CopyTo(larger, 0);
            _commands = larger;
        }
        return ref _commands[_count++];
    }

    private ref UiCommand Next(int kind, in Box box)
    {
        ref var command = ref Next();
        command = default;
        (command.Kind, command.Transform) = ((byte)kind, Transform.Identity);
        command.Box = new Box { X = _at.X + box.X * Scale, Y = _at.Y + box.Y * Scale, Width = box.Width * Scale, Height = box.Height * Scale };
        return ref command;
    }

    /// <summary>A box of one colour.</summary>
    public void Fill(in Box box, Color color, float round = 0) => Fill(box, color, Corners.All(round));

    /// <summary>A box whose corners are not all as round.</summary>
    public void Fill(in Box box, Color color, in Corners round)
    {
        ref var fill = ref Next(CommandKind.Rectangle, box).As.Rectangle;
        (fill.Color, fill.CornerRadius) = (PanelUi.Of(color), Scaled(round));
    }

    /// <summary>A line round a box, inside of it.</summary>
    public void Edge(in Box box, Color color, float width = 1, float round = 0)
    {
        ref var edge = ref Next(CommandKind.Border, box).As.Border;
        (edge.Color, edge.Width, edge.CornerRadius, edge.Position) = (PanelUi.Of(color), Padding.All((ushort)MathF.Max(1, MathF.Round(width * Scale))), Scaled(Corners.All(round)), BorderPosition.Inside);
    }

    /// <summary>A square that stands on a corner, as the mark of a key on a line of time.</summary>
    /// <param name="middle">It is drawn about the whole pixel nearest to it, as letters are.</param>
    /// <param name="size">From one corner to the opposite one.</param>
    public void Diamond(Vector2 middle, float size, Color color)
    {
        var side = size * Scale / MathF.Sqrt(2);
        var whole = new Vector2(MathF.Round(_at.X + middle.X * Scale), MathF.Round(_at.Y + middle.Y * Scale));
        Turned(whole, new(side), Vector2.Normalize(Vector2.One), color);
    }

    /// <summary>A straight line in any direction. One that is level or upright lies on whole pixels.</summary>
    public void Line(Vector2 from, Vector2 to, float width, Color color)
    {
        var way = (to - from) * Scale;
        var (length, thick) = (way.Length(), MathF.Max(1, width * Scale));
        if (length <= 0) return;
        const float NearlyStraight = 0.75f;
        if (MathF.Min(MathF.Abs(way.X), MathF.Abs(way.Y)) >= NearlyStraight)
        {
            Turned(new Vector2(_at.X, _at.Y) + (from + to) / 2 * Scale, new(length, thick), way / length, color);
            return;
        }
        var (isLevel, middle, whole) = (MathF.Abs(way.X) > MathF.Abs(way.Y), (from + to) / 2, MathF.Round(thick) / Scale);
        var least = Vector2.Min(from, to);
        Fill(isLevel ? new Box { X = least.X, Y = Whole(middle.Y - whole / 2, _at.Y), Width = length / Scale, Height = whole } : new Box { X = Whole(middle.X - whole / 2, _at.X), Y = least.Y, Width = whole, Height = length / Scale }, color);

        float Whole(float place, float at) => (MathF.Round(at + place * Scale) - at) / Scale;
    }

    /// <summary>How wide the edge of what is turned is, in pixels: as soft as a box that covers its pixels in part.</summary>
    private const float SoftEdge = 0.85f;

    /// <summary>A box that is turned, all of it in pixels. A shadow with next to no blur has an edge that is soft on both of its sides; that of a filled box ends in the
    /// middle of a pixel, which is seen as steps where it is slanted.</summary>
    /// <param name="along">The way that its width goes, one long.</param>
    private void Turned(Vector2 middle, Vector2 size, Vector2 along, Color color)
    {
        ref var command = ref Next();
        command = default;
        (command.Kind, command.Box) = ((byte)CommandKind.Shadow, new Box { X = -size.X / 2, Y = -size.Y / 2, Width = size.X, Height = size.Y });
        command.Transform = new Transform { XAxis = along, YAxis = new(-along.Y, along.X), Origin = middle };
        (command.As.Shadow.Color, command.As.Shadow.Blur) = (PanelUi.Of(color), SoftEdge);
    }

    /// <summary>A soft shadow under a box that is drawn after it.</summary>
    public void Shadow(in Box box, Color color, float blur, float round = 0)
    {
        ref var shadow = ref Next(CommandKind.Shadow, box).As.Shadow;
        (shadow.Color, shadow.Blur, shadow.CornerRadius) = (PanelUi.Of(color), blur * Scale, Scaled(Corners.All(round)));
    }

    private Corners Scaled(in Corners round) => new() { TopLeft = round.TopLeft * Scale, TopRight = round.TopRight * Scale, BottomRight = round.BottomRight * Scale, BottomLeft = round.BottomLeft * Scale };

    /// <summary>Words on one line; none where they would be too small to read.</summary>
    /// <param name="left">Where they begin.</param>
    /// <param name="middle">The height of the middle of their line.</param>
    /// <param name="size">How large their letters are, in units.</param>
    public void Say(string words, float left, float middle, Color color, float size, bool strong = false) => Say(words, left, middle, color, size, strong ? PanelUi.StrongFont : PanelUi.PlainFont);

    private void Say(string words, float left, float middle, Color color, float size, ushort font)
    {
        var pixels = PixelsOf(size);
        if (words.Length == 0 || pixels < LeastLetters) return;
        var face = _faces[font];
        var height = face.LineHeight(face.ScaleFor(pixels));
        // Letters begin at a whole pixel, else they would swim while a sheet is moved.
        ref var command = ref Next(CommandKind.Text, default);
        command.Box = new Box { X = MathF.Round(_at.X + left * Scale), Y = MathF.Round(_at.Y + middle * Scale - height / 2), Width = Size.X * Scale, Height = height };
        ref var text = ref command.As.Text;
        var bytes = _text[words];
        text.Text = (byte*)Marshal.UnsafeAddrOfPinnedArrayElement(bytes, 0);
        (text.Len, text.Color, text.FontSize, text.Font) = ((uint)bytes.Length, PanelUi.Of(color), (ushort)pixels, font);
    }

    private float PixelsOf(float size) => MathF.Round(size * Scale);

    /// <summary>How wide words of a size are.</summary>
    public float WidthOf(string words, float size, bool strong = false)
    {
        var face = _faces[strong ? PanelUi.StrongFont : PanelUi.PlainFont];
        var pixels = PixelsOf(size);
        return pixels < 1 ? 0 : face.Measure(face.ScaleFor(pixels), _text[words]) / Scale;
    }

    /// <summary>Words cut short with three dots where they have no more room than so much.</summary>
    public string Fitting(string words, float room, float size, bool strong = false)
    {
        const string Dots = "…";
        if (WidthOf(words, size, strong) <= room) return words;
        // As many letters as fit, found by halving.
        var (fits, fails) = (0, words.Length);
        while (fails - fits > 1)
        {
            var tried = (fits + fails) / 2;
            if (WidthOf(words[..tried] + Dots, size, strong) <= room) fits = tried;
            else fails = tried;
        }
        return fits == 0 ? "" : words[..fits].TrimEnd() + Dots;
    }

    /// <summary>An icon about a place.</summary>
    public void Icon(string icon, Vector2 middle, Color color, float size = PanelUi.IconSize)
    {
        if (icon.Length > 0) Say(IconNames.Letter(icon), middle.X - size / 2, middle.Y, color, size, PanelUi.IconFont);
    }

    /// <summary>A picture, or a part of one, stretched over a box.</summary>
    /// <param name="part">Of the whole, from 0 to 1.</param>
    public void Picture(PictureId picture, in Box box, Box? part = null, float round = 0)
    {
        if (picture.IsNone) return;
        ref var image = ref Next(CommandKind.Image, box).As.Image;
        (image.Texture, image.Source, image.Tint, image.CornerRadius) = ((uint)picture.Number, part ?? new Box { Width = 1, Height = 1 }, PanelUi.Of(Color.White), Scaled(Corners.All(round)));
    }

    /// <summary>What follows is cut off outside of a box, until <see cref="EndCut"/>.</summary>
    public void Cut(in Box box) => Next(CommandKind.ScissorStart, box);

    public void EndCut() => Next(CommandKind.ScissorEnd, default);

    /// <summary>Has something with shaders of its own draw over all of the part, between what was drawn before and what comes after. It costs a pass of its own.</summary>
    public void Shade(IOwnShading shading)
    {
        Next(CommandKind.Custom, new Box { Width = Size.X, Height = Size.Y }).As.Custom.Data = FirstCustom + (uint)_shadings.Count;
        _shadings.Add((shading, _tab));
    }
}

public sealed unsafe partial class PanelUi
{
    /// <summary>What panels draw by themselves, and whose it is.</summary>
    internal List<(IOwnDrawing Drawing, DockTab? Tab)> OwnDrawings { get; } = [];
    /// <summary>Told when one of them throws, and whose it was.</summary>
    internal Action<DockTab?, Exception>? OwnFailed { get; init; }

    /// <summary>A part that something draws by itself; what is laid out in it stands over that.</summary>
    /// <param name="width">Its width; 0 takes the room there is.</param>
    public Part Own(string id, IOwnDrawing drawing, float width = 0, float height = 0)
    {
        OwnDrawings.Add((drawing, DrawnTab));
        return Opened(new Declaration
        {
            Id = Name(IdOf(id)), Width = width > 0 ? Sizing.Fixed(width) : Sizing.Grow(), Height = height > 0 ? Sizing.Fixed(height) : Sizing.Grow(),
            Clip = new Clip { Horizontal = true, Vertical = true, NoDragScroll = true }, Custom = OwnPass.FirstCustom + (uint)(OwnDrawings.Count - 1),
        });
    }
}
