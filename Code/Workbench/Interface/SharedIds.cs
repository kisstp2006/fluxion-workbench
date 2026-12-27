// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics;
using System.Runtime.InteropServices;
using Fluxion.RendererCore.UI;

namespace Fluxion.Workbench.Interface;

/// <summary>Finds things of one frame that have the same id. To the pointer they are one: where one of them is pointed at, all of them light up.</summary>
/// <param name="tell">Is told once of each place in the code that draws such a thing.</param>
internal sealed class SharedIds(Action<string> tell)
{
    private readonly HashSet<ulong> _drawn = [];
    private readonly HashSet<string> _told = [];

    /// <summary>Before anything of a frame is laid out.</summary>
    public void Begin() => _drawn.Clear();

    public void Look(in Declaration declaration)
    {
        if (declaration.Id.Len != sizeof(ulong) || _drawn.Add(MemoryMarshal.Read<ulong>(declaration.Id.Span))) return;
        var place = Place();
        if (_told.Add(place)) tell(place);
    }

    /// <summary>The method outside of the workbench that is drawing, or the nearest one within it.</summary>
    private static string Place()
    {
        var methods = new StackTrace().GetFrames().Select(frame => frame.GetMethod()).OfType<System.Reflection.MethodBase>().Where(method => method.DeclaringType != typeof(SharedIds)).ToList();
        var method = methods.Find(method => method.DeclaringType?.Assembly != typeof(SharedIds).Assembly) ?? methods[0];
        return $"{method.DeclaringType?.FullName}.{method.Name}";
    }
}
