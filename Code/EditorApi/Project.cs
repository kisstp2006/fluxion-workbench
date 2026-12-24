// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Assets;
using Fluxion.Core.Project;
using Fluxion.Plugins.Scripting;
using Fluxion.Workbench.Interface;

namespace Fluxion.Editor.Api;

/// <summary>The project that is open. Service.</summary>
public interface IProject
{
    bool IsOpen { get; }
    /// <summary>The folder with <c>project.fluxion</c> in it, whole; empty while none is open.</summary>
    string Folder { get; }
    /// <summary>Its settings and plugins, to be read.</summary>
    ProjectFile File { get; }
    /// <summary>Where the editor keeps what is its own for this project and this computer, outside of the project.</summary>
    string OwnFolder { get; }

    /// <summary>Opens a project in place of this one, after asking what to do with what is not saved.</summary>
    /// <returns>False where the person thought better of it, or it is no project, which they are told. It is done at once where
    /// there is nothing to ask.</returns>
    Task<bool> Open(string folder);
    /// <summary>Closes it and goes back to the start page, after the same question.</summary>
    Task<bool> Close();

    /// <summary>Another one was opened, or none is.</summary>
    event Action? Changed;
}

/// <summary>What the project's code has: its components and scripts with their fields, without any of it being loaded. Service.</summary>
public interface ICode
{
    /// <summary>The last good description; null before there is one.</summary>
    CodeDescription? Description { get; }
    /// <summary>It is being compiled and described just now.</summary>
    bool IsWorking { get; }
    /// <summary>A component or script by the name a scene gives it, by a former name too; null where the code has none.</summary>
    PartDescription? Find(string part);
    event Action? Changed;
}

/// <summary>A file of the project that others can point at, or a part of one, as a mesh in a model.</summary>
/// <param name="Kind">What it is, by the name of its kind: <c>picture</c>, <c>model</c>, <c>scene</c>.</param>
/// <param name="Path">From the project's folder, with <c>/</c>.</param>
/// <param name="Part">Its name inside its file; null for the file itself.</param>
public sealed record AssetEntry(AssetId Id, string Kind, string Path, string? Part = null)
{
    public string Name => Part ?? System.IO.Path.GetFileNameWithoutExtension(Path);
}

/// <summary>The project's files by their UUIDs. Service.</summary>
public interface IAssets
{
    AssetDatabase Database { get; }
    IReadOnlyList<AssetEntry> All { get; }
    AssetEntry? Find(AssetId id);
    AssetEntry? Find(string path);

    /// <summary>Whether a field that wants this type takes that asset.</summary>
    /// <param name="type">A field's <see cref="FieldDescription.Of"/>.</param>
    bool Fits(AssetEntry asset, string type);

    /// <summary>A small picture of it. One that is not made yet is <see cref="PictureId.IsNone"/>, and <see cref="Changed"/> is
    /// raised when it is.</summary>
    PictureId PictureOf(AssetId id);

    /// <summary>Files came, went or have other contents: which, or null where it may be all.</summary>
    event Action<IReadOnlyCollection<AssetId>?>? Changed;
}

/// <summary>On any class of the plugin, or on a card: a kind of asset.</summary>
/// <param name="endings">The files' endings with a space between each: <c>.png .jpg .webp</c>.</param>
[AttributeUsage(AttributeTargets.Class, Inherited = false, AllowMultiple = true)]
public sealed class AssetKindAttribute(string id, string endings) : Plugins.Kernel.RowAttribute(id)
{
    public string Endings { get; } = endings;
    /// <summary>The types of fields that take it, with a space between each, by their full names in code.</summary>
    public string? Types { get; set; }
    /// <summary>The name of the theme's colour that it is marked with, beside its icon.</summary>
    public string? Color { get; set; }
}

/// <summary>On a class that is an <see cref="IThumbnail"/>: makes the small pictures of a kind of asset.</summary>
public sealed class ThumbnailAttribute(string assetKind) : Plugins.Kernel.RowAttribute("")
{
    public string AssetKind { get; } = assetKind;
}

public interface IThumbnail
{
    /// <summary>Its picture as pixels, red, green, blue and alpha with a byte each; not called on the window's thread.</summary>
    Task<(byte[] Pixels, int Width, int Height)?> Make(AssetEntry asset, string file, int size, CancellationToken cancelled);
}

/// <summary>The engine with the open project's plugins and none of its code, which draws with the window's device: what still
/// worlds, resources and renderers of views are made by. Service.</summary>
public interface IEngine
{
    /// <summary>Null while no project is open, or while its plugins cannot be started; the person is told why. It is another one
    /// after another project was opened: let go of all that was made with the old one when <see cref="Leaving"/> is raised.</summary>
    Fluxion.Core.Application.GameApplication? Application { get; }

    /// <summary>The engine's own folder, with its tools and templates; null where it is not on this computer, and then nothing can
    /// be compiled or played.</summary>
    string? Folder { get; }
    /// <summary>Its tool <c>fluxion.dll</c>, which is run by <c>dotnet</c>; null where it is not there.</summary>
    string? Tool { get; }

    /// <summary>The application is about to be disposed, and all worlds, renderers and pictures made with it before it.</summary>
    event Action? Leaving;
    event Action? Changed;
}
