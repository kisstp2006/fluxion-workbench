// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Plugins.Kernel;

namespace Fluxion.Editor.Api;

/// <summary>On an <see cref="IUnsaidSettings"/>: the section of the project's settings that it tells of.</summary>
/// <param name="section">As the project's file calls it, <c>rendering_3d</c>.</param>
public sealed class UnsaidSettingsAttribute(string section) : RowAttribute("")
{
    public string Section { get; } = section;
}

/// <summary>Tells what counts for the settings of a section that the project says nothing of, where the code leaves that to whoever reads them, as to the
/// renderer: they are shown so, and not empty.</summary>
public interface IUnsaidSettings
{
    /// <summary>What a setting is then, as a project's file would say it; null where nobody knows, or not yet.</summary>
    string? Json(string key);
    /// <summary>One of them is another, as with another quality preset.</summary>
    event Action? Changed;
}
