// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Plugins.Kernel;
using Fluxion.Workbench;

namespace Fluxion.Editor.Api;

/// <summary>On any class of a plugin: a set of input actions that the input page offers to put into a game at once, as those to walk, look and jump by. Its words
/// are the row's own, and what they say stands beside it.
/// <code>[UsualActions("driving", "templates/driving.json", Icon = "Car")]</code></summary>
/// <param name="file">A file beside the plugin: a list of actions as <c>project.fluxion</c> has them. A group in it is a word of the plugin, <c>group.movement</c>, where it
/// has such a one.</param>
[AttributeUsage(AttributeTargets.Class, Inherited = false, AllowMultiple = true)]
public sealed class UsualActionsAttribute(string id, string file) : RowAttribute(id)
{
    public string File { get; } = file;
}
