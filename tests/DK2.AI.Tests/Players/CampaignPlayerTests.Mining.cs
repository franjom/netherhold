// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.AI.Players;
using DK2.Core;
using DK2.Simulation.Players;

namespace DK2.AI.Tests.Players;

public partial class CampaignPlayerTests
{
    [Theory]
    [InlineData(10, 1000)]
    [InlineData(6, 6000)]
    [InlineData(10, 20000)]
    public void ReachableGoldGetsAFrontWithoutACostOrOpeningDeadline(int earthTiles, long tick)
    {
        string corridor = "RH." + new string('#', earthTiles) + "$R";
        string rock = new string('R', corridor.Length);
        var seam = new TilePos(corridor.Length - 2, 1);
        CampaignPlayer player = GoldPlanner();
        player.Apply(player.Strategy with { MaxOutstandingTags = 1, MinImps = 3 });

        PlayerDecision decision = player.Decide(Observe(map: [rock, corridor, rock], rooms: [],
            creatures: GoldWorkers(), tick: tick));

        Assert.Contains(new PlayerAction.TagArea(seam, seam), decision.Actions);
    }

    [Fact]
    public void ADepletedGoldFrontIsReplacedOnTheNextObservation()
    {
        string corridor = "R$#.H..##########$R";
        string rock = new string('R', corridor.Length);
        var replacement = new TilePos(corridor.Length - 2, 1);
        CampaignPlayer player = GoldPlanner();
        player.Apply(player.Strategy with { MaxOutstandingTags = 1, MinImps = 3 });
        player.Decide(Observe(map: [rock, corridor, rock], rooms: [], creatures: GoldWorkers(), tick: 1000));

        string exhausted = "R...H..##########$R";
        PlayerDecision decision = player.Decide(Observe(2, map: [rock, exhausted, rock], rooms: [],
            creatures: GoldWorkers(), tick: 1004));

        Assert.Contains(new PlayerAction.TagArea(replacement, replacement), decision.Actions);
    }

    [Fact]
    public void ABlockedGoldFrontIsReplacedOnTheNextObservation()
    {
        string corridor = "R$#.H..##########$R";
        string rock = new string('R', corridor.Length);
        var replacement = new TilePos(corridor.Length - 2, 1);
        CampaignPlayer player = GoldPlanner();
        player.Apply(player.Strategy with { MaxOutstandingTags = 1, MinImps = 3 });
        player.Decide(Observe(map: [rock, corridor, rock], rooms: [], creatures: GoldWorkers(), tick: 1000));

        string blocked = "R$R.H..##########$R";
        PlayerDecision decision = player.Decide(Observe(2, map: [rock, blocked, rock], rooms: [],
            creatures: GoldWorkers(), tick: 1004));

        Assert.Contains(new PlayerAction.TagArea(replacement, replacement), decision.Actions);
    }

    [Fact]
    public void BlindMiningDigsTowardUnknownEvenWhenOrdinaryMarksAreFull()
    {
        string[] map = ["RRxRRRRRR", "RH.#????R", "RRRRRRRRR"];
        CampaignPlayer player = GoldPlanner();
        player.Apply(player.Strategy with { MaxOutstandingTags = 1, MinImps = 3 });

        PlayerDecision decision = player.Decide(Observe(map: map, rooms: [], creatures: GoldWorkers(), tick: 1000));

        var survey = new TilePos(3, 1);
        Assert.Contains(new PlayerAction.TagArea(survey, survey), decision.Actions);
    }
    [Fact]
    public void LowReservesExpandFirstFieldMarksAndWorkersWhileHealthyCashFlowHoldsThem()
    {
        string[] initial = ["RRRRRRRRRRR", "RH.xxx###SR", "RRRRRRRRRRR"];
        string[] marked = ["RRRRRRRRRRR", "RH.xxxx##SR", "RRRRRRRRRRR"];
        PlayerCreatureSummary[] workers = [.. GoldWorkers().Select(worker => worker with { Tile = new TilePos(2, 1) })];
        CampaignPlayer healthy = GoldPlanner();
        CampaignPlayer pressured = GoldPlanner();
        CampaignPlayer[] players = [healthy, pressured];
        var firstApproach = new TilePos(6, 1);
        foreach (CampaignPlayer player in players)
        {
            player.Apply(player.Strategy with { CreateImps = 1, MinImps = workers.Length, MaxOutstandingTags = 1, GoldBudget = 1 });
            PlayerDecision opening = player.Decide(Observe(map: initial, rooms: [], creatures: workers,
                tick: 1000, gold: 10_000, wageBill: 100));
            Assert.Contains(new PlayerAction.TagArea(firstApproach, firstApproach), opening.Actions);
        }

        PlayerDecision comfortable = healthy.Decide(Observe(2, map: marked, rooms: [], creatures: workers,
            tick: 1004, gold: 11_000, wageBill: 100, mana: 100_000, income: 1000, impCost: 1500));
        PlayerDecision shortOfReserve = pressured.Decide(Observe(2, map: marked, rooms: [], creatures: workers,
            tick: 1004, gold: 100, wageBill: 100, mana: 100_000, income: 1000, impCost: 1500));
        var nextApproach = new TilePos(7, 1);

        Assert.DoesNotContain(new PlayerAction.TagArea(nextApproach, nextApproach), comfortable.Actions);
        Assert.DoesNotContain(comfortable.Actions, action => action is PlayerAction.CreateImpAt);
        Assert.Contains(new PlayerAction.TagArea(nextApproach, nextApproach), shortOfReserve.Actions);
        Assert.Contains(new PlayerAction.CreateImpAt(new TilePos(2, 1)), shortOfReserve.Actions);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AStationaryWorkerAndUnchangedMarksDoNotKeepAStalledGoldFrontForever(bool adjacentGold)
    {
        string[] initial = ["RRRRRRRRRRRRR", "R$x.H..####$R", "RRRRRRRRRRRRR"];
        string[] marked = ["RRRRRRRRRRRRR", "RSx.H..####$R", "RRRRRRRRRRRRR"];
        if (adjacentGold)
        {
            initial[2] = "R$RRRRRRRRRRR";
            marked[2] = "R$RRRRRRRRRRR";
        }
        PlayerCreatureSummary[] workers = [GoldWorkers()[0] with { Tile = new TilePos(3, 1) }];
        CampaignPlayer player = GoldPlanner();
        player.Apply(player.Strategy with { MaxOutstandingTags = 1, MinImps = workers.Length });
        var first = new TilePos(1, 1);
        PlayerDecision opening = player.Decide(Observe(map: initial, rooms: [], creatures: workers, tick: 1000));
        Assert.Contains(new PlayerAction.TagArea(first, first), opening.Actions);
        player.Decide(Observe(2, map: marked, rooms: [], creatures: workers, tick: 1004));

        PlayerDecision stalled = player.Decide(Observe(3, map: marked, rooms: [], creatures: workers, tick: 1300));
        var alternative = new TilePos(11, 1);
        Assert.Contains(stalled.Actions.OfType<PlayerAction.TagArea>(), action => action.Untag
            && (action.From == first || action.From == new TilePos(2, 1)));
        Assert.Contains(new PlayerAction.TagArea(alternative, alternative), stalled.Actions);
    }

}
