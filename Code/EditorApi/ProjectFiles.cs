// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.Editor.Api;

/// <summary>Which files in a project's folder are the person's own: by one rule for the panel of the files, for links and for new names.</summary>
public static class ProjectFiles
{
    private static readonly string[] MadeByBuilds = ["bin", "obj", "zig-out", "zig-pkg"];
    private static readonly EnumerationOptions Everywhere = new() { RecurseSubdirectories = true, IgnoreInaccessible = true };

    /// <summary>Whether a file or folder is one of them: neither made by a build nor in a folder that is hidden by a point before its name.</summary>
    /// <param name="path">From the project's folder.</param>
    public static bool IsOwn(string path) => !path.Split('/', '\\').Any(part => part.StartsWith('.') || MadeByBuilds.Contains(part));

    /// <summary>All of them with an ending, whole.</summary>
    /// <param name="ending">With its point, <c>.cs</c>.</param>
    public static IEnumerable<string> With(string ending, string projectFolder) =>
        Directory.EnumerateFiles(projectFolder, "*" + ending, Everywhere).Where(path => IsOwn(Path.GetRelativePath(projectFolder, path)));

    /// <summary>The ending of a scene that is made new.</summary>
    public const string NewScene = ".json";
    /// <summary>The endings that a scene may have, with a space between each. What other data ends so too is told by what is in the file.</summary>
    public const string SceneEndings = ".json .scene";

    /// <summary>Whether a file may be a scene, by its ending.</summary>
    public static bool IsScene(string path) => SceneEndings.Split(' ').Any(ending => path.EndsWith(ending, StringComparison.OrdinalIgnoreCase));

    /// <summary>All files that may be scenes, whole.</summary>
    public static IEnumerable<string> Scenes(string projectFolder) => SceneEndings.Split(' ').SelectMany(ending => With(ending, projectFolder));
}
