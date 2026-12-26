// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Assets;
using Fluxion.Plugins.Kernel;

namespace Fluxion.Editor.Api;

/// <summary>The person's own editor for code and other text, which they choose in the settings. Service.</summary>
public interface ICodeEditor
{
    /// <summary>Shows a file at a line: on its page here where it has one that can (<see cref="IDocumentKind.ShowsPlacesIn"/>), else in the person's editor for
    /// code. Where there is no such editor the system opens it, and what fails is told.</summary>
    void Open(TextPlace place);

    /// <summary>The same always in the person's own editor, for a button that says so.</summary>
    void OpenOutside(TextPlace place) => Open(place);

    /// <summary>Opens all of the project's code there, as its solution.</summary>
    void OpenSolution() { }
}

/// <summary>On any class of the plugin, or on a card: an editor for code that may be on the computer.
/// <code>[CodeEditor("rider", @"%ProgramFiles%\JetBrains\*\bin\rider64.exe", "--line {line} --column {column} {file}")]</code></summary>
/// <param name="programs">Where it may be, with <c>|</c> between: whole paths in which a folder may have <c>*</c>, or a name
/// alone, which is looked for where the system looks for programs.</param>
/// <param name="arguments">What it is started with. <c>{file}</c>, <c>{folder}</c> of the project, <c>{line}</c> and
/// <c>{column}</c> are put in, the first two in quotes.</param>
[AttributeUsage(AttributeTargets.Class, Inherited = false, AllowMultiple = true)]
public sealed class CodeEditorAttribute(string id, string programs, string arguments) : RowAttribute(id)
{
    public string Programs { get; } = programs;
    public string Arguments { get; } = arguments;
    /// <summary>What it is started with to open all of the project's code: <c>{solution}</c> is its solution, <c>{folder}</c> its folder, both
    /// put in in quotes. <c>{solution}</c> alone where it is left out.</summary>
    public string? Solution { get; set; }
}

/// <summary>What was chosen for a field that takes an asset.</summary>
/// <param name="Asset">Null for none.</param>
public readonly record struct AssetChoice(AssetEntry? Asset);

/// <summary>Lets a person choose an asset, in a window over the rest. Service.
/// <code>if (await picker.Ask(row.Title, field.Of, now) is { } choice) row.Set(…, "Another picture");</code></summary>
public interface IAssetPicker
{
    /// <param name="title">What it is for, as the name of the field.</param>
    /// <param name="type">Which assets fit: a field's <c>Of</c>, or kinds of files by their names, as <c>scene model</c>. All where it is null.</param>
    /// <param name="now">The one the field has.</param>
    /// <param name="mayBeNone">Whether nothing can be chosen too.</param>
    /// <param name="endings">The endings of files that fit, with a comma between each (<see cref="FieldHints.AssetFilter"/>); all where it is null.</param>
    /// <returns>Null where the person left it as it was.</returns>
    Task<AssetChoice?> Ask(string title, string? type, AssetId now = default, bool mayBeNone = true, string? endings = null);
}
