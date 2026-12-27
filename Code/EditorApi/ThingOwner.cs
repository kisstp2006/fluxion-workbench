// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.SceneText;

namespace Fluxion.Editor.Api;

/// <summary>What has whole things, each with its components and scripts: a scene, or the game that runs. Whoever shows and changes what a thing has does it for both.</summary>
public interface IThingOwner : IFieldOwner
{
    /// <summary>The whole of a thing, as if a scene had all of it written: of an instance and of what is inside one also what its own file gives,
    /// with the scene's changes done in it. Null where the thing is not there.</summary>
    SceneEntity? TextOf(Guid thing);

    /// <summary>The components and scripts of a thing, in their order: for an instance and what is inside one also those that its own file gives.</summary>
    IReadOnlyList<PartOf> PartsOf(Guid thing) => PartOf.In(TextOf(thing));

    /// <summary>Whether the scripts of a thing go by their places, <c>scripts/0</c>, as in a list that is written; else each goes by its type (<see cref="PartOf.ByType"/>).</summary>
    bool HasScriptPlaces(Guid thing) => false;
}
