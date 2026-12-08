// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.AI.Players;
using DK2.Core;
using DK2.Data.Model;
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

    [Fact]
    public void FullObservedStorageSuspendsOreAndAvailableSpaceRestartsTheFront()
    {
        string[] map = ReadyWalledRooms();
        for (int y = 10; y <= 12; y++) { map[y] = map[y].Remove(7, 3).Insert(7, "TTT"); }
        for (int y = 2; y <= 4; y++) { map[y] = map[y].Remove(7, 3).Insert(7, "###"); }
        var ore = new TilePos(6, 8);
        map[ore.Y] = map[ore.Y].Remove(ore.X, 1).Insert(ore.X, "$");
        var mark = new PlayerAction.TagArea(ore, ore);
        var hint = new PlayerGuidanceRectangle(new TilePos(7, 2), new TilePos(9, 4));
        var roomMark = new PlayerAction.TagArea(hint.Min, hint.Max);
        PlayerRoomOffer[] rooms = [Offer(RoomTypeId.Lair)];
        CampaignPlayer player = ClosedPlayer(options => options with { GoldPerTreasuryTile = 3000, HeartGold = 16000 });
        player.Apply(player.Strategy with { Rooms = [RoomTypeId.Lair], Dig = DigMode.GoldFirst, TakeRooms = [], ReadMapHints = false, FrontierScouting = true });
        PlayerCreatureSummary[] workers = GoldWorkers();
        PlayerDecision first = player.Decide(Observe(map: map, rooms: rooms, creatures: workers, tick: 1000, gold: 40000,
            owned: TreasuryBalances(25000), guidance: [hint]));
        Assert.Contains(mark, first.Actions);
        Assert.Contains(roomMark, first.Actions);
        map[ore.Y] = map[ore.Y].Remove(ore.X, 1).Insert(ore.X, "S");
        for (int y = 2; y <= 4; y++) { map[y] = map[y].Remove(7, 3).Insert(7, "xxx"); }
        PlayerReceipt[] admitted = [.. first.Actions.Select((_, index) => new PlayerReceipt(new PlayerActionId(index + 1), PlayerReceiptStatus.Queued))];

        PlayerDecision full = player.Decide(Observe(2, map: map, rooms: rooms, creatures: workers, tick: 1004, gold: 43000,
            owned: TreasuryBalances(27000), receipts: admitted));

        Assert.Contains(new PlayerAction.TagArea(ore, ore, Untag: true), full.Actions);
        Assert.DoesNotContain(full.Actions.OfType<PlayerAction.TagArea>(), tag => tag.Untag && tag.From.X <= hint.Max.X
            && tag.To.X >= hint.Min.X && tag.From.Y <= hint.Max.Y && tag.To.Y >= hint.Min.Y);
        Assert.DoesNotContain(mark, full.Actions);
        map[ore.Y] = map[ore.Y].Remove(ore.X, 1).Insert(ore.X, "$");
        Assert.DoesNotContain(mark, player.Decide(Observe(3, map: map, rooms: rooms, creatures: workers, tick: 1008, gold: 43000,
            owned: TreasuryBalances(27000))).Actions);
        PlayerDecision reopened = player.Decide(Observe(4, map: map, rooms: rooms, creatures: workers, tick: 1012, gold: 43000,
            owned: [new PlayerRoomSummary(RoomTypeId.DungeonHeart, 1), new PlayerRoomSummary(RoomTypeId.Treasury, 12, 36000, 27000)]));

        Assert.Contains(mark, reopened.Actions);
    }

    [Fact]
    public void FullHeartOnlyStorageSuspendsOreUntilTheKeeperSpendsGold()
    {
        string[] map = ["RRRRRRRRR", "RR..$RRRR", "RH....RRR", "RRRRRRRRR"];
        var ore = new TilePos(4, 1);
        var mark = new PlayerAction.TagArea(ore, ore);
        CampaignPlayer player = ClosedPlayer(options => options with { HeartGold = 16000 });
        player.Apply(player.Strategy with { Dig = DigMode.GoldFirst, TakeRooms = [], ReadMapHints = false });
        PlayerRoomSummary[] owned = [new PlayerRoomSummary(RoomTypeId.DungeonHeart, 1)];
        PlayerCreatureSummary[] workers = GoldWorkers();
        Assert.Contains(mark, player.Decide(Observe(map: map, rooms: [], creatures: workers, owned: owned, gold: 15800, tick: 1000)).Actions);
        map[1] = "RR..SRRRR";

        PlayerDecision full = player.Decide(Observe(2, map: map, rooms: [], creatures: workers, owned: owned, gold: 16000, tick: 1004,
            receipts: [new PlayerReceipt(new PlayerActionId(1), PlayerReceiptStatus.Queued)]));

        Assert.Contains(new PlayerAction.TagArea(ore, ore, Untag: true), full.Actions);
        map[1] = "RR..$RRRR";
        Assert.Contains(mark, player.Decide(Observe(3, map: map, rooms: [], creatures: workers, owned: owned, gold: 14000, tick: 1008)).Actions);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void UnknownStorageCapacityDoesNotSuspendMining(bool ownTreasuryWithoutKnownCapacity)
    {
        string[] map = ["RRRRRRRRR", "RR..$RRRR", "RH....RRR", "RRRRRRRRR"];
        CampaignPlayer player = ClosedPlayer(options => options with { HeartGold = ownTreasuryWithoutKnownCapacity ? 16000 : null });
        player.Apply(player.Strategy with { Dig = DigMode.GoldFirst, TakeRooms = [], ReadMapHints = false });
        var heart = new PlayerRoomSummary(RoomTypeId.DungeonHeart, 1);
        PlayerRoomSummary[] owned = ownTreasuryWithoutKnownCapacity ? [heart, new PlayerRoomSummary(RoomTypeId.Treasury, 9)] : [heart];

        PlayerDecision decision = player.Decide(Observe(map: map, rooms: [], creatures: GoldWorkers(), owned: owned, gold: 16000, tick: 1000));

        Assert.Contains(new PlayerAction.TagArea(new TilePos(4, 1), new TilePos(4, 1)), decision.Actions);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FullStorageHoldsOreAndDoesNotAdmitANewSurveyMark(bool admittedBeforeFull)
    {
        string[] map = ["RRRRRRRRRRRRR", "RRRRRR?RRRRRR", "RRRRRR#RRRRRR", "RRRR$$$RRRRRR", "R.H.....RRRRR", "RRRRRRRRRRRRR"];
        var ore = new TilePos(6, 3);
        var earth = new TilePos(6, 2);
        var scout = new PlayerVisibleThing(Handle(73), PlayerThingKind.Creature, new TilePos(1, 4), Me, PlayerThingActions.PickUp, Imp);
        PlayerCreatureSummary[] workers = GoldWorkers()[..3];
        workers[0] = workers[0] with { Tile = new TilePos(3, 4) };
        workers[1] = workers[1] with { Tile = new TilePos(4, 4) };
        workers[2] = workers[2] with { Tile = scout.Tile };
        CampaignPlayer player = ClosedPlayer(options => options with { HeartGold = 16000 });
        player.Apply(player.Strategy with { Dig = DigMode.GoldFirst, TakeRooms = [], ReadMapHints = false, FrontierScouting = true });
        PlayerRoomSummary[] largeStorage = [new PlayerRoomSummary(RoomTypeId.DungeonHeart, 1), new PlayerRoomSummary(RoomTypeId.Treasury, 12, 36000, 27000)];
        PlayerReceipt[] receipts = [];
        if (admittedBeforeFull)
        {
            PlayerDecision initial = player.Decide(Observe(map: map, rooms: [], things: [scout], creatures: workers,
                gold: 43000, tick: 1000, owned: largeStorage));
            Assert.Contains(initial.Actions.OfType<PlayerAction.TagArea>(), mark => !mark.Untag && Covers(mark, ore));
            // R88: no survey while gold is in view.
            Assert.DoesNotContain(initial.Thoughts, thought => thought.Routine == "dig purpose" && thought.Note.StartsWith("gold survey tunnel", StringComparison.Ordinal));
            receipts = [.. initial.Actions.Select((_, index) => new PlayerReceipt(new PlayerActionId(index + 1), PlayerReceiptStatus.Queued))];
            map[3] = "RRRRS$SRRRRRR";
        }

        PlayerDecision full = player.Decide(Observe(2, map: map, rooms: [], things: [scout], creatures: workers,
            gold: 43000, wageBill: 20000, tick: 1004, owned: TreasuryBalances(27000), receipts: receipts));

        Assert.DoesNotContain(full.Actions.OfType<PlayerAction.TagArea>(), mark => !mark.Untag && (Covers(mark, ore) || Covers(mark, earth)));
        if (!admittedBeforeFull) { return; }
        Assert.Contains(new PlayerAction.TagArea(ore, ore, Untag: true), full.Actions);
        map[2] = "RRRRRRxRRRRRR";
        map[3] = "RRRRS$$RRRRRR";
        PlayerDecision reopened = player.Decide(Observe(3, map: map, rooms: [], creatures: workers, gold: 43000, tick: 1008, owned: largeStorage));
        Assert.Contains(reopened.Actions.OfType<PlayerAction.TagArea>(), mark => !mark.Untag && Covers(mark, ore));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AFullHeartDoesNotDispatchOrLandAGoldScout(bool pickedUpBeforeFull)
    {
        string[] map = ["RRRRRRRRRRRR", "R..R$RRRRRRR", "R.H.RRdd???R", "R...RRRRRRRR", "RRRRRRRRRRRR"];
        var heart = new PlayerRoomSummary(RoomTypeId.DungeonHeart, 1);
        var surveyLanding = new TilePos(7, 2);
        CampaignPlayer player = ClosedPlayer(options => options with { HeartGold = 16000 });
        player.Apply(player.Strategy with { Dig = DigMode.GoldFirst, TakeRooms = [], ReadMapHints = false, FrontierScouting = true });
        if (pickedUpBeforeFull)
        {
            PlayerDecision lift = player.Decide(Observe(map: map, rooms: [], things: [HomeImp, .. Crew],
                tick: 1000, creatures: GoldWorkers(), owned: [heart], gold: 15900, wageBill: 6000));
            Assert.Contains(new PlayerAction.PickUp(HomeImp.Handle), lift.Actions);
        }

        PlayerDecision full = player.Decide(Observe(2, map, rooms: [], things: [HomeImp, .. Crew],
            hand: pickedUpBeforeFull ? 1 : 0, tick: 1004, creatures: GoldWorkers(), owned: [heart], gold: 16000, wageBill: 6000));
        Assert.DoesNotContain(full.Actions, action => action is PlayerAction.PickUp);
        Assert.DoesNotContain(new PlayerAction.DropAt(surveyLanding), full.Actions);
        if (pickedUpBeforeFull)
        {
            Assert.Contains(full.Actions, action => action is PlayerAction.DropAt);
        }
    }

    [Fact]
    public void FullHeartThatMeetsTheReserveStillAllowsAnOpeningScout()
    {
        string[] map = ["RRRRRRRRRRRR", "R..R$RRRRRRR", "R.H.RRdd???R", "R...RRRRRRRR", "RRRRRRRRRRRR"];
        var heart = new PlayerRoomSummary(RoomTypeId.DungeonHeart, 1);
        CampaignPlayer player = ClosedPlayer(options => options with { HeartGold = 16000 });
        player.Apply(player.Strategy with { Dig = DigMode.GoldFirst, TakeRooms = [], ReadMapHints = false, FrontierScouting = true });

        PlayerDecision full = player.Decide(Observe(map: map, rooms: [], things: [HomeImp, .. Crew],
            tick: 1000, creatures: GoldWorkers(), owned: [heart], gold: 16000, wageBill: 1000));

        Assert.Contains(new PlayerAction.PickUp(HomeImp.Handle), full.Actions);
    }

    [Fact]
    public void AStorageHoldDoesNotDemoteTheSameSafeMiningFront()
    {
        string[] map = ["RRRRRRRRRRRRR", "RRR$RRRRR$RRR", "RH........RRR", "RRRRRRRRRRRRR"];
        var ore = new TilePos(3, 1);
        var alternative = new TilePos(9, 1);
        var mark = new PlayerAction.TagArea(ore, ore);
        CampaignPlayer player = ClosedPlayer(options => options with { HeartGold = 16000 });
        player.Apply(player.Strategy with { Dig = DigMode.GoldFirst, TakeRooms = [], ReadMapHints = false });
        PlayerCreatureSummary[] worker = [GoldWorkers()[0]];
        Assert.Contains(mark, player.Decide(Observe(map: map, rooms: [], creatures: worker, gold: 42000, tick: 1000, owned: TreasuryBalances(26000))).Actions);
        map[1] = "RRRSRRRRR$RRR";
        PlayerDecision full = player.Decide(Observe(2, map: map, rooms: [], creatures: worker, gold: 43000, tick: 1004, owned: TreasuryBalances(27000),
            receipts: [new PlayerReceipt(new PlayerActionId(1), PlayerReceiptStatus.Queued)]));
        Assert.Contains(new PlayerAction.TagArea(ore, ore, Untag: true), full.Actions);
        map[1] = "RRR$RRRRR$RRR";
        player.Decide(Observe(3, map: map, rooms: [], creatures: worker, gold: 43000, tick: 1212, owned: TreasuryBalances(27000)));

        // A full store stays full until a tenth of it (43,000) is spent, so the reopening spends 5,000.
        PlayerDecision reopened = player.Decide(Observe(4, map: map, rooms: [], creatures: worker, gold: 38000, tick: 1216, owned: TreasuryBalances(21000)));

        Assert.Contains(mark, reopened.Actions);
        Assert.DoesNotContain(new PlayerAction.TagArea(alternative, alternative), reopened.Actions);
    }

    [Fact]
    public void GoldTargetStartsFirstAndItsApproachDoesNotFillUnrequestedGround()
    {
        string[] map = ["RRRRRRRRRRRR", "R...#RRRRRRR", "R.H..##$RRRR", "R...#RRRRRRR", "RRRRRRRRRRRR"];
        CampaignPlayer player = WithClosedLayout(GoldPlanner());
        PlayerAction.TagArea[] marks = [.. player.Decide(Observe(map: map, rooms: [], tick: 1000, creatures: GoldWorkers()))
            .Actions.OfType<PlayerAction.TagArea>()];

        // The way to the vein and the vein are one drag (owner, 2026-12-08); nothing beside it is marked.
        Assert.Equal([new PlayerAction.TagArea(new TilePos(5, 2), new TilePos(7, 2))], marks);
    }

    [Fact]
    public void UnrequestedGroundIsNotMarkedBesideEitherGoldField()
    {
        string[] map = ["RRRRRRRRRRRRRRRRRRRRRRR", "RRRR#RRRRRRRRRRRRRRRRRR", "RSx..H............RRRRR", "RRRRRRRRRRRRRRRRRRRRRRR"];
        var ordinary = new TilePos(4, 1);
        CampaignPlayer player = WithClosedLayout(GoldPlanner());
        player.Apply(player.Strategy with { MaxOutstandingTags = 1, SecondFieldMarkLimit = 3, MinImps = 3 });
        Assert.DoesNotContain(new PlayerAction.TagArea(ordinary, ordinary),
            player.Decide(Observe(map: map, rooms: [], creatures: GoldWorkers(), tick: 1000)).Actions);

        map[1] = "RRRRxRRRRRRRRRRRRRRRRRR";
        map[2] = "RSx..H............#$RRR";
        var secondary = new TilePos(19, 2);
        PlayerDecision second = player.Decide(Observe(2, map: map, rooms: [], creatures: GoldWorkers(), tick: 1070));
        // The approach and the seam are one drag.
        Assert.Contains(second.Actions.OfType<PlayerAction.TagArea>(), mark => !mark.Untag && Covers(mark, secondary));
        Assert.DoesNotContain(second.Actions.OfType<PlayerAction.TagArea>(), mark => mark.Untag || Covers(mark, ordinary));
    }

    private static bool Covers(PlayerAction.TagArea mark, TilePos at)
    {
        return at.X >= mark.From.X && at.X <= mark.To.X && at.Y >= mark.From.Y && at.Y <= mark.To.Y;
    }
}
