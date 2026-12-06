// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.AI.Players;
using DK2.Core;
using DK2.Simulation.Players;

namespace DK2.AI.Tests.Players;

/// <summary>What the player is told (owner, 2026-11-18; schema 11): the briefing once, each Mentor line once, in the thoughts.</summary>
public partial class CampaignPlayerTests
{
    [Fact]
    public void TheBriefingAndEachMentorLineAreHeardOnce()
    {
        var briefing = new PlayerBriefing("Besieged", "Sweetwater", "Assault the Castle", ["Capture and convert"]);
        PlayerSpeech first = new PlayerSpeech(new GameTick(0), 13, "Lord Ironhelm's Castle is under attack"), second = new PlayerSpeech(new GameTick(270), 22, null);
        CampaignPlayer player = Player();
        string? Heard(PlayerDecision decision)
        {
            return decision.Thoughts.SingleOrDefault(t => t.Routine == "listen").Note;
        }

        string? opening = Heard(player.Decide(Observe(1, briefing: briefing, speeches: [first])));
        Assert.Contains("briefing: Besieged (Sweetwater); objective: Assault the Castle; also: Capture and convert", opening);
        Assert.Contains("mentor line 13 at tick 0: Lord Ironhelm's Castle is under attack", opening);
        // Nothing new: nothing heard.
        Assert.Null(Heard(player.Decide(Observe(2, briefing: briefing, speeches: [first]))));
        // A new line, without its text.
        Assert.Equal("mentor line 22 at tick 270: (no text)", Heard(player.Decide(Observe(3, briefing: briefing, speeches: [first, second]))));
    }
}
