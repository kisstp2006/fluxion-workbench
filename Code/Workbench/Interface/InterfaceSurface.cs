// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Fluxion.Core.Graphics;
using Fluxion.Plugins.UI;
using Fluxion.RendererCore.UI;
using Fluxion.Workbench.Docking;
using Fluxion.Workbench.Timing;
using FontFace = Fluxion.RendererCore.Fonts.Font;
using UiCommand = Fluxion.RendererCore.UI.Command;
using UiSize = Fluxion.RendererCore.UI.Size;
using Surface = Fluxion.RendererCore.UI.Surface;

namespace Fluxion.Workbench.Interface;

/// <summary>The interface of one window: it is laid out, and drawn as a layer of the window's graphics device.</summary>
internal sealed unsafe class InterfaceSurface : IDisposable
{
    /// <summary>How often a frame is laid out again at most, so that what answers itself does not hang the window.</summary>
    private const int MostPasses = 4;

    private readonly GraphicsDevice _graphics;
    private readonly Ui _ui = new();
    private readonly InterfaceRenderer _renderer;
    private readonly GCHandle _faces;
    private readonly Layer _layer;
    private readonly WindowTimes _times;
    /// <summary>What was laid out, which stays until the window is laid out again, and that with what panels draw by themselves in its place.</summary>
    private UiCommand* _laid, _commands;
    private int _laidCount, _count;

    public InterfaceSurface(GraphicsDevice graphics, InterfaceFonts fonts, DragDrop drag, WindowTimes times, Action<string>? tellsSharedIds, Action<DockTab?, Exception> ownFailed)
    {
        (_graphics, _times) = (graphics, times);
        _faces = GCHandle.Alloc(fonts.Faces);
        _ui.SetMeasurer(&Measure, &LineHeight, (void*)GCHandle.ToIntPtr(_faces));
        _ui.SetFonts(PanelUi.StrongFont, PanelUi.IconFont);
        _renderer = new InterfaceRenderer(graphics, fonts.Faces[PanelUi.PlainFont]);
        _renderer.Batcher.SetFaces(fonts.Faces);
        // A letter one face lacks is drawn from that of the words, and an icon in the midst of words from the icons'.
        _renderer.Batcher.SetFallbacks([PanelUi.PlainFont, PanelUi.IconFont]);
        var pictures = new PictureStore(graphics, _renderer.Batcher);
        Panel = new PanelUi(_ui, pictures, drag, fonts.Faces) { Times = times, OwnFailed = ownFailed, SharedIds = tellsSharedIds is null ? null : new(tellsSharedIds) };
        _renderer.DrawCustom = (in UiCommand command, Rhi.Rect? cut, in RenderTarget target) =>
        {
            if (command.As.Custom.Data >= OwnPass.FirstCustom) Panel.OwnPass.Draw(_graphics, command, cut, target);
            else pictures.DrawOpaque(command, cut, target);
        };
        graphics.AddLayer(_layer = new Layer(this));
    }

    /// <summary>How heavy words are drawn, as the theme wants it.</summary>
    public float LetterWeight { set => _renderer.LetterWeight = value; }

    public PanelUi Panel { get; }
    public Ui Ui => _ui;

    /// <summary>Lays a frame out, again at once where something in it changed what it shows.</summary>
    /// <param name="scale">The pixels to a unit.</param>
    public void Lay(uint width, uint height, float scale, float seconds, FrameInput input, Action<PanelUi> draw)
    {
        (Panel.Scale, Panel.WindowSize) = (scale, new Vector2(width, height) / scale);
        Panel.BeginFrame();
        for (var pass = 0; pass < MostPasses; pass++)
        {
            _times.Pass();
            _ui.Tick(pass == 0 ? seconds : 0);
            _ui.Begin(Surface.Of(width, height, scale));
            Panel.Begin(input);
            draw(Panel);
            var again = Panel.End();
            using var laying = _times.Of(TimedKind.Window, WindowTimes.Laying);
            var laid = _ui.End();
            _laid = (UiCommand*)Unsafe.AsPointer(ref MemoryMarshal.GetReference(laid));
            _laidCount = laid.Length;
            Fill();
            // What was pressed and let go of is answered once.
            input = input with { Pressed = false, Released = false, RightPressed = false, DoubleClicked = false, Escape = false, Enter = false };
            var pointer = _ui.PointerState();
            if (pointer.State is PointerState.PressedThisFrame or PointerState.ReleasedThisFrame) _ui.SetPointer(pointer.Position.X, pointer.Position.Y, input.Down);
            if (again) continue;
            if (!Panel.ListsAreShort()) return;
            _times.AsksAgain();
        }
        Panel.Wake(0);
    }

    /// <summary>Has what panels draw by themselves drawn, where the window was laid out last.</summary>
    /// <param name="only">Those that this fits alone; the others stay as they were.</param>
    public void Fill(Func<IOwnDrawing, DockTab?, bool>? only = null)
    {
        var commands = new ReadOnlySpan<UiCommand>(_laid, _laidCount);
        if (Panel.OwnDrawings.Count > 0) commands = Panel.OwnPass.Filled(commands, Panel, only);
        _commands = (UiCommand*)Unsafe.AsPointer(ref MemoryMarshal.GetReference(commands));
        _count = commands.Length;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static UiSize Measure(void* context, byte* text, nuint length, TextStyle* style)
    {
        // The interface asks for the width of the same words twice in a row, for how wide they are and for how narrow they can be.
        var words = new ReadOnlySpan<byte>(text, checked((int)length));
        if (style->Font == _measured.Font && style->FontSize == _measured.FontSize && words.SequenceEqual(MeasuredWords.AsSpan(0, _measured.Length))) return _measured.Size;
        var font = FaceOf(context, style);
        var scale = font.ScaleFor(style->FontSize);
        var size = new UiSize { Width = font.Measure(scale, words), Height = font.LineHeight(scale) };
        if (words.TryCopyTo(MeasuredWords)) _measured = (words.Length, style->Font, style->FontSize, size);
        return size;
    }

    private const int LongestMeasured = 256;
    /// <summary>The words that were measured last, and what came out.</summary>
    private static readonly byte[] MeasuredWords = new byte[LongestMeasured];
    private static (int Length, ushort Font, ushort FontSize, UiSize Size) _measured;

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static float LineHeight(void* context, TextStyle* style)
    {
        var font = FaceOf(context, style);
        return font.LineHeight(font.ScaleFor(style->LineHeight == 0 ? style->FontSize : style->LineHeight));
    }

    private static FontFace FaceOf(void* context, TextStyle* style)
    {
        var faces = (FontFace[])GCHandle.FromIntPtr((nint)context).Target!;
        return faces[style->Font < faces.Length ? style->Font : PanelUi.PlainFont];
    }

    public void Dispose()
    {
        _graphics.RemoveLayer(_layer);
        Panel.Pictures.Dispose();
        _renderer.Dispose();
        Panel.Dispose();
        _ui.Dispose();
        _faces.Free();
    }

    private sealed class Layer(InterfaceSurface surface) : RenderLayer
    {
        public override int Order => RenderOrder.Interface;

        public override void Render(GraphicsDevice graphics, in RenderTarget target)
        {
            surface.Panel.Pictures.Tell();
            using var timed = surface._times.Of(TimedKind.Window, WindowTimes.InterfaceDrawing);
            surface._renderer.Draw(new ReadOnlySpan<UiCommand>(surface._commands, surface._count), target, 0);
        }
    }
}
