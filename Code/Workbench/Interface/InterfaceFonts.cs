// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Graphics;
using FontFace = Fluxion.RendererCore.Fonts.Font;

namespace Fluxion.Workbench.Interface;

/// <summary>The faces of the window: words, strong words, icons and code. All windows of a program share them.</summary>
public sealed class InterfaceFonts : IDisposable
{
    /// <summary>Faces for code, the first that the system has.</summary>
    private static readonly string[] CodeFiles = ["JetBrainsMono-Regular.ttf", "CascadiaMono.ttf", "CascadiaCode.ttf", "consola.ttf"];

    public InterfaceFonts() => Faces = [Built("Inter-Regular.ttf"), Built("Inter-SemiBold.ttf"), new FontFace(Icons.Font), Code()];

    internal FontFace[] Faces { get; }

    private static FontFace Built(string file)
    {
        using var stream = typeof(InterfaceFonts).Assembly.GetManifestResourceStream("Fluxion.Workbench." + file)!;
        var bytes = new byte[stream.Length];
        stream.ReadExactly(bytes);
        return new FontFace(bytes);
    }

    private static FontFace Code()
    {
        var folder = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
        return CodeFiles.Select(file => Path.Combine(folder, file)).FirstOrDefault(File.Exists) is { } path ? new FontFace(File.ReadAllBytes(path)) : Built("Inter-Regular.ttf");
    }

    public void Dispose()
    {
        foreach (var face in Faces) face.Dispose();
    }
}
