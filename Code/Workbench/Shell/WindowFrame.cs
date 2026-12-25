// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Fluxion.Workbench;

/// <summary>Takes the system's title off a window and lets the program draw its own in that place, while the window keeps its
/// edges to size it by, its shadow, and what the system does with a window dragged to a side of the screen.</summary>
internal sealed unsafe partial class WindowFrame : IDisposable
{
    private const int WindowProcedure = -4;
    private const uint NoMove = 0x2, NoSize = 0x1, NoZOrder = 0x4, NoActivate = 0x10, FrameChanged = 0x20;
    private const int FrameHeight = 33, PaddedBorder = 92;

    // What Windows tells a window, by its names for them.
    private const uint SizeChanged = 0x0005, EraseGround = 0x0014, AskSize = 0x0083, AskPlace = 0x0084, PointerMovedOutside = 0x00A0, LoopEntered = 0x0231, LoopLeft = 0x0232;
    // Places of a window.
    private const nint InClient = 1, InCaption = 2, AtTop = 12, AtTopLeft = 13, AtTopRight = 14;

    private static readonly Dictionary<nint, WindowFrame> Frames = [];

    private readonly nint _window;
    private readonly nint _before;
    private bool _inLoop;

    public WindowFrame(nint window)
    {
        _window = window;
        Frames[window] = this;
        _before = SetWindowLongPtrW(window, WindowProcedure, (nint)(delegate* unmanaged[Stdcall]<nint, uint, nint, nint, nint>)&Handle);
        SetWindowPos(window, 0, 0, 0, 0, 0, NoMove | NoSize | NoZOrder | NoActivate | FrameChanged);
    }

    /// <summary>Whether a pixel of the window is one to drag it by.</summary>
    public Func<int, int, bool>? IsTitle { get; set; }
    /// <summary>The window was made another size while the system holds the thread, which it does for as long as the button is
    /// down: it is to be drawn at once.</summary>
    public Action<uint, uint>? Resized { get; set; }
    /// <summary>The pointer went where the system answers for it.</summary>
    public Action? PointerLeft { get; set; }

    /// <summary>What the window is filled with by the system until there is a first picture: red in the lowest byte, then green and blue.</summary>
    public uint? Ground { get; set; }

    /// <summary>Has the window filled at once, not when its thread comes to it.</summary>
    public void ShowGround() => UpdateWindow(_window);

    public void Dispose()
    {
        SetWindowLongPtrW(_window, WindowProcedure, _before);
        Frames.Remove(_window);
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static nint Handle(nint window, uint message, nint first, nint second)
    {
        if (!Frames.TryGetValue(window, out var frame)) return DefWindowProcW(window, message, first, second);
        try { return frame.Answer(message, first, second); }
        // Nothing may be thrown through the system's code.
        catch (Exception) { return CallWindowProcW(frame._before, window, message, first, second); }
    }

    private nint Answer(uint message, nint first, nint second)
    {
        switch (message)
        {
            case AskSize when first != 0:
            {
                // The sides and the foot stay the system's; the top is ours, but for what of a maximised window is beyond the screen.
                var top = ((Edges*)second)->Top;
                var answer = Before(message, first, second);
                ((Edges*)second)->Top = top + (IsZoomed(_window) ? EdgeHeight : 0);
                return answer;
            }
            case AskPlace:
            {
                var place = Before(message, first, second);
                if (place != InClient) return place;
                var point = new Point { X = (short)(second & 0xFFFF), Y = (short)(second >> 16 & 0xFFFF) };
                ScreenToClient(_window, &point);
                if (!IsZoomed(_window) && point.Y < EdgeHeight / 2)
                {
                    Edges client;
                    GetClientRect(_window, &client);
                    return point.X < EdgeHeight ? AtTopLeft : point.X >= client.Right - EdgeHeight ? AtTopRight : AtTop;
                }
                return IsTitle?.Invoke(point.X, point.Y) == true ? InCaption : InClient;
            }
            case EraseGround when Ground is { } ground:
            {
                Edges client;
                GetClientRect(_window, &client);
                var brush = CreateSolidBrush(ground);
                FillRect(first, &client, brush);
                DeleteObject(brush);
                return 1;
            }
            case PointerMovedOutside:
                PointerLeft?.Invoke();
                break;
            case LoopEntered:
                _inLoop = true;
                break;
            case LoopLeft:
                _inLoop = false;
                break;
            case SizeChanged when _inLoop:
            {
                var answer = Before(message, first, second);
                var (width, height) = ((uint)(second & 0xFFFF), (uint)(second >> 16 & 0xFFFF));
                if (width > 0 && height > 0) Resized?.Invoke(width, height);
                return answer;
            }
        }
        return Before(message, first, second);
    }

    private nint Before(uint message, nint first, nint second) => CallWindowProcW(_before, _window, message, first, second);

    private int EdgeHeight
    {
        get
        {
            var dots = GetDpiForWindow(_window);
            return GetSystemMetricsForDpi(FrameHeight, dots) + GetSystemMetricsForDpi(PaddedBorder, dots);
        }
    }

    private struct Edges { public int Left, Top, Right, Bottom; }
    private struct Point { public int X, Y; }

    [LibraryImport("user32.dll")] private static partial nint SetWindowLongPtrW(nint window, int index, nint value);
    [LibraryImport("user32.dll")] private static partial nint CallWindowProcW(nint before, nint window, uint message, nint first, nint second);
    [LibraryImport("user32.dll")] private static partial nint DefWindowProcW(nint window, uint message, nint first, nint second);
    [LibraryImport("user32.dll")][return: MarshalAs(UnmanagedType.Bool)] private static partial bool SetWindowPos(nint window, nint after, int x, int y, int width, int height, uint flags);
    [LibraryImport("user32.dll")][return: MarshalAs(UnmanagedType.Bool)] private static partial bool IsZoomed(nint window);
    [LibraryImport("user32.dll")][return: MarshalAs(UnmanagedType.Bool)] private static partial bool ScreenToClient(nint window, Point* point);
    [LibraryImport("user32.dll")][return: MarshalAs(UnmanagedType.Bool)] private static partial bool GetClientRect(nint window, Edges* edges);
    [LibraryImport("user32.dll")][return: MarshalAs(UnmanagedType.Bool)] private static partial bool UpdateWindow(nint window);
    [LibraryImport("user32.dll")] private static partial int FillRect(nint surface, Edges* edges, nint brush);
    [LibraryImport("gdi32.dll")] private static partial nint CreateSolidBrush(uint color);
    [LibraryImport("gdi32.dll")][return: MarshalAs(UnmanagedType.Bool)] private static partial bool DeleteObject(nint thing);
    [LibraryImport("user32.dll")] private static partial uint GetDpiForWindow(nint window);
    [LibraryImport("user32.dll")] private static partial int GetSystemMetricsForDpi(int index, uint dots);
}
