// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.Workbench.Settings;

/// <summary>Reads and writes the small files of a person's choices, which several windows may have open at once.</summary>
internal static class WholeFile
{
    private const string BrokenEnd = ".broken";

    /// <summary>The text of a file, empty where there is none. Others may write it or put another in its place meanwhile.</summary>
    public static string Read(string path)
    {
        if (!File.Exists(path)) return "";
        using var reader = new StreamReader(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
        return reader.ReadToEnd();
    }

    /// <summary>Writes a file whole or not at all, and makes its folder where there is none.</summary>
    /// <exception cref="IOException">It cannot be written; what was there stays.</exception>
    public static void Write(string path, string text)
    {
        path = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var unfinished = $"{path}.{Environment.ProcessId}";
        try
        {
            File.WriteAllText(unfinished, text);
            File.Move(unfinished, path, overwrite: true);
        }
        catch
        {
            File.Delete(unfinished);
            throw;
        }
    }

    /// <summary>Keeps a file that cannot be read beside the new one, for a person to take from it what they need.</summary>
    public static void PutAside(string path)
    {
        if (File.Exists(path)) File.Move(path, path + BrokenEnd, overwrite: true);
    }
}
