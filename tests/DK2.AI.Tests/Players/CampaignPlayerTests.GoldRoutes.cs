// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.AI.Players;
using DK2.Core;
using DK2.Simulation.Players;

namespace DK2.AI.Tests.Players;

public partial class CampaignPlayerTests
{
    [Fact]
    public void GoldTargetStartsFirstAndItsApproachLeavesSlotsForOrdinaryWork()
    {
        string[] map = ["RRRRRRRRRRRR", "R...#RRRRRRR", "R.H..##$RRRR", "R...#RRRRRRR", "RRRRRRRRRRRR"];
        CampaignPlayer player = GoldPlanner();
        PlayerAction.TagArea[] marks = [.. player.Decide(Observe(map: map, rooms: [], tick: 1000, creatures: GoldWorkers()))
            .Actions.OfType<PlayerAction.TagArea>()];

        Assert.Equal(new TilePos(7, 2), marks[0].From);
        Assert.Contains(marks, mark => mark.From == new TilePos(4, 1) || mark.From == new TilePos(4, 3));
        Assert.DoesNotContain(marks, mark => mark.From == new TilePos(5, 2) || mark.From == new TilePos(6, 2));

        map[2] = "R.H..##SRRRR";
        PlayerDecision approach = player.Decide(Observe(2, map: map, rooms: [], tick: 1004, creatures: GoldWorkers()));
        Assert.Contains(new PlayerAction.TagArea(new TilePos(5, 2), new TilePos(5, 2)), approach.Actions);
        Assert.DoesNotContain(new PlayerAction.TagArea(new TilePos(7, 2), new TilePos(7, 2)), approach.Actions);
    }

    [Fact]
    public void GoldFrontUsesTheShorterSafeDig()
    {
        string[] map = ["RRRRRRRRRRRRR", "R$#.....##$RR", "RRRR.H..RRRRR", "RRRR....#$RRR", "RRRRRRRRRRRRR"];
        var trap = new PlayerVisibleTrap(new TilePos(1, 1), 1, Heroes, 1);
        CampaignPlayer player = GoldPlanner();
        PlayerAction.TagArea[] marks = [.. player.Decide(Observe(map: map, rooms: [], enemyTraps: [trap], tick: 1000, creatures: GoldWorkers()))
            .Actions.OfType<PlayerAction.TagArea>()];

        Assert.Equal(new TilePos(9, 3), marks[0].From);
        Assert.DoesNotContain(marks, mark => mark.From == new TilePos(2, 1));
        Assert.DoesNotContain(marks, mark => mark.From == new TilePos(1, 1));
    }

    [Fact]
    public void GoldFrontRanksCheaperExcavationBeforeVisibleYield()
    {
        string[] map = ["RRRRRRRRRRRRRRR", "RRRRRRRRRR$$RRR", "R$#..H..##$RRRR", "RRRRRRRRRR$RRRR", "RRRRRRRRRRRRRRR"];
        PlayerDecision decision = GoldPlanner().Decide(Observe(map: map, rooms: [], tick: 1000, creatures: GoldWorkers()));

        Assert.Equal(new TilePos(1, 2), decision.Actions.OfType<PlayerAction.TagArea>().First().From);
    }

    [Fact]
    public void CheaperGoldRanksBeforeThePlaybookDirection()
    {
        string[] map = ["RRRRRRRRRRRRR", "RRRRRRRRRRRRR", "R$#..H..##$nR", "RRRRRRRRRRRRR"];
        CampaignPlayer player = GoldPlanner();
        player.Apply(player.Strategy with { TakeAt = [new TilePos(11, 2)], MinImps = 3 });
        PlayerDecision decision = player.Decide(Observe(map: map, rooms: [], creatures: GoldWorkers(), tick: 1000));

        Assert.Equal(new TilePos(1, 2), decision.Actions.OfType<PlayerAction.TagArea>().First().From);
    }

    [Fact]
    public void GoldScoutChecksDirtPathWhenVisibleGoldCannotBeReached()
    {
        string[] map = ["RRRRRRRRRRRR", "R..R$RRRRRRR", "R.H.RRdd???R", "R...RRRRRRRR", "RRRRRRRRRRRR"];
        CampaignPlayer player = GoldPlanner();
        PlayerDecision lift = player.Decide(Observe(1, map, rooms: [], things: [HomeImp, .. Crew], tick: 1000, creatures: GoldWorkers()));
        Assert.Contains(new PlayerAction.PickUp(HomeImp.Handle), lift.Actions);
        PlayerDecision drop = player.Decide(Observe(2, map, rooms: [], hand: 1, tick: 1004, creatures: GoldWorkers()));
        Assert.Contains(new PlayerAction.DropAt(new TilePos(7, 2)), drop.Actions);
    }

    [Fact]
    public void GoldFrontReleasesItsMarkWhenAVisibleTrapCoversIt()
    {
        string[] before = ["RRRRRRRRRRRR", "R...#RRRRRRR", "R.H..##$RRRR", "R...#RRRRRRR", "RRRRRRRRRRRR"];
        string[] after = [.. before];
        after[2] = "R.H..##SRRRR";
        var target = new TilePos(7, 2);
        CampaignPlayer player = GoldPlanner();
        Assert.Contains(new PlayerAction.TagArea(target, target), player.Decide(Observe(map: before, rooms: [], tick: 1000, creatures: GoldWorkers())).Actions);
        var trap = new PlayerVisibleTrap(new TilePos(6, 2), 1, Heroes, 1);
        PlayerDecision blocked = player.Decide(Observe(2, after, rooms: [], enemyTraps: [trap], tick: 1004, creatures: GoldWorkers()));

        Assert.Contains(new PlayerAction.TagArea(target, target, Untag: true), blocked.Actions);
    }

    [Fact]
    public void GoldFrontKeepsItsOwnBudgetWhenOrdinaryMarksAreOverQuota()
    {
        string[] map = ["RRRRRRRRRRRR", "Rxxx#RRRRRRR", "R.H..##$RRRR", "R...#RRRRRRR", "RRRRRRRRRRRR"];
        PlayerDecision decision = GoldPlanner().Decide(Observe(map: map, rooms: [], tick: 1000, creatures: GoldWorkers()));
        var target = new TilePos(7, 2);

        Assert.Contains(new PlayerAction.TagArea(target, target), decision.Actions);
        Assert.DoesNotContain(decision.Actions.OfType<PlayerAction.TagArea>(), mark => mark.Untag);
    }

    [Fact]
    public void GoldTargetAndPlaybookDigUseIndependentMarkAllowances()
    {
        string[] map = ["RRRRRRRRRRRRR", "RRRRRRRRRRRRR", "R$#..H..##nnR", "RRRRRRRRRRRRR"];
        CampaignPlayer player = GoldPlanner();
        player.Apply(player.Strategy with { TakeAt = [new TilePos(11, 2)], MaxOutstandingTags = 1, MinImps = 3 });
        PlayerDecision decision = player.Decide(Observe(map: map, rooms: [], creatures: GoldWorkers(), tick: 1000));

        Assert.Equal(new TilePos(1, 2), decision.Actions.OfType<PlayerAction.TagArea>().First().From);
        Assert.Contains(new PlayerAction.TagArea(new TilePos(8, 2), new TilePos(8, 2)), decision.Actions);
    }

    [Fact]
    public void AFullOrdinaryMarkBudgetOpensGoldWithoutEvictingPlaybookMarks()
    {
        string[] map = ["RRRRRRRRRRRRR", "RRRRRRRRRRxRR", "R$#..H..x#nnR", "RRRRRRRRRRRRR"];
        CampaignPlayer player = GoldPlanner();
        player.Apply(player.Strategy with { TakeAt = [new TilePos(11, 2)], MinImps = 3 });
        PlayerDecision decision = player.Decide(Observe(map: map, rooms: [], creatures: GoldWorkers(), tick: 1000));
        var target = new TilePos(1, 2);

        Assert.Contains(new PlayerAction.TagArea(target, target), decision.Actions);
        Assert.DoesNotContain(decision.Actions.OfType<PlayerAction.TagArea>(), mark => mark.Untag);
    }

    [Fact]
    public void AnAlreadyAdjacentGoldSeamPrecedesThePlaybookDig()
    {
        string[] map = ["RRRRRRRRRRRRR", "RRRRRRRRRRRRR", "R$...H..##nnR", "RRRRRRRRRRRRR"];
        CampaignPlayer player = GoldPlanner();
        player.Apply(player.Strategy with { TakeAt = [new TilePos(11, 2)] });
        PlayerDecision decision = player.Decide(Observe(map: map, rooms: [], tick: 1000, creatures: GoldWorkers()));

        Assert.Equal(new TilePos(1, 2), decision.Actions.OfType<PlayerAction.TagArea>().First().From);
    }

    [Fact]
    public void ASeparateGoldFieldMarksItsTargetThenApproachWhenTheOrdinaryBudgetIsFull()
    {
        string[] map = ["RRRRRRRRRRRRRRRRRRRRRRR", "RRRRRRRRRRRRRRRRRRRRRRR", "RSx..H............#$RRR", "RRRRRRRRRRRRRRRRRR$$RRR"];
        CampaignPlayer player = GoldPlanner();
        player.Apply(player.Strategy with { MaxOutstandingTags = 1, MinImps = 3 });
        PlayerDecision target = player.Decide(Observe(map: map, rooms: [], creatures: GoldWorkers(), tick: 1000));
        var secondary = new TilePos(19, 2);

        Assert.Contains(new PlayerAction.TagArea(secondary, secondary), target.Actions);
        Assert.DoesNotContain(target.Actions.OfType<PlayerAction.TagArea>(), action => action.Untag);
        map[2] = "RSx..H............#SRRR";
        PlayerDecision approach = player.Decide(Observe(2, map: map, rooms: [], creatures: GoldWorkers(), tick: 1004));
        var dig = new TilePos(18, 2);
        Assert.Contains(new PlayerAction.TagArea(dig, dig), approach.Actions);
        Assert.DoesNotContain(new PlayerAction.TagArea(secondary, secondary), approach.Actions);
        Assert.DoesNotContain(approach.Actions.OfType<PlayerAction.TagArea>(), action => action.Untag);
    }

    [Fact]
    public void AnImpAboveTheUsualQuotaIsCreatedAtTheFieldWithTheLargerWorkerShortfall()
    {
        string[] map = ["RRRRRRRRRRRRRRRRRRRRRRR", "RRRRRRRRRRRRRRRRRRRRRRR", "RSx..H............#$RRR", "RRRRRRRRRRRRRRRRRR$$RRR"];
        CampaignPlayer player = GoldPlanner();
        PlayerCreatureSummary[] workers = [.. GoldWorkers().Select(worker => worker with { Tile = new TilePos(3, 2) })];
        player.Apply(player.Strategy with { CreateImps = 1, MinImps = workers.Length });
        player.Decide(Observe(map: map, rooms: [], creatures: workers, tick: 1000));
        map[2] = "RSx..H............xSRRR";
        PlayerDecision decision = player.Decide(Observe(2, map: map, rooms: [], creatures: workers,
            tick: 1004, mana: 100_000, income: 1000, impCost: 1500));
        Assert.Equal(new PlayerAction.CreateImpAt(new TilePos(17, 2)), Assert.Single(decision.Actions.OfType<PlayerAction.CreateImpAt>()));
    }

    [Fact]
    public void OrdinaryMarkAllowanceDoesNotDependOnASecondGoldField()
    {
        string[] map = ["RRRRRRRRRRRRRRRRRRRRRRR", "RRRR#RRRRRRRRRRRRRRRRRR", "RSx..H............RRRRR", "RRRRRRRRRRRRRRRRRRRRRRR"];
        var ordinary = new TilePos(4, 1);
        CampaignPlayer player = GoldPlanner();
        player.Apply(player.Strategy with { MaxOutstandingTags = 1, SecondFieldMarkLimit = 3, MinImps = 3 });
        Assert.Contains(new PlayerAction.TagArea(ordinary, ordinary),
            player.Decide(Observe(map: map, rooms: [], creatures: GoldWorkers(), tick: 1000)).Actions);

        map[1] = "RRRRxRRRRRRRRRRRRRRRRRR";
        map[2] = "RSx..H............#$RRR";
        var secondary = new TilePos(19, 2);
        PlayerDecision second = player.Decide(Observe(2, map: map, rooms: [], creatures: GoldWorkers(), tick: 1070));
        Assert.Contains(new PlayerAction.TagArea(secondary, secondary), second.Actions);
        Assert.DoesNotContain(second.Actions.OfType<PlayerAction.TagArea>(), mark => mark.Untag);
    }

    [Fact]
    public void ANewGoldFieldCanStartLateInTheGame()
    {
        string[] map = ["RRRRRRRRRRRRRRRRRRRRRRR", "RRRRRRRRRRRRRRRRRRRRRRR", "RSx..H............#$RRR", "RRRRRRRRRRRRRRRRRR$$RRR"];
        CampaignPlayer player = GoldPlanner();
        player.Apply(player.Strategy with { MaxOutstandingTags = 1, MinImps = 3 });
        var remoteSeam = new TilePos(19, 2);
        Assert.Contains(new PlayerAction.TagArea(remoteSeam, remoteSeam),
            player.Decide(Observe(map: map, rooms: [], creatures: GoldWorkers(), tick: 5000)).Actions);
    }

    [Fact]
    public void AnOpenedGoldFieldResumesItsApproachAfterWorkersReturnLateInTheGame()
    {
        string[] map = ["RRRRRRRRRRRRRRRRRRRRRRR", "RRRRRRRRRRRRRRRRRRRRRRR", "RSx..H............#$RRR", "RRRRRRRRRRRRRRRRRR$$RRR"];
        CampaignPlayer player = GoldPlanner();
        player.Apply(player.Strategy with { MaxOutstandingTags = 1, MinImps = 3 });
        var remoteSeam = new TilePos(19, 2);
        Assert.Contains(new PlayerAction.TagArea(remoteSeam, remoteSeam),
            player.Decide(Observe(map: map, rooms: [], creatures: GoldWorkers(), tick: 4900)).Actions);

        map[2] = "RSx..H............#SRRR";
        player.Decide(Observe(2, map: map, rooms: [], creatures: [], tick: 4950));
        var approach = new TilePos(18, 2);
        Assert.Contains(new PlayerAction.TagArea(approach, approach),
            player.Decide(Observe(3, map: map, rooms: [], creatures: GoldWorkers(), tick: 5001)).Actions);
    }

    private static PlayerCreatureSummary[] GoldWorkers()
    {
        PlayerVisibleThing[] imps = [HomeImp, .. Crew];
        return [.. imps.Select(imp => new PlayerCreatureSummary(Imp, imp.Tile, false, imp.Handle, 1, 7, PlayerCreatureMood.Happy))];
    }

    private static CampaignPlayer GoldPlanner()
    {
        CampaignPlayer player = Player();
        player.Apply(player.Strategy with
        {
            Dig = DigMode.GoldFirst,
            MaxOutstandingTags = 2,
            TakeRooms = [],
            ReadMapHints = false,
            FrontierScouting = true,
        });
        return player;
    }
}
