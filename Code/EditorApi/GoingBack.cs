// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text;

namespace Fluxion.Editor.Api;

/// <summary>A document of which older versions can be brought back, each as a step like any other. Another plugin's documents are in the same menu entry
/// by it.</summary>
public interface IGoesBack
{
    /// <summary>The files of it that have older versions, whole.</summary>
    IReadOnlyList<string> FilesWithVersions { get; }
    IReadOnlyList<OlderVersion> VersionsOf(string file);
    /// <summary>Gives what tells what a version of a file has otherwise than now. It is asked for on the window's thread, and what it gives is
    /// called beside it.</summary>
    Func<byte[], VersionLook> LookAt(string file);
    /// <summary>Has a file be what it was in a version.</summary>
    /// <returns>False where it is so already, or cannot be.</returns>
    /// <exception cref="FormatException">The version cannot be read.</exception>
    bool GoBack(string file, byte[] version, string stepName);
}

/// <summary>What an older version of a file has otherwise than the file has now.</summary>
/// <param name="Things">How many things it has, where it is made of such; null for a text.</param>
/// <param name="ComeBack">What is not there any more, by its names, which are empty for one without, or by its lines.</param>
/// <param name="Go">What came since.</param>
/// <param name="Change">What is otherwise in both.</param>
public sealed record VersionLook(int? Things, IReadOnlyList<string> ComeBack, IReadOnlyList<string> Go, IReadOnlyList<string> Change)
{
    public bool IsSame => ComeBack.Count + Go.Count + Change.Count == 0;

    /// <summary>For any text: the lines that only one of the two has. Where only their order is other, all of them that moved are told.</summary>
    public static VersionLook OfLines(ReadOnlySpan<byte> version, ReadOnlySpan<byte> now)
    {
        if (version.SequenceEqual(now)) return new(null, [], [], []);
        static string[] LinesOf(ReadOnlySpan<byte> text) => Encoding.UTF8.GetString(text).ReplaceLineEndings("\n").Split('\n');
        var (then, today) = (LinesOf(version), LinesOf(now));
        var (come, go) = (Without(then, today), Without(today, then));
        if (come.Count + go.Count == 0) come = [.. then.Where((line, place) => place >= today.Length || today[place] != line)];
        // Only blanks or the ends of lines are other.
        return new(null, come.Count + go.Count == 0 ? [""] : come, go, []);

        static List<string> Without(string[] lines, string[] others)
        {
            var left = new Dictionary<string, int>();
            foreach (var other in others) left[other] = left.GetValueOrDefault(other) + 1;
            var only = new List<string>();
            foreach (var line in lines)
                if (left.GetValueOrDefault(line) is > 0 and var count) left[line] = count - 1;
                else if (line.Trim() is { Length: > 0 } words) only.Add(words);
            return only;
        }
    }
}
