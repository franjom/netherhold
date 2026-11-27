// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Harness;
using DK2.Simulation;
using DK2.Simulation.Players;

namespace DK2.Behavior.Tests;

/// <summary>What the controlled player hears (schema 11): the scripted Mentor lines addressed to it, each once, its line the
/// Speech request's value minus one as the subtitles read it.</summary>
public sealed class PlayerSpeechTests
{
    private static readonly PlayerId Me = new PlayerId(3), Other = new PlayerId(4);

    private static SimEvent Request(long tick, ScriptedViewKind kind, PlayerId player, int value)
    {
        return new SimEvent(new GameTick(tick), "TriggerExecutor", "scripted_view", "")
        {
            ScriptedView = new ScriptedViewRequest(kind, player, value, default, false),
        };
    }

    [Fact]
    public void OnlyThePlayersOwnSpeechesAreHeardEachOnceAsTheirSubtitleLine()
    {
        string? Line(int line)
        {
            return line == 13 ? "Lord Ironhelm's Castle is under attack" : null;
        }

        var events = new List<SimEvent>
        {
            Request(0, ScriptedViewKind.Speech, Me, 14),
            Request(0, ScriptedViewKind.Speech, Other, 5),          // another keeper's: not heard
            Request(1, ScriptedViewKind.MentorSpeech, Me, 300),     // a countdown sound, no subtitle: not a line
        };
        int read = 0;
        List<PlayerSpeech> first = PlayerRunCoordinator.SpeechesFor(events, ref read, Me, Line);
        Assert.Equal([new PlayerSpeech(new GameTick(0), 13, "Lord Ironhelm's Castle is under attack")], first);
        Assert.Equal(3, read);

        // Nothing new: nothing heard again. Then one more line, past the end of the table.
        Assert.Empty(PlayerRunCoordinator.SpeechesFor(events, ref read, Me, Line));
        events.Add(Request(270, ScriptedViewKind.Speech, Me, 23));
        Assert.Equal([new PlayerSpeech(new GameTick(270), 22, null)], PlayerRunCoordinator.SpeechesFor(events, ref read, Me, Line));
    }
}
