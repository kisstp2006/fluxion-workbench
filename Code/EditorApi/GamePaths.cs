// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Assets;

namespace Fluxion.Editor.Api;

/// <summary>Where the files are that a game names, and which scene it begins with.</summary>
public static class GamePaths
{
    extension(IProject project)
    {
        /// <summary>The whole path of a file as a game names it: by its id, <c>uid://…</c>, or by its place in the project, <c>res://scenes/main.json</c>. Null for
        /// any other text, and an id that no file has.</summary>
        /// <param name="assets">Those of the open project.</param>
        public string? FileOf(string named, AssetDatabase? assets) =>
            !project.IsOpen ? null
            : assets is not null && assets.TryParse(named, out var id) ? assets.FileSystemPathOf(id)
            : named.StartsWith(AssetDatabase.ProjectScheme, StringComparison.Ordinal) ? Path.GetFullPath(Path.Combine(project.Folder, named[AssetDatabase.ProjectScheme.Length..]))
            : null;

        /// <summary>The whole path of the scene that the game begins with; null where the project names none, or one that nobody knows.</summary>
        /// <param name="assets">Those of the open project.</param>
        public string? FirstScene(AssetDatabase? assets)
        {
            if (!project.IsOpen || project.File.MainScene is not { } scene || assets is null) return null;
            // An older project names it by its path from the project's folder, and the file may have no UUID yet.
            return project.FileOf(scene, assets) ?? (assets.TryParse(scene, out _) ? null : Path.GetFullPath(Path.Combine(project.Folder, scene)));
        }
    }
}
