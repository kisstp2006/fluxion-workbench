// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text.Json;
using Fluxion.Play;

namespace Fluxion.Editor.Api;

/// <summary>What a running game is told and asked of one matter, as of its animators, and what it says of that.</summary>
public interface IGameTalk
{
    /// <summary>Hears what the game says, from any thread; null hears it no more.</summary>
    void Hear(Action<JsonElement>? by);
    void Say(Action<Utf8JsonWriter> members);
}

/// <summary>The talk on one of a game's channels. <code>new LiveTalk(game.Live, "fluxion.animator")</code></summary>
public sealed class LiveTalk(LiveGame game, string channel) : IGameTalk
{
    public void Hear(Action<JsonElement>? by) => game.On(channel, by);
    public void Say(Action<Utf8JsonWriter> members) => game.Send(channel, members);
}
