// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Fluxion.Core.Threading;

namespace Fluxion.Editor.Api;

/// <summary>A part as thousands of things have it, for the <see cref="FieldRow"/>s of its fields: each thing is gone over once, and what a
/// field is on them all is known from then on.</summary>
public sealed class PartOnMany
{
    private static readonly JsonReaderOptions Reading = new() { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip };
    /// <summary>So many are gone over before others may have their turn (<see cref="WorkInTurns"/>).</summary>
    private const int InOneTurn = 64;

    /// <summary>A field that some of them have.</summary>
    private sealed class Member(byte[] name, string first)
    {
        public readonly byte[] Name = name;
        public readonly string Text = Encoding.UTF8.GetString(name);
        /// <summary>The first value that was found, as it is written.</summary>
        public readonly string First = first;
        public readonly byte[] FirstBytes = Encoding.UTF8.GetBytes(first);
        public int Count = 1, LastSeen;
        public bool IsMixed;
        /// <summary>The first of the things has it not.</summary>
        public bool IsLate;
    }

    private readonly IFieldOwner _owner;
    private readonly string _holder;
    /// <summary>In the order they were found; null where the things have to be asked one by one.</summary>
    private readonly List<Member>? _members;

    /// <param name="holder">The path of the part: <c>SpotLight3D</c>, <c>scripts/0</c>.</param>
    /// <param name="tellsAll">What a thing has in the part tells what is below that too, as a file says itself what it goes on from: two that have the
    /// same are the same in every field.</param>
    public PartOnMany(IFieldOwner owner, IReadOnlyList<Guid> things, string holder, bool tellsAll = false)
    {
        (_owner, _holder) = (owner, holder);
        if (things.Count < 2)
        {
            Unlike = things;
            return;
        }
        var (unlike, texts, met) = (new List<Guid>(), new List<string>(), new HashSet<string>());
        var isPlain = true;
        for (var index = 0; index < things.Count; index++)
        {
            if (index % InOneTurn == 0) WorkInTurns.MayPause();
            var own = owner.Json(things[index], holder);
            var isBelow = owner.Below(things[index], holder) is not null;
            isPlain &= own is not null && !isBelow;
            if ((own is null || met.Add(own)) | index == 0 || isBelow && !tellsAll)
            {
                unlike.Add(things[index]);
                if (isPlain) texts.Add(own!);
            }
        }
        Unlike = unlike;
        if (isPlain) _members = Read(texts);
    }

    /// <summary>The first of the things, and each after it whose whole part is written otherwise than that of all before: what a field is on
    /// them it is on all. Of ten thousand like things that is one. Of what is from the file of an instance each is asked.</summary>
    public IReadOnlyList<Guid> Unlike { get; }

    /// <summary>The names of all that the things have in the part, and the first value of each.</summary>
    public IEnumerable<(string Name, string Json)> Written() => _members is { } known ? known.Select(member => (member.Text, member.First))
        : Unlike.SelectMany(thing => new[] { _owner.Json(thing, _holder), _owner.Below(thing, _holder) }).OfType<string>().Distinct().SelectMany(NamesIn).DistinctBy(member => member.Name);

    private static IEnumerable<(string Name, string Json)> NamesIn(string json) => Read([json])?.Select(member => (member.Text, member.First)) ?? [];

    /// <summary>What a field of one key is on all of them; null where they have to be asked one by one.</summary>
    /// <param name="standard">What it is where nothing is written.</param>
    internal FieldValue? ValueOf(string key, string? standard)
    {
        if (_members is null || key.AsSpan().ContainsAny('/', '~')) return null;
        if (_members.Find(member => member.Text == key) is not { } found) return new(standard, false, false);
        var (isOnAll, isOnFirst) = (found.Count == Unlike.Count, !found.IsLate);
        return new(isOnFirst ? found.First : standard, found.IsMixed || !isOnAll && !FieldRow.Same(found.First, standard), true);
    }

    /// <summary>Whether any of them has one of these keys; null where that is not known.</summary>
    internal bool? HasAny(ReadOnlySpan<string> keys)
    {
        if (_members is null) return null;
        foreach (var member in _members)
            if (keys.Contains(member.Text)) return true;
        return false;
    }

    /// <returns>Null where one of them is no object, or has a key twice.</returns>
    private static List<Member>? Read(List<string> texts)
    {
        var members = new List<Member>();
        var bytes = new byte[256];
        for (var index = 0; index < texts.Count; index++)
        {
            if (index % InOneTurn == 0) WorkInTurns.MayPause();
            var text = texts[index];
            if (Encoding.UTF8.GetMaxByteCount(text.Length) is var most && most > bytes.Length) bytes = new byte[most];
            if (!Read(bytes.AsSpan(0, Encoding.UTF8.GetBytes(text, bytes)), index, members)) return null;
        }
        return members;
    }

    private static bool Read(ReadOnlySpan<byte> text, int index, List<Member> members)
    {
        var json = new Utf8JsonReader(text, Reading);
        if (!json.Read() || json.TokenType != JsonTokenType.StartObject) return false;
        // They mostly stand in the same order.
        for (var expected = 0; json.Read() && json.TokenType == JsonTokenType.PropertyName; expected++)
        {
            if (json.ValueIsEscaped) return false;
            var name = json.ValueSpan;
            var at = expected < members.Count && name.SequenceEqual(members[expected].Name) ? expected : IndexOf(members, name);
            json.Read();
            var start = (int)json.TokenStartIndex;
            json.Skip();
            var value = text[start..(int)json.BytesConsumed];
            if (at < 0) members.Add(new(name.ToArray(), Encoding.UTF8.GetString(value)) { LastSeen = index, IsLate = index > 0 });
            else
            {
                var member = members[at];
                if (member.LastSeen == index) return false;
                (member.LastSeen, member.Count, expected) = (index, member.Count + 1, at);
                if (!member.IsMixed && !value.SequenceEqual(member.FirstBytes)) member.IsMixed = !FieldRow.Same(member.First, Encoding.UTF8.GetString(value));
            }
        }
        return true;
    }

    private static int IndexOf(List<Member> members, ReadOnlySpan<byte> name)
    {
        for (var at = 0; at < members.Count; at++)
            if (name.SequenceEqual(members[at].Name)) return at;
        return -1;
    }
}
