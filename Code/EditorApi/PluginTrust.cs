// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Plugins.Kernel;

namespace Fluxion.Editor.Api;

/// <summary>Whether the code of plugins that were added to the editor may run on this computer: those of others can do what their author wants as soon as they are loaded, so a
/// person is asked before the first time. Service, which the program itself gives.</summary>
public interface IPluginTrust
{
    /// <summary>The folder with the plugins that were added for all projects.</summary>
    string AddedPlugins { get; }

    bool Allows(PluginCard card);

    /// <summary>Lets a plugin run from now on, as it is now, and starts it.</summary>
    void Allow(PluginCard card);

    /// <summary>Whether later versions of a plugin were trusted with an earlier one, and it need not be asked again.</summary>
    /// <param name="source">Who vouches for the id, as <c>nuget.org</c>.</param>
    bool AllowsLater(string id, string author, string source);
    void AllowLater(string id, string author, string source);
}
