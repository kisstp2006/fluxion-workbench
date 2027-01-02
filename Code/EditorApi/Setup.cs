// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Plugins.Kernel;
using Fluxion.Workbench.Interface;

namespace Fluxion.Editor.Api;

/// <summary>On an <see cref="ISetupCheck"/>: something that the editor or its games need of the computer, which the page of the first start looks for. Its name is the row's title, and the
/// row's tip stands under it while it is looked for.
/// <code>[SetupCheck("dotnet", Order = 2)] public sealed class HasDotNet : ISetupCheck { … }</code></summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class SetupCheckAttribute(string id) : RowAttribute(id);

public interface ISetupCheck
{
    /// <summary>Looks whether all is there. It is called on the window's thread, so what takes time is done beside it. While something is missing it is called again every few seconds.</summary>
    /// <param name="share">Is told how far it is, from 0 to 1, by one that takes long.</param>
    Task<SetupFinding> Look(Action<double> share);

    /// <summary>What a person can do about it or choose, at the end of its line.</summary>
    void Draw(PanelUi ui) { }
}

/// <param name="Says">What was found, or what is missing and what for, in a short sentence.</param>
public sealed record SetupFinding(string Says, bool IsGood = true);

/// <summary>On any class of the plugin: a kind of game that a person may want to make first. The page of the first start offers them, each with the row's title and tip.
/// <code>[GameKind("kind-2d", "2d platformer top-down", Layout = "first-2d", Picture = "pictures/kind-2d.png", Order = 1)]</code></summary>
/// <param name="starters">The ids of the starters that come first on the start page then, with a space between each.</param>
[AttributeUsage(AttributeTargets.Class, Inherited = false, AllowMultiple = true)]
public sealed class GameKindAttribute(string id, string starters) : RowAttribute(id)
{
    /// <summary>The setting that holds the whole id of the one that was chosen.</summary>
    public const string Setting = "fluxion.project.kind";

    public string Starters { get; } = starters;
    /// <summary>The arrangement of panels that a project opens in which has none of its own yet: the id of a <see cref="Workbench.LayoutAttribute"/>.</summary>
    public string? Layout { get; set; }
    /// <summary>A path beside the card.</summary>
    public string? Picture { get; set; }
}
