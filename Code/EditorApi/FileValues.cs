// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Plugins.Kernel;
using Fluxion.Workbench;
using Fluxion.Plugins.Scripting;
using Fluxion.SceneText;
using Fluxion.Workbench.Interface;

namespace Fluxion.Editor.Api;

/// <summary>The files whose values the code describes (<see cref="CodeDescription.Assets"/>), as materials: shown and changed as the fields of a scene
/// are, saved or not. The engine is given what a person changes at once. Service.
/// <code>
/// foreach (var row in files.RowsOf([files.KeyOf("Assets/Brick.mat3d")])) lines.Draw(ui, row);
/// </code></summary>
public interface IFileValues
{
    /// <summary>What the code says of files like this one, by its ending; null where it says nothing of them.</summary>
    AssetDescription? KindOf(string path);

    /// <summary>What a file goes by among the <see cref="FieldRow.Entities"/> of its rows.</summary>
    /// <param name="path">From the project's folder, or whole.</param>
    Guid KeyOf(string path);
    /// <summary>The file from the project's folder; null for one that is gone.</summary>
    string? PathOf(Guid file);

    /// <summary>What a file says by now, saved or not; null for one that is not there or cannot be read.</summary>
    JsonText? TextOf(Guid file);
    /// <summary>What a file goes on from, the nearest first: files, and parts of files as a material of a model is one.</summary>
    IReadOnlyList<ValueBase> BasesOf(Guid file);

    /// <summary>What counts for a file at a path within it, <c>toon/shade_color</c>: what it says itself, or the nearest that it goes on from; null where
    /// nobody says one, and the code's own counts.</summary>
    string? ValueOf(Guid file, string path);

    /// <summary>The fields of files of one kind in the order of the code. One that holds others gives them as its <see cref="FieldRow.Inner"/>, also where the
    /// code knows them only as a list of names (<see cref="IInnerFields"/>).</summary>
    IReadOnlyList<FieldRow> RowsOf(IReadOnlyList<Guid> files);

    /// <summary>The steps and the unsaved values of a file. It is among the open documents from its first change on.</summary>
    IDocument DocumentOf(Guid file);

    /// <summary>Makes values that are in no file, to try something with: they are shown, changed and given to the engine as those of a file are, and nobody is asked to
    /// save them. They are gone with what this gives, and with the project.</summary>
    /// <param name="ending">Of the files that they are like, <c>.mat3d</c>.</param>
    /// <param name="text">What such a file would say.</param>
    ITriedValues Try(string ending, string text) => throw new NotSupportedException();

    /// <summary>Gives the engine at once what is not saved, for whoever is about to load a file; else it is given it once a frame.</summary>
    void ShowNow() { }

    /// <summary>Values are others, of these files or of what they go on from: rows are to be made again. Null where it may be all.</summary>
    event Action<IReadOnlyCollection<Guid>?>? Changed;
}

/// <summary>Values that are in no file (<see cref="IFileValues.Try"/>).</summary>
public interface ITriedValues : IDisposable
{
    /// <summary>What they go by, as a file does.</summary>
    Guid File { get; }
    ISteps Steps { get; }
}

/// <summary>What a file goes on from.</summary>
/// <param name="Path">From the project's folder, with a <c>#</c> before the name of a part.</param>
/// <param name="File">What the file goes by; null for a part of one, which is read and never written.</param>
public readonly record struct ValueBase(string Path, Guid? File);

/// <summary>On an <see cref="IInnerFields"/>: tells the fields within a value that the code knows only as a list of names, as those of the shader that a
/// material has.
/// <code>[InnerFields("shader", "shader_values", NamedBy = "shader")]</code>
/// The words of the row's tip say what it is to a file that names none.</summary>
/// <param name="field">The key of that value.</param>
public sealed class InnerFieldsAttribute(string id, string field) : RowAttribute(id)
{
    public string Field { get; } = field;
    /// <summary>The key of the field that names the file they come from. While it is empty, such a file can be chosen or made where they would stand.</summary>
    public string? NamedBy { get; set; }
}

/// <summary>Tells the fields within a value of a file.</summary>
public interface IInnerFields
{
    /// <summary>Those that this file's value has a place for; the same list as long as they are the same. Null where nobody knows yet.</summary>
    IReadOnlyList<FieldDescription>? Of(IFileValues values, Guid file);
    /// <summary>They are others for some files.</summary>
    event Action? Changed;
}

/// <summary>On a <see cref="FileStage"/>: what the page of a file shows in its middle, as a ball for a material. Without one it has the fields alone.
/// <code>[FileStage("surface", "material3d picturepass", Needs = "Renderer3D")]</code></summary>
/// <param name="kinds">The kinds of files (<see cref="AssetDescription.Kind"/>), with a space between each.</param>
public sealed class FileStageAttribute(string id, string kinds) : RowAttribute(id)
{
    public string Kinds { get; } = kinds;
    /// <summary>The plugin of the engine that draws it. Of the stages for a kind the first counts whose plugin the project uses, and where it uses that of
    /// none the first, which can say so.</summary>
    public string? Needs { get; set; }
}

/// <summary>The middle of the page of a file. Each page has its own.</summary>
public abstract class FileStage : IDisposable
{
    /// <param name="file">What it goes by in <see cref="IFileValues"/>.</param>
    public abstract void Draw(PanelUi ui, Guid file);
    /// <summary>A few words at the right end of the page's bar: "3 pictures · 1 shader". Null for none.</summary>
    public virtual string? About(Guid file) => null;
    /// <summary>What hands do there, as <see cref="Workbench.Panel.Hints"/>.</summary>
    public virtual IReadOnlyList<(string Keys, string Does)> Hints => [];
    /// <summary>Told of the pointer and the keys first, as <see cref="Workbench.Panel.Handle"/> is.</summary>
    /// <returns>Whether that was all it was for.</returns>
    public virtual bool Handle(in Workbench.PanelInput input) => false;
    /// <summary>After so many seconds its picture goes on by itself, by <see cref="DrawPicture"/>; for ever while it is at rest.</summary>
    public virtual double PictureWaits => double.PositiveInfinity;
    /// <summary>Goes on with a picture that has a texture of its own, while the window around it stays as it was.</summary>
    public virtual void DrawPicture() { }
    /// <summary>What is seen is not all of it yet, as while a shader is still being compiled.</summary>
    public virtual bool IsMakingReady => false;
    /// <summary>It stands beside something else and has little room: its bar shows only what is needed most, and the rest behind one button.</summary>
    public bool IsNarrow { get; set; }
    public virtual void Dispose() { }
}

/// <summary>The stages for the files that a page shows, each made when it is shown first.</summary>
public sealed class FileStages(IEditorContext editor, IEngine? engine = null) : IDisposable
{
    private readonly RowObjects<FileStageAttribute, FileStage> _stages = new(editor);

    /// <summary>The one for a kind of files (<see cref="AssetDescription.Kind"/>); null where nobody has one, or it was left out for its faults.</summary>
    public FileStage? For(string kind)
    {
        var rows = editor.Rows<FileStageAttribute>().Where(row => row.Text("kinds")?.Split(' ').Contains(kind) == true).OrderBy(static row => row.Order).ToArray();
        var fitting = rows.FirstOrDefault(row => row.Text("needs") is not { } needed || engine?.Application?.Plugins.IsEnabled(needed) == true) ?? rows.FirstOrDefault();
        return fitting is not null && _stages.Of(fitting) is { } stage && !PluginCalls.IsLeftOut(stage) ? stage : null;
    }

    public void Dispose() => _stages.Dispose();
}
