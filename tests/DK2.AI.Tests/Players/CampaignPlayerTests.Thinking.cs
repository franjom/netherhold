// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.AI.Players;
using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Players;

namespace DK2.AI.Tests.Players;

/// <summary>Each decision carries the player's own account: every routine's verdict and the numbers it read
/// (economy and assault plan, T0). Diagnostics only: the actions do not depend on them.</summary>
public partial class CampaignPlayerTests
{
    [Fact]
    public void EveryRoutineThatRanLeavesAVerdictInOrder()
    {
        PlayerDecision decision = Player().Decide(Observe());
        List<string> expected = ["hand", "mining", "room", "trap", "door place", "door", "imp", "bridge", "strike", "capture", "torture", "bank", "reach", "possess", "assault", "mining workers", "gold survey", "work", "pit", "scout", "special", "dig"];
        var strategy = new PlayerStrategy();
        if (strategy.ReadMapHints || strategy.FrontierScouting)
        {
            expected.Insert(expected.IndexOf("reach"), "scout");
        }
        Assert.Equal(expected, decision.Thoughts.Select(t => t.Routine));
        PlayerThought room = decision.Thoughts.Single(t => t.Routine == "room");
        Assert.True(room.Acted);
        Assert.Contains("build Treasury 3x3 at", room.Note);
        Assert.False(decision.Thoughts.Single(t => t.Routine == "hand").Acted);
        Assert.Equal("no attack to answer", decision.Thoughts.Single(t => t.Routine == "hand").Note);
    }

    [Fact]
    public void ARoutineThatWaitsSaysWhy()
    {
        PlayerDecision decision = Player().Decide(Observe(gold: 449));
        PlayerThought room = decision.Thoughts.Single(t => t.Routine == "room");
        Assert.False(room.Acted);
        Assert.Equal("saving gold for Treasury, Lair (gold 449)", room.Note);
        PlayerThought dig = decision.Thoughts.Single(t => t.Routine == "dig");
        Assert.True(dig.Acted);
        Assert.StartsWith("mark ", dig.Note);
        Assert.Contains("(1 gold)", dig.Note);
    }

    [Fact]
    public void BeliefsCarryTheNumbersTheDecisionReadAndDoNotChangeTheActions()
    {
        PlayerDecision decision = Player().Decide(Observe(gold: 1234));
        Assert.Contains(new PlayerBelief("gold", 1234), decision.Beliefs);
        Assert.Contains(decision.Beliefs, b => b.Name == "fighters");
        Assert.Equal(Player().Decide(Observe(gold: 1234)).Actions, decision.Actions);
    }

    [Fact]
    public void ADecisionsAccountIsACopyTheNextDecisionCannotChange()
    {
        CampaignPlayer player = Player();
        PlayerDecision first = player.Decide(Observe(1));
        string[] before = [.. first.Thoughts.Select(t => t.Note)];
        player.Decide(Observe(2, gold: 0));
        Assert.Equal(before, first.Thoughts.Select(t => t.Note));
    }

    [Fact]
    public void TheAttackMovesToTheNextObjectiveOnceTheCurrentOneIsOwn()
    {
        // The objective (1,1) is unclaimed rock: the attack stays on it. Once the player owns it, the next one takes over.
        CampaignPlayer player = Player();
        player.Apply(player.Strategy with { AttackAt = new TilePos(1, 1), AttackThen = [new TilePos(5, 2), new TilePos(9, 9)] });
        PlayerDecision waiting = player.Decide(Observe());
        Assert.Equal(new TilePos(1, 1), player.Strategy.AttackAt);
        Assert.DoesNotContain(waiting.Thoughts, t => t.Routine == "objective");

        string[] taken = [.. Dungeon];
        taken[1] = "R.########R";
        PlayerDecision moved = player.Decide(Observe(2, map: taken));
        Assert.Equal(new TilePos(5, 2), player.Strategy.AttackAt);
        Assert.Equal([new TilePos(9, 9)], player.Strategy.AttackThen);
        Assert.Equal("took (1,1): the attack moves on to (5,2)", moved.Thoughts.Single(t => t.Routine == "objective").Note);
        // (5,2) is own floor already: one step a decision, so the next decision moves on to the last.
        player.Decide(Observe(3, map: taken));
        Assert.Equal((new TilePos(9, 9), 0), (player.Strategy.AttackAt, player.Strategy.AttackThen.Count));
    }
}
