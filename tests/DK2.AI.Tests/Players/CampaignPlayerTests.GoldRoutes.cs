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
    public void GoldApproachStartsFirstAndLeavesSlotsForOrdinaryWork()
    {
        string[] map = ["RRRRRRRRRRRR", "R...#RRRRRRR", "R.H..##$RRRR", "R...#RRRRRRR", "RRRRRRRRRRRR"];
        PlayerAction.TagArea[] marks = [.. GoldPlanner().Decide(Observe(map: map, rooms: [], tick: 1000))
            .Actions.OfType<PlayerAction.TagArea>()];

        Assert.Equal(new TilePos(5, 2), marks[0].From);
        Assert.Contains(marks, mark => mark.From == new TilePos(4, 1) || mark.From == new TilePos(4, 3));
        Assert.DoesNotContain(marks, mark => mark.From == new TilePos(6, 2) || mark.From == new TilePos(7, 2));
    }

    [Fact]
    public void GoldApproachUsesTheShorterSafeDig()
    {
        string[] map = ["RRRRRRRRRRRRR", "R$#.....##$RR", "RRRR.H..RRRRR", "RRRR....#$RRR", "RRRRRRRRRRRRR"];
        var trap = new PlayerVisibleTrap(new TilePos(1, 1), 1, Heroes, 1);
        PlayerAction.TagArea[] marks = [.. GoldPlanner().Decide(Observe(map: map, rooms: [], enemyTraps: [trap], tick: 1000))
            .Actions.OfType<PlayerAction.TagArea>()];

        Assert.Equal(new TilePos(8, 3), marks[0].From);
        Assert.DoesNotContain(marks, mark => mark.From == new TilePos(2, 1));
    }

    [Fact]
    public void GoldApproachWeighsVisibleYieldAgainstExcavation()
    {
        string[] map = ["RRRRRRRRRRRRRRR", "RRRRRRRRRR$$RRR", "R$#..H..##$RRRR", "RRRRRRRRRR$RRRR", "RRRRRRRRRRRRRRR"];
        PlayerDecision decision = GoldPlanner().Decide(Observe(map: map, rooms: [], tick: 1000));

        Assert.Equal(new TilePos(8, 2), decision.Actions.OfType<PlayerAction.TagArea>().First().From);
    }

    [Fact]
    public void GoldApproachPrefersThePlaybookDirection()
    {
        string[] map = ["RRRRRRRRRRRRR", "RRRRRRRRRRRRR", "R$#..H..#$nnR", "RRRRRRRRRRRRR"];
        CampaignPlayer player = GoldPlanner();
        player.Apply(player.Strategy with { TakeAt = [new TilePos(11, 2)], MinImps = 3 });
        PlayerDecision decision = player.Decide(Observe(map: map, rooms: [], creatures: GoldWorkers(), tick: 1000));
        Assert.Contains("gold approach", decision.Thoughts.Single(t => t.Routine == "dig").Note, StringComparison.Ordinal);
        Assert.Equal(new TilePos(8, 2), decision.Actions.OfType<PlayerAction.TagArea>().First().From);
    }

    [Fact]
    public void GoldScoutChecksDirtPathWhenVisibleGoldCannotBeReached()
    {
        string[] map = ["RRRRRRRRRRRR", "R..R$RRRRRRR", "R.H.RRdd???R", "R...RRRRRRRR", "RRRRRRRRRRRR"];
        CampaignPlayer player = GoldPlanner();
        PlayerDecision lift = player.Decide(Observe(1, map, rooms: [], things: [HomeImp, .. Crew], tick: 1000));
        Assert.Contains(new PlayerAction.PickUp(HomeImp.Handle), lift.Actions);
        PlayerDecision drop = player.Decide(Observe(2, map, rooms: [], hand: 1, tick: 1004));
        Assert.Contains(new PlayerAction.DropAt(new TilePos(7, 2)), drop.Actions);
    }

    [Fact]
    public void GoldApproachReleasesItsMarkWhenAVisibleTrapCoversIt()
    {
        string[] before = ["RRRRRRRRRRRR", "R...#RRRRRRR", "R.H..##$RRRR", "R...#RRRRRRR", "RRRRRRRRRRRR"];
        string[] after = [.. before];
        after[2] = "R.H..x#$RRRR";
        var first = new TilePos(5, 2);
        CampaignPlayer player = GoldPlanner();
        Assert.Contains(new PlayerAction.TagArea(first, first), player.Decide(Observe(map: before, rooms: [], tick: 1000)).Actions);
        var trap = new PlayerVisibleTrap(new TilePos(6, 2), 1, Heroes, 1);
        PlayerDecision blocked = player.Decide(Observe(2, after, rooms: [], enemyTraps: [trap], tick: 1004));

        Assert.Contains(new PlayerAction.TagArea(first, first, Untag: true), blocked.Actions);
    }

    [Fact]
    public void GoldApproachDoesNotExchangeMarksWhileAlreadyOverItsBudget()
    {
        string[] map = ["RRRRRRRRRRRR", "Rxxx#RRRRRRR", "R.H..##$RRRR", "R...#RRRRRRR", "RRRRRRRRRRRR"];
        PlayerDecision blocked = GoldPlanner().Decide(Observe(map: map, rooms: [], tick: 1000));

        Assert.Empty(blocked.Actions.OfType<PlayerAction.TagArea>());
    }

    [Fact]
    public void GoldApproachLeavesTheLastSlotForAnImmediatelyUsefulPlaybookMark()
    {
        string[] map = ["RRRRRRRRRRRRR", "RRRRRRRRRRRRR", "R$#..H..##nnR", "RRRRRRRRRRRRR"];
        CampaignPlayer player = GoldPlanner();
        player.Apply(player.Strategy with { TakeAt = [new TilePos(11, 2)], MaxOutstandingTags = 1, MinImps = 3 });
        PlayerDecision decision = player.Decide(Observe(map: map, rooms: [], creatures: GoldWorkers(), tick: 1000));

        Assert.Equal(new TilePos(8, 2), Assert.Single(decision.Actions.OfType<PlayerAction.TagArea>()).From);
    }

    [Fact]
    public void AFullMarkBudgetMakesRoomForGoldAlongsideAPlaybookTake()
    {
        string[] map = ["RRRRRRRRRRRRR", "RRRRRRRRRRxRR", "R$#..H..x#nnR", "RRRRRRRRRRRRR"];
        CampaignPlayer player = GoldPlanner();
        player.Apply(player.Strategy with { TakeAt = [new TilePos(11, 2)], MinImps = 3 });
        PlayerDecision decision = player.Decide(Observe(map: map, rooms: [], creatures: GoldWorkers(), tick: 1000));

        var old = new TilePos(10, 1);
        var approach = new TilePos(2, 2);
        Assert.Contains(new PlayerAction.TagArea(old, old, Untag: true), decision.Actions);
        Assert.Contains(new PlayerAction.TagArea(approach, approach), decision.Actions);
        Assert.DoesNotContain(new PlayerAction.TagArea(new TilePos(8, 2), new TilePos(8, 2), Untag: true), decision.Actions);
    }

    [Fact]
    public void AnAlreadyAdjacentGoldSeamUsesTheOrdinaryDigPriority()
    {
        string[] map = ["RRRRRRRRRRRRR", "RRRRRRRRRRRRR", "R$...H..##nnR", "RRRRRRRRRRRRR"];
        CampaignPlayer player = GoldPlanner();
        player.Apply(player.Strategy with { TakeAt = [new TilePos(11, 2)] });
        PlayerDecision decision = player.Decide(Observe(map: map, rooms: [], tick: 1000));

        Assert.Equal(new TilePos(8, 2), decision.Actions.OfType<PlayerAction.TagArea>().First().From);
    }

    [Fact]
    public void ASeparateGoldFieldMarksItsApproachEvenWhenTheOrdinaryBudgetIsFull()
    {
        string[] map = ["RRRRRRRRRRRRRRRRRRRRRRR", "RRRRRRRRRRRRRRRRRRRRRRR", "R$#..H............#$RRR", "RRRRRRRRRRRRRRRRRR$$RRR"];
        CampaignPlayer player = GoldPlanner();
        player.Apply(player.Strategy with { MaxOutstandingTags = 1, MinImps = 3 });
        map[2] = map[2].Replace("$#", "$x", StringComparison.Ordinal);
        PlayerDecision decision = player.Decide(Observe(map: map, rooms: [], creatures: GoldWorkers(), tick: 1000));

        var secondary = new TilePos(18, 2);
        Assert.Contains(new PlayerAction.TagArea(secondary, secondary), decision.Actions);
        Assert.DoesNotContain(decision.Actions.OfType<PlayerAction.TagArea>(), action => action.Untag);
    }

    [Fact]
    public void AnImpAboveTheUsualQuotaIsCreatedAtTheSecondField()
    {
        string[] map = ["RRRRRRRRRRRRRRRRRRRRRRR", "RRRRRRRRRRRRRRRRRRRRRRR", "R$x..H............#$RRR", "RRRRRRRRRRRRRRRRRR$$RRR"];
        CampaignPlayer player = GoldPlanner();
        PlayerCreatureSummary[] workers = GoldWorkers();
        player.Apply(player.Strategy with { CreateImps = 1, MinImps = workers.Length });
        player.Decide(Observe(map: map, rooms: [], creatures: workers, tick: 1000));
        map[2] = map[2][..18] + "x" + map[2][19..];
        PlayerDecision decision = player.Decide(Observe(2, map: map, rooms: [], creatures: workers,
            tick: 1004, mana: 100_000, income: 1000, impCost: 1500));
        Assert.Equal(new PlayerAction.CreateImpAt(new TilePos(17, 2)), Assert.Single(decision.Actions.OfType<PlayerAction.CreateImpAt>()));
    }

    [Fact]
    public void TheLargerBudgetWaitsForWorkAtASeparateField()
    {
        string[] map = ["RRRRRRRRRRRRRRRRRRRRRRR", "RRRR#RRRRRRRRRRRRRRRRRR", "R$x..H............RRRRR", "RRRRRRRRRRRRRRRRRRRRRRR"];
        var ordinary = new TilePos(4, 1);
        CampaignPlayer player = GoldPlanner();
        player.Apply(player.Strategy with { MaxOutstandingTags = 1, SecondFieldMarkLimit = 3, MinImps = 3 });
        Assert.DoesNotContain(new PlayerAction.TagArea(ordinary, ordinary),
            player.Decide(Observe(map: map, rooms: [], creatures: GoldWorkers(), tick: 1000)).Actions);

        map[2] = "R$x..H............#$RRR";
        Assert.Contains(new PlayerAction.TagArea(ordinary, ordinary),
            player.Decide(Observe(2, map: map, rooms: [], creatures: GoldWorkers(), tick: 1070)).Actions);
    }

    [Fact]
    public void TheOpeningPolicyDoesNotStartANewFieldLateInTheGame()
    {
        string[] map = ["RRRRRRRRRRRRRRRRRRRRRRR", "RRRRRRRRRRRRRRRRRRRRRRR", "R$x..H............#$RRR", "RRRRRRRRRRRRRRRRRR$$RRR"];
        CampaignPlayer player = GoldPlanner();
        player.Apply(player.Strategy with { MaxOutstandingTags = 1, MinImps = 3 });
        var remoteSeam = new TilePos(19, 2);
        Assert.DoesNotContain(new PlayerAction.TagArea(remoteSeam, remoteSeam),
            player.Decide(Observe(map: map, rooms: [], creatures: GoldWorkers(), tick: 5000)).Actions);
    }

    [Fact]
    public void AnOpenedSecondFieldCanResumeAfterTheOpening()
    {
        string[] map = ["RRRRRRRRRRRRRRRRRRRRRRR", "RRRRRRRRRRRRRRRRRRRRRRR", "R$x..H............#$RRR", "RRRRRRRRRRRRRRRRRR$$RRR"];
        CampaignPlayer player = GoldPlanner();
        player.Apply(player.Strategy with { MaxOutstandingTags = 1, MinImps = 3 });
        var remoteSeam = new TilePos(19, 2);
        Assert.Contains(new PlayerAction.TagArea(remoteSeam, remoteSeam),
            player.Decide(Observe(map: map, rooms: [], creatures: GoldWorkers(), tick: 4900)).Actions);

        player.Decide(Observe(2, map: map, rooms: [], tick: 4950));
        Assert.Contains(new PlayerAction.TagArea(remoteSeam, remoteSeam),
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
