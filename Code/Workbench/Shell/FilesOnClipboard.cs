// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.InteropServices;

namespace Fluxion.Workbench;

/// <summary>Files on the system's clipboard, as its own windows of files copy and paste them.</summary>
internal static unsafe partial class FilesOnClipboard
{
    // The system's names for what lies on its clipboard.
    private const uint TextFormat = 13, FilesFormat = 15;
    private const uint Movable = 0x2;
    private const uint HowMany = uint.MaxValue;
    /// <summary>Another program may hold the clipboard for a moment.</summary>
    private const int Tries = 10, TryAgainAfter = 5;

    /// <summary>What stands before the names of the files; the names follow each other, each ended by a nought, and one more at the end.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct Header
    {
        public uint NamesAt;
        public int X, Y;
        public int IsOutsideClient;
        public int IsWide;
    }

    public static bool AreThere => IsClipboardFormatAvailable(FilesFormat);

    /// <summary>The files and folders, each whole.</summary>
    public static IReadOnlyList<string> Read()
    {
        if (!AreThere || !Open(0)) return [];
        try { return PathsIn(GetClipboardData(FilesFormat)); }
        finally { CloseClipboard(); }
    }

    /// <summary>The paths in what the system hands files over by.</summary>
    internal static IReadOnlyList<string> PathsIn(nint files)
    {
        if (files == 0) return [];
        var paths = new string[DragQueryFileW(files, HowMany, null, 0)];
        for (var index = 0u; index < paths.Length; index++)
        {
            var length = DragQueryFileW(files, index, null, 0);
            var path = new char[length + 1];
            fixed (char* letters = path) _ = DragQueryFileW(files, index, letters, length + 1);
            paths[index] = new(path, 0, (int)length);
        }
        return paths;
    }

    /// <summary>Puts them there, and their paths as text for what takes no files.</summary>
    /// <param name="window">Whose clipboard it is then.</param>
    /// <returns>False where another program does not let go of it.</returns>
    public static bool Write(nint window, IReadOnlyList<string> paths)
    {
        if (!Open(window)) return false;
        try
        {
            EmptyClipboard();
            Hand(FilesFormat, MemoryOf(paths));
            Hand(TextFormat, MemoryWith(MemoryMarshal.AsBytes((string.Join("\r\n", paths) + "\0").AsSpan())));
            return true;
        }
        finally { CloseClipboard(); }
    }

    /// <summary>The system's memory with files as it hands them over; nought where there is none left.</summary>
    internal static nint MemoryOf(IReadOnlyList<string> paths)
    {
        var header = new Header { NamesAt = (uint)sizeof(Header), IsWide = 1 };
        return MemoryWith([.. new ReadOnlySpan<byte>(&header, sizeof(Header)), .. MemoryMarshal.AsBytes((string.Join('\0', paths) + "\0\0").AsSpan())]);
    }

    private static nint MemoryWith(ReadOnlySpan<byte> bytes)
    {
        var memory = GlobalAlloc(Movable, (nuint)bytes.Length);
        if (memory == 0) return 0;
        bytes.CopyTo(new(GlobalLock(memory), bytes.Length));
        GlobalUnlock(memory);
        return memory;
    }

    /// <summary>Gives memory to the clipboard, whose it is from then on.</summary>
    private static void Hand(uint format, nint memory)
    {
        if (memory != 0 && SetClipboardData(format, memory) == 0) Free(memory);
    }

    internal static void Free(nint memory) => GlobalFree(memory);

    private static bool Open(nint window)
    {
        for (var tried = 0; tried < Tries; tried++)
        {
            if (OpenClipboard(window)) return true;
            Thread.Sleep(TryAgainAfter);
        }
        return false;
    }

    [LibraryImport("user32.dll")][return: MarshalAs(UnmanagedType.Bool)] private static partial bool OpenClipboard(nint window);
    [LibraryImport("user32.dll")][return: MarshalAs(UnmanagedType.Bool)] private static partial bool CloseClipboard();
    [LibraryImport("user32.dll")][return: MarshalAs(UnmanagedType.Bool)] private static partial bool EmptyClipboard();
    [LibraryImport("user32.dll")][return: MarshalAs(UnmanagedType.Bool)] private static partial bool IsClipboardFormatAvailable(uint format);
    [LibraryImport("user32.dll")] private static partial nint GetClipboardData(uint format);
    [LibraryImport("user32.dll")] private static partial nint SetClipboardData(uint format, nint memory);
    [LibraryImport("shell32.dll")] private static partial uint DragQueryFileW(nint files, uint index, char* path, uint length);
    [LibraryImport("kernel32.dll")] private static partial nint GlobalAlloc(uint how, nuint size);
    [LibraryImport("kernel32.dll")] private static partial void* GlobalLock(nint memory);
    [LibraryImport("kernel32.dll")][return: MarshalAs(UnmanagedType.Bool)] private static partial bool GlobalUnlock(nint memory);
    [LibraryImport("kernel32.dll")] private static partial nint GlobalFree(nint memory);
}
