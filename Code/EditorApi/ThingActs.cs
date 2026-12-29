// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Plugins.Kernel;
using Fluxion.SceneText;

namespace Fluxion.Editor.Api;

/// <summary>What is done to things of a scene from more than one panel, as from the tree and the inspector: by one piece of code, under one name in the
/// history.
/// <code>ThingActs.Rename(scene, words.StepOf(ThingActs.Renaming, scene, [thing]), thing, "Door");</code></summary>
public static class ThingActs
{
    /// <summary>The words of a step, as <see cref="StepOf"/> takes them.</summary>
    public const string Renaming = "fluxion.thing.rename", Hiding = "fluxion.thing.hide", Locking = "fluxion.thing.lock", Unlocking = "fluxion.thing.unlock";

    /// <summary>What a step on things is called: with the name of one, from the word <c>act.step</c>, or how many they are, from <c>act.steps</c>.</summary>
    public static string StepOf(this Words words, string act, ISceneDocument scene, IReadOnlyList<Guid> things) => things.Count == 1
        ? words.Say(act + ".step", ("name", scene.NameOf(things[0]) ?? words["fluxion.thing.nameless"])) : words.Say(act + ".steps", ("count", things.Count));

    /// <summary>Gives a thing another name, or none for an empty one. The same name again is no step.</summary>
    public static void Rename(ISceneDocument scene, string stepName, Guid thing, string name)
    {
        if ((scene.NameOf(thing) ?? "") == name || !scene.IsThere(thing)) return;
        using var edit = scene.Edit(stepName);
        if (name.Length == 0) edit.Remove(thing, "name");
        else edit.Set(thing, "name", SceneJson.Text(name));
        edit.Commit();
    }

    /// <summary>Switches things off, or on again when all of them are off.</summary>
    /// <param name="on">Which of both, where that is not to be found out.</param>
    /// <returns>Why one stays as it is, for people: something else says what it is just now. Nothing is done then.</returns>
    public static string? Switch(ISceneDocument scene, string stepName, IReadOnlyList<Guid> things, bool? on = null)
    {
        var there = things.Where(scene.IsThere).ToArray();
        if (there.Length == 0) return null;
        if (there.Select(thing => ((IFieldOwner)scene).WhyItStays(thing, "enabled")).FirstOrDefault(static why => why is not null) is { } stays) return stays;
        var isOn = on ?? !there.Any(scene.IsSeenOn);
        using var edit = scene.Edit(stepName);
        foreach (var thing in there) edit.Switch(scene, thing, isOn);
        edit.Commit();
        return null;
    }

    /// <summary>Locks things, or lets them go when all of them are locked: a click in a view passes over what is locked.</summary>
    public static void Lock(ISceneDocument scene, Words words, IReadOnlyList<Guid> things)
    {
        var there = things.Where(scene.IsThere).ToArray();
        if (there.Length == 0) return;
        var isLocked = !there.All(scene.IsLocked);
        using var edit = scene.Edit(words.StepOf(isLocked ? Locking : Unlocking, scene, there));
        foreach (var thing in there) edit.Lock(scene, thing, isLocked);
        edit.Commit();
    }
}
