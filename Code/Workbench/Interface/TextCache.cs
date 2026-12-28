// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.InteropServices;
using System.Text;

namespace Fluxion.Workbench.Interface;

/// <summary>Words and ids as the interface takes them, UTF-8 that never moves in memory. Each is made once, so a frame that
/// says the same again makes nothing.</summary>
internal sealed class TextCache
{
    private const int MostKept = 20_000;
    /// <summary>There is so much of it that it is let go of before the next frame.</summary>
    public bool IsFull => _texts.Count > MostKept;
    private readonly Dictionary<string, byte[]> _texts = new(StringComparer.Ordinal);
    private readonly Dictionary<ulong, byte[]> _ids = [];

    public byte[] this[string text]
    {
        get
        {
            if (_texts.TryGetValue(text, out var bytes)) return bytes;
            bytes = GC.AllocateUninitializedArray<byte>(Encoding.UTF8.GetByteCount(text), pinned: true);
            Encoding.UTF8.GetBytes(text, bytes);
            return _texts[text] = bytes;
        }
    }

    /// <summary>The interface's name of a thing with this number.</summary>
    public byte[] this[ulong id]
    {
        get
        {
            if (_ids.TryGetValue(id, out var bytes)) return bytes;
            bytes = GC.AllocateUninitializedArray<byte>(sizeof(ulong), pinned: true);
            MemoryMarshal.Write(bytes, in id);
            return _ids[id] = bytes;
        }
    }

    /// <summary>Lets go of what was kept once there is much of it. Only between frames.</summary>
    public void Trim()
    {
        if (IsFull) _texts.Clear();
        if (_ids.Count > MostKept) _ids.Clear();
    }
}
