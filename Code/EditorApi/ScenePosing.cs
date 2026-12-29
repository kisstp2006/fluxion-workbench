// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.Editor.Api;

/// <summary>Has a scene be seen otherwise than its text says, as at a time of an animation (<see cref="ISceneDocument.PoseWith"/>). The text is never touched by it: before
/// the world follows the text, and before what is in the world is written into one, the pose is put back.</summary>
/// <remarks>While it is asked something, it may ask the scene for its world and for things in it, and is not to change its text.</remarks>
public interface IScenePoser
{
    /// <summary>Lays the pose over the world, which is as the text has it. What is to be put back is kept anew each time.</summary>
    /// <remarks>The world of a scene that is worked on knows no parts of the game's own code: a pose passes those over (<see cref="Fluxion.Core.Scenes.SceneParts.Has"/>).</remarks>
    /// <param name="isOther">Things may have come, gone or been made anew since the last time: they are found by their UUIDs again. Else those that were there still are.</param>
    void Put(ISceneDocument scene, bool isOther);

    /// <summary>Gives the world back exactly what the last <see cref="Put"/> found there. It is asked once for each of those, also as the world goes. A part's text
    /// says nothing of what holds its default (<see cref="Fluxion.Core.Scenes.SceneParts.Get"/>): who keeps that puts the defaults back too.</summary>
    void PutBack(ISceneDocument scene);

    /// <summary>What a field is in the pose, as a scene has it; null for one that the pose leaves alone. It is asked for thousands of things at once.</summary>
    /// <param name="path">That of a field, <c>SpotLight3D/intensity</c>; of a whole part, <c>SpotLight3D</c>, an object of those of its fields that the pose has.</param>
    string? ValueOf(Guid thing, string path);

    /// <summary>What a person is told who would change something that has its value from the pose: it stays as it is meanwhile.</summary>
    string WhyItStays { get; }
}

/// <summary>Is given what a person changes in a scene, in place of the scene's text, as while that is recorded (<see cref="ISceneDocument.TakeEdits"/>).</summary>
public interface ISceneEditTaker
{
    /// <summary>Begins a change in place of the scene's own.</summary>
    /// <param name="name">What the step is called.</param>
    /// <param name="ofScene">Gives the scene's own change, for all that is not taken, also in the midst of it. It is begun when it is first asked for, and is the same one each
    /// time. Whoever asks for it commits it, or it leaves nothing.</param>
    /// <returns>Null to let this one go to the scene.</returns>
    ISceneEdit? Edit(ISceneDocument scene, string name, Func<ISceneEdit> ofScene);

    /// <summary>Where the steps of what was taken go. They are taken back in a row with those of the scene. A document is saved with the scene too.</summary>
    ISteps Steps { get; }
}

/// <summary>What is seen of what a document says, where something poses it.</summary>
public static class SeenValues
{
    /// <summary>A field or a whole part as it is seen: what is said of it, with what a pose has in the place of that.</summary>
    /// <param name="said">What is said of it, of a part an object of its fields.</param>
    [return: System.Diagnostics.CodeAnalysis.NotNullIfNotNull(nameof(said))]
    public static string? SeenOf(this IFieldOwner owner, Guid thing, string path, string? said)
    {
        if (owner.Shown(thing, path) is not { } shown) return said;
        if (SceneJson.Read(said) is not System.Text.Json.Nodes.JsonObject all || SceneJson.Read(shown) is not System.Text.Json.Nodes.JsonObject posed) return shown;
        foreach (var (field, value) in posed) all[field] = value?.DeepClone();
        return SceneJson.Of(all);
    }
}
