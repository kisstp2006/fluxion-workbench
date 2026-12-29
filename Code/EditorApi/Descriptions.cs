// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Plugins.Scripting;

namespace Fluxion.Editor.Api;

/// <summary>Compares what is told of scripts by what it says: a record alone takes two lists with the same in them for different ones.</summary>
public static class Descriptions
{
    /// <summary>Whether two tell the same of a part, so that nobody has to look at it again.</summary>
    public static bool AreSame(PartDescription one, PartDescription other)
    {
        ArgumentNullException.ThrowIfNull(one);
        ArgumentNullException.ThrowIfNull(other);
        // All that is no list is compared as the record does it, whatever else it gets one day.
        return ReferenceEquals(one, other)
            || one with { FormerNames = other.FormerNames, Fields = other.Fields, Hears = other.Hears, Raises = other.Raises, Sends = other.Sends, Answers = other.Answers } == other
            && one.FormerNames.SequenceEqual(other.FormerNames) && one.Hears.SequenceEqual(other.Hears) && AreAll(one.Fields, other.Fields, AreSame)
            && AreAll(one.Raises, other.Raises, static (one, other) => one.Name == other.Name && one.Gives.SequenceEqual(other.Gives))
            && AreAll(one.Sends, other.Sends, static (one, other) => one with { Fields = other.Fields } == other && AreAll(one.Fields, other.Fields, AreSame))
            && AreAll(one.Answers, other.Answers, static (one, other) => one with { Parameters = other.Parameters } == other && AreAll(one.Parameters, other.Parameters, AreSame));
    }

    private static bool AreSame(FieldDescription one, FieldDescription other) =>
        one with { Choices = other.Choices, Hints = other.Hints, FormerNames = other.FormerNames, Fields = other.Fields, Item = other.Item } == other
        && one.FormerNames.SequenceEqual(other.FormerNames) && AreAll(one.Fields, other.Fields, AreSame)
        && (one.Item is null || other.Item is null ? one.Item == other.Item : AreSame(one.Item, other.Item))
        && one.Hints.Count == other.Hints.Count && one.Hints.All(hint => other.Hints.GetValueOrDefault(hint.Key) == hint.Value)
        && AreAll(one.Choices, other.Choices, static (one, other) => one with { FormerNames = other.FormerNames } == other && one.FormerNames.SequenceEqual(other.FormerNames));

    private static bool AreAll<T>(IReadOnlyList<T> ones, IReadOnlyList<T> others, Func<T, T, bool> areSame) => ones.Count == others.Count && !ones.Where((one, at) => !areSame(one, others[at])).Any();
}
