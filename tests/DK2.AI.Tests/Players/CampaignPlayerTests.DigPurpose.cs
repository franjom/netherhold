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
    [Trait("R83", "dig-purpose")]
    public void FailedHandDropDoesNotRetireSafeNaturalRoomClaiming()
    {
        CampaignPlayer player = ClosedPlayer(options => options with { StallWindowTicks = 100, RecoveryAttempts = 0 });
        player.Apply(player.Strategy with { Rooms = [RoomTypeId.Library], RoomSide = 2, Sites = RoomSites.All, TakeRooms = [], Dig = DigMode.Frontier });
        string[] initial = ["RRRRRRRRRRR", "RRRRRRRRRRR", "RRRRRRRRRRR", "RR...#RRRRR", "RRRR#.RRRRR", "RRRRRRRRHRR", "RRRRRRRRRRR", "RRRRRRRRRRR"];
        PlayerAction.DropAt drop = Assert.Single(player.Decide(Observe(map: initial, hand: 1, rooms: [], tick: 0)).Actions.OfType<PlayerAction.DropAt>());
        Assert.Equal(new TilePos(5, 4), drop.Tile);
        string[] digging = [.. initial];
        digging[4] = "RRRR##RRRRR";
        PlayerDecision issued = player.Decide(Observe(2, map: digging, hand: 1, rooms: [Offer(RoomTypeId.Library)], owned: CoreOwned(), tick: 4));
        Assert.Contains(new PlayerAction.TagArea(new TilePos(4, 3), drop.Tile), issued.Actions);
        string[] claiming = [.. digging];
        claiming[3] = "RR....RRRRR";
        claiming[4] = "RRRR.nRRRRR";
        Assert.False(player.Decide(Observe(3, map: claiming, rooms: [Offer(RoomTypeId.Library)], owned: CoreOwned(), tick: 8)).IsLimitation);
        PlayerDecision stalled = player.Decide(Observe(4, map: claiming, rooms: [Offer(RoomTypeId.Library)], owned: CoreOwned(), tick: 108));
        Assert.True(stalled.IsLimitation, stalled.Reason);
        Assert.Contains("room site", stalled.Reason, StringComparison.Ordinal);
    }

    [Theory]
    [Trait("R83", "dig-purpose")]
    [InlineData(false)]
    [InlineData(true)]
    public void CompletedIssuedExcavationDoesNotWaitForUnsafeOrUnknownFutureRoute(bool leaveNeutral)
    {
        CampaignPlayer player = ClosedPlayer(options => options with { StallWindowTicks = 100, RecoveryAttempts = 0 });
        var goal = new TilePos(8, 2);
        player.Apply(player.Strategy with { Dig = DigMode.Toward, DigTarget = goal, TakeRooms = [] });
        string[] initial = ["RRRRRRRRRRR", "RRRRRRRRRRR", "R.H.####n#R", "RRRRRRRRRRR", "RRRRRRRRRRR"];
        PlayerAction.TagArea[] issued = [.. player.Decide(Observe(map: initial, rooms: [], tick: 0)).Actions.OfType<PlayerAction.TagArea>()];
        Assert.NotEmpty(issued);
        char[] corridor = initial[2].ToCharArray();
        foreach (PlayerAction.TagArea mark in issued)
        {
            for (int x = mark.From.X; x <= mark.To.X; x++) { corridor[x] = leaveNeutral ? 'n' : '.'; }
        }
        corridor[8] = '?';
        string[] later = [.. initial];
        later[2] = new string(corridor);
        var enemy = new PlayerVisibleThing(Handle(8, 2), PlayerThingKind.Creature, new TilePos(5, 2), Heroes, PlayerThingActions.None, Goblin);
        var door = new PlayerVisibleDoor(new TilePos(7, 2), 1, Heroes, Locked: true);
        for (int revision = 2; revision <= 5; revision++)
        {
            PlayerDecision result = player.Decide(Observe(revision, map: later, rooms: [], tick: revision * 150, things: [enemy], doors: [door]));
            Assert.False(result.IsLimitation, result.Reason);
        }
    }

    [Fact]
    [Trait("R83", "dig-purpose")]
    public void UnsafeIssuedSolidKeepsCancellingWithoutBecomingStalledDigging()
    {
        CampaignPlayer player = ClosedPlayer(options => options with { StallWindowTicks = 100, RecoveryAttempts = 0 });
        var at = new TilePos(5, 1);
        player.Apply(player.Strategy with { Dig = DigMode.Toward, DigTarget = at, TakeRooms = [] });
        string[] map = NoGoldDungeon();
        Assert.Contains(new PlayerAction.TagArea(at, at), player.Decide(Observe(map: map, rooms: [], tick: 0)).Actions);
        map[1] = "R####x####R";
        var enemy = new PlayerVisibleThing(Handle(8, 2), PlayerThingKind.Creature, at, Heroes, PlayerThingActions.None, Goblin);
        var untag = new PlayerAction.TagArea(at, at, Untag: true);
        for (int revision = 2; revision <= 4; revision++)
        {
            PlayerReceipt[] receipts = revision == 3
                ? [new PlayerReceipt(new PlayerActionId(2), PlayerReceiptStatus.Refused, PlayerRefusalReason.NotOffered)] : [];
            PlayerDecision result = player.Decide(Observe(revision, map: map, rooms: [], tick: revision * 150, things: [enemy], receipts: receipts));
            Assert.False(result.IsLimitation, result.Reason);
            Assert.Contains(untag, result.Actions);
        }
        map[1] = "R#########R";
        PlayerDecision reconciled = player.Decide(Observe(5, map: map, rooms: [], tick: 1000, things: [enemy]));
        Assert.False(reconciled.IsLimitation, reconciled.Reason);
        Assert.DoesNotContain(untag, reconciled.Actions);
    }

    private static string[] NoGoldDungeon()
    {
        return [.. Dungeon.Select(row => row.Replace('$', '#'))];
    }

    [Fact]
    public void DefaultLayoutFillsAnAvailableFrontierWithoutAnExplicitPurpose()
    {
        PlayerDecision decision = Player().Decide(Observe(map: NoGoldDungeon(), rooms: [], gold: 0));
        Assert.Contains(decision.Actions, action => action is PlayerAction.TagArea { Untag: false });
    }


    [Fact]
    [Trait("R83", "dig-purpose")]
    public void NoDigPurposeLeavesKnownRockUntouched()
    {
        PlayerDecision decision = ClosedPlayer().Decide(Observe(map: NoGoldDungeon(), rooms: [], gold: 0));
        Assert.DoesNotContain(decision.Actions, action => action is PlayerAction.TagArea { Untag: false });
    }

    [Fact]
    [Trait("R83", "dig-purpose")]
    public void NoDigPurposeDoesNotRecoverForAnAvailableFrontier()
    {
        CampaignPlayer player = ClosedPlayer(o => o with { StallWindowTicks = 100, RecoveryAttempts = 0 });
        player.Decide(Observe(map: NoGoldDungeon(), rooms: [], gold: 0, tick: 0));
        PlayerDecision later = player.Decide(Observe(2, map: NoGoldDungeon(), rooms: [], gold: 0, tick: 200));
        Assert.False(later.IsLimitation);
        Assert.DoesNotContain(later.Actions, action => action is PlayerAction.TagArea);
    }

    [Fact]
    [Trait("R83", "dig-purpose")]
    public void IncidentalFloorAndGoldDoNotRefreshAPendingPlanConnector()
    {
        CampaignPlayer player = ClosedPlayer(o => o with { StallWindowTicks = 100, RecoveryAttempts = 0 });
        player.Apply(player.Strategy with { Dig = DigMode.Toward, DigTarget = new TilePos(5, 1) });
        string[] initial = NoGoldDungeon();
        Assert.Contains(player.Decide(Observe(map: initial, rooms: [], gold: 0, tick: 0)).Actions,
            action => action is PlayerAction.TagArea { Untag: false });
        string[] unrelated = [.. initial];
        unrelated[9] = "R.########R";
        player.Decide(Observe(2, map: unrelated, rooms: [], gold: 100, tick: 75));
        Assert.True(player.Decide(Observe(3, map: unrelated, rooms: [], gold: 200, tick: 100)).IsLimitation);
    }

    [Fact]
    [Trait("R83", "dig-purpose")]
    public void APlanConnectorMarksOnlyItsSingleWidthRouteAndNamesItsPurpose()
    {
        CampaignPlayer player = ClosedPlayer();
        var goal = new TilePos(5, 1);
        player.Apply(player.Strategy with { Dig = DigMode.Toward, DigTarget = goal });
        PlayerDecision decision = player.Decide(Observe(map: NoGoldDungeon(), rooms: [], gold: 0));
        PlayerAction.TagArea mark = Assert.Single(decision.Actions.OfType<PlayerAction.TagArea>(), action => !action.Untag);
        Assert.Equal(goal, mark.From);
        Assert.Equal(goal, mark.To);
        Assert.Contains(decision.Thoughts, thought => thought.Note.Contains("plan connector", StringComparison.Ordinal));
    }
    [Fact]
    [Trait("R83", "dig-purpose")]
    public void ExcavationOfThePurposeRouteRefreshesOnlyThatPurpose()
    {
        CampaignPlayer player = ClosedPlayer(o => o with { StallWindowTicks = 100, RecoveryAttempts = 0 });
        player.Apply(player.Strategy with { Dig = DigMode.Toward, DigTarget = new TilePos(5, 1) });
        string[] initial = NoGoldDungeon();
        player.Decide(Observe(map: initial, rooms: [], gold: 0, tick: 0));
        string[] excavated = [.. initial];
        excavated[1] = "R####n####R";
        player.Decide(Observe(2, map: excavated, rooms: [], gold: 0, tick: 75));
        Assert.False(player.Decide(Observe(3, map: excavated, rooms: [], gold: 0, tick: 100)).IsLimitation);
        excavated[1] = "R####.####R";
        Assert.False(player.Decide(Observe(4, map: excavated, rooms: [], gold: 0, tick: 150)).IsLimitation);
        Assert.False(player.Decide(Observe(5, map: excavated, rooms: [], gold: 0, tick: 300)).IsLimitation);
    }

    [Fact]
    [Trait("R83", "dig-purpose")]
    public void AnotherGoldPurposeCannotRefreshAStuckTakeConnector()
    {
        CampaignPlayer player = ClosedPlayer(o => o with { StallWindowTicks = 100, RecoveryAttempts = 0 });
        player.Apply(WithClosedLayout(GoldPlanner()).Strategy with { TakeAt = [new TilePos(11, 2)], MaxOutstandingTags = 1, MinImps = 3 });
        string[] initial = ["RRRRRRRRRRRRR", "RRRRRRRRRRRRR", "R$#..H..##nnR", "RRRRRRRRRRRRR"];
        PlayerDecision start = player.Decide(Observe(map: initial, rooms: [], creatures: GoldWorkers(), tick: 0));
        Assert.Contains(start.Actions.OfType<PlayerAction.TagArea>(), mark => !mark.Untag && Covers(mark, new TilePos(1, 2)));
        Assert.Contains(new PlayerAction.TagArea(new TilePos(8, 2), new TilePos(8, 2)), start.Actions);
        string[] goldDug = [.. initial];
        goldDug[2] = "R.#..H..##nnR";
        player.Decide(Observe(2, map: goldDug, rooms: [], creatures: GoldWorkers(), tick: 75));
        Assert.True(player.Decide(Observe(3, map: goldDug, rooms: [], creatures: GoldWorkers(), tick: 100)).IsLimitation);
    }

    [Fact]
    [Trait("R83", "dig-purpose")]
    public void ANoGoldScoutTunnelWaitsWhenGoldIsAlreadyVisible()
    {
        string[] map = ["RRRRRRRRRR", "R...$dd??R", "R.H..R?RRR", "R....#???R", "R....R?RRR", "RRRRRRRRRR"];
        CampaignPlayer player = WithClosedLayout(Scouter());
        player.Apply(player.Strategy with { Dig = DigMode.GoldFirst, MaxOutstandingTags = 1 });
        PlayerDecision decision = player.Decide(Observe(map: map, rooms: [], tick: 1000, things: [HomeImp, .. Crew]));
        Assert.DoesNotContain(new PlayerAction.TagArea(new TilePos(5, 3), new TilePos(5, 3)), decision.Actions);
        Assert.DoesNotContain(decision.Thoughts, thought => thought.Routine == "dig purpose"
            && thought.Note.StartsWith("no-gold scout tunnel", StringComparison.Ordinal));
    }

    [Fact]
    [Trait("R83", "dig-purpose")]
    public void AnExcavatedGoldSeamCompletesWithoutWaitingForAClaim()
    {
        CampaignPlayer player = ClosedPlayer(o => o with { StallWindowTicks = 100, RecoveryAttempts = 0 });
        player.Apply(WithClosedLayout(GoldPlanner()).Strategy);
        Assert.Contains(new PlayerAction.TagArea(new TilePos(5, 9), new TilePos(5, 9)),
            player.Decide(Observe(rooms: [], creatures: GoldWorkers(), gold: 0, tick: 0)).Actions);
        string[] dug = [.. Dungeon];
        dug[9] = "R####n####R";
        player.Decide(Observe(2, map: dug, rooms: [], creatures: GoldWorkers(), gold: 0, tick: 75));
        PlayerDecision later = player.Decide(Observe(3, map: dug, rooms: [], creatures: GoldWorkers(), gold: 0, tick: 200));
        Assert.False(later.IsLimitation, later.Reason);
    }

    [Fact]
    [Trait("R83", "dig-purpose")]
    public void ARefusedUntagDoesNotForgetTheCancelledPurposeMark()
    {
        CampaignPlayer player = ClosedPlayer(o => o with { StallWindowTicks = 1000 });
        var oldGoal = new TilePos(9, 5);
        player.Apply(player.Strategy with { Dig = DigMode.Toward, DigTarget = oldGoal });
        string[] initial = NoGoldDungeon();
        player.Decide(Observe(map: initial, rooms: [], gold: 1000, tick: 0));
        player.Apply(player.Strategy with { DigTarget = new TilePos(5, 1) });
        string[] marked = [.. initial];
        marked[5] = "R#...H...xR";
        PlayerDecision cancel = player.Decide(Observe(2, map: marked, rooms: [], gold: 1000, tick: 10));
        var untag = new PlayerAction.TagArea(oldGoal, oldGoal, Untag: true);
        Assert.Equal(untag, cancel.Actions[0]);
        var refused = new PlayerReceipt(new PlayerActionId(2), PlayerReceiptStatus.Refused, PlayerRefusalReason.NotOffered);
        Assert.Contains(untag, player.Decide(Observe(3, map: marked, rooms: [], gold: 1000, tick: 20, receipts: [refused])).Actions);
        Assert.DoesNotContain(untag, player.Decide(Observe(4, map: initial, rooms: [], gold: 1000, tick: 30)).Actions);
    }

    [Theory]
    [Trait("R83", "dig-purpose")]
    [InlineData("room site")]
    [InlineData("guard room site")]
    [InlineData("take connector")]
    [InlineData("plan connector")]
    [InlineData("gold front tunnel")]
    [InlineData("gold seam")]
    [InlineData("gold survey tunnel")]
    [InlineData("no-gold scout tunnel")]
    public void EveryMarkMechanismDeclaresItsPurpose(string mechanism)
    {
        CampaignPlayer player;
        PlayerObservation observation;
        switch (mechanism)
        {
            case "room site":
                player = ClosedPlayer(options => options with
                {
                    Knowledge = Facts,
                    AttractionTargets = new Dictionary<RoomTypeId, int> { [RoomTypeId.Library] = 5 },
                });
                observation = Observe(map: RoomRock, rooms: [Offer(RoomTypeId.Library)], owned: CoreOwned());
                break;
            case "guard room site":
                player = GuardBaseKeeper(hasBed: true, getsHungry: true);
                player.Apply(player.Strategy with { Layout = PlayerLayout.Closed });
                (PlayerVisibleThing[] guard, PlayerCreatureSummary[] panel) = Army(Goblin);
                observation = Observe(map: ClosedGuardEarthMap(), rooms: GuardBaseOffers, things: guard, creatures: panel, tick: 101);
                break;
            case "take connector":
                player = ClosedPlayer();
                observation = Observe(map: HeroPrison, rooms: []);
                break;
            case "plan connector":
                player = ClosedPlayer();
                player.Apply(player.Strategy with { Dig = DigMode.Toward, DigTarget = new TilePos(5, 1) });
                observation = Observe(map: NoGoldDungeon(), rooms: [], gold: 1000);
                break;
            case "gold front tunnel":
                player = WithClosedLayout(GoldPlanner());
                observation = Observe(rooms: [], creatures: GoldWorkers(), gold: 0);
                break;
            case "gold seam":
                player = ClosedPlayer();
                player.Apply(player.Strategy with { Dig = DigMode.Frontier });
                observation = Observe(gold: 0, wageBill: 100);
                break;
            default:
                player = WithClosedLayout(Scouter());
                player.Apply(player.Strategy with { Dig = DigMode.GoldFirst, MaxOutstandingTags = 1,
                    PlanGoldRoutes = mechanism == "gold survey tunnel" });
                observation = Observe(map: ["RRRRRRRRRR", "R..#.dd??R", "R.H..R?RRR", "R....#???R", "R....R?RRR", "RRRRRRRRRR"],
                    rooms: [], tick: 1000, things: [HomeImp, .. Crew]);
                break;
        }
        PlayerDecision decision = player.Decide(observation);
        PlayerAction.TagArea[] marks = [.. decision.Actions.OfType<PlayerAction.TagArea>().Where(mark => !mark.Untag)];
        Assert.True(marks.Length > 0, string.Join("; ", decision.Thoughts.Select(thought => thought.Note)));
        Assert.All(marks, mark => Assert.Contains(decision.Thoughts, thought => thought.Routine == "dig purpose"
            && thought.Note.Contains(mechanism, StringComparison.Ordinal)
            && thought.Note.EndsWith($": mark {mark.From} to {mark.To}", StringComparison.Ordinal)));
    }

    [Fact]
    [Trait("R83", "dig-purpose")]
    public void ADeliveredScoutKeepsItsTunnelPurposeUntilExcavation()
    {
        string[] map = ["RRRRRRRRRR", "R..#.dd??R", "R.H..R?RRR", "R....#???R", "R....R?RRR", "RRRRRRRRRR"];
        CampaignPlayer player = WithClosedLayout(Scouter());
        player.Apply(player.Strategy with { Dig = DigMode.GoldFirst, PlanGoldRoutes = false, MaxOutstandingTags = 1 });
        player.Decide(Observe(map: map, rooms: [], tick: 1000, things: [HomeImp, .. Crew]));
        map[3] = "R....x???R";
        player.Decide(Observe(2, map: map, rooms: [], tick: 1004, hand: 1));
        PlayerVisibleThing scout = ImpAt(new TilePos(4, 3));
        player.Decide(Observe(3, map: map, rooms: [], tick: 1008, things: [scout, .. Crew]));
        PlayerDecision working = player.Decide(Observe(4, map: map, rooms: [], tick: 1012, things: [scout, .. Crew]));
        Assert.DoesNotContain(new PlayerAction.TagArea(new TilePos(5, 3), new TilePos(5, 3), Untag: true), working.Actions);
    }

    [Theory]
    [Trait("R83", "dig-purpose")]
    [InlineData(false, false, true)]
    [InlineData(false, true, true)]
    [InlineData(true, false, true)]
    [InlineData(false, false, false)]
    [InlineData(false, true, false)]
    [InlineData(true, false, false)]
    public void ARecoveredConnectorRetiresOnlyWhenItsGoalIsReached(bool take, bool ownedGoal, bool alternatePath)
    {
        CampaignPlayer player = ClosedPlayer(options => options with { StallWindowTicks = 100, RecoveryAttempts = 1, MaxActionsPerDecision = 1 });
        var goal = new TilePos(8, 2);
        player.Apply(player.Strategy with
        {
            Dig = take ? DigMode.GoldFirst : DigMode.Toward,
            DigTarget = take ? null : goal,
            TakeAt = take ? [goal] : [],
            RouteTake = take ? 1 : 0,
            TakeRooms = [],
        });
        string[] initial = ["RRRRRRRRRRR", "RRRRRRRRRRR", "R.H.####n#R", "R#########R", "RRRRRRRRRRR"];
        var oldMark = new PlayerAction.TagArea(new TilePos(4, 2), new TilePos(4, 2));
        Assert.Contains(oldMark, player.Decide(Observe(map: initial, rooms: [], tick: 0)).Actions);
        string[] marked = [.. initial];
        marked[2] = "R.H.x###n#R";
        PlayerDecision recovery = player.Decide(Observe(2, map: marked, rooms: [], tick: 100));
        Assert.Contains(oldMark with { Untag = true }, recovery.Actions);
        Assert.False(recovery.IsLimitation);
        string[] later = [.. initial];
        if (alternatePath)
        {
            later[3] = "R##.nnnnn#R";
            later[2] = ownedGoal ? "R.H.####.#R" : "R.H.####n#R";
        }
        Assert.False(player.Decide(Observe(3, map: later, rooms: [], tick: 150)).IsLimitation);
        PlayerDecision result = player.Decide(Observe(4, map: later, rooms: [], tick: 300));
        if (alternatePath)
        {
            result = player.Decide(Observe(5, map: later, rooms: [], tick: 450));
        }
        Assert.Equal(!alternatePath, result.IsLimitation);
        if (!alternatePath) { Assert.Contains("1 recoveries", result.Reason, StringComparison.Ordinal); }
    }

    [Theory]
    [Trait("R83", "dig-purpose")]
    [InlineData(PlayerReceiptStatus.Refused)]
    [InlineData(PlayerReceiptStatus.Cancelled)]
    public void ARejectedPositiveMarkDoesNotRemainPendingWithoutAnOfferedRetry(PlayerReceiptStatus status)
    {
        CampaignPlayer player = ClosedPlayer(options => options with { StallWindowTicks = 100, RecoveryAttempts = 0 });
        var goal = new TilePos(5, 1);
        player.Apply(player.Strategy with { Dig = DigMode.Toward, DigTarget = goal });
        string[] map = NoGoldDungeon();
        Assert.Single(player.Decide(Observe(map: map, rooms: [], gold: 1000, tick: 0)).Actions.OfType<PlayerAction.TagArea>());
        var receipt = new PlayerReceipt(new PlayerActionId(1), status, PlayerRefusalReason.NotOffered);
        var next = new PlayerObservation
        {
            Stamp = new PlayerStamp(Run, Me, new GameTick(150), new PlayerRevision(2)),
            Gold = new GoldAmount(1000),
            Tiles = Map(map),
            Receipts = [receipt],
            Offers = PlayerOffers.None,
        };
        PlayerDecision result = player.Decide(next);
        Assert.False(result.IsLimitation, result.Reason);
        Assert.Empty(result.Actions);
    }

    [Fact]
    [Trait("R83", "dig-purpose")]
    public void ACompletedConnectorKeepsCancellingItsOldTagAfterARefusedUntag()
    {
        CampaignPlayer player = ClosedPlayer(options => options with { StallWindowTicks = 100, RecoveryAttempts = 0, MaxActionsPerDecision = 1 });
        var goal = new TilePos(8, 2);
        var oldMark = new PlayerAction.TagArea(new TilePos(4, 2), new TilePos(4, 2));
        player.Apply(player.Strategy with { Dig = DigMode.Toward, DigTarget = goal, TakeRooms = [] });
        string[] initial = ["RRRRRRRRRRR", "RRRRRRRRRRR", "R.H.####n#R", "R#########R", "RRRRRRRRRRR"];
        Assert.Contains(oldMark, player.Decide(Observe(map: initial, rooms: [], tick: 0)).Actions);
        string[] completed = [.. initial];
        completed[2] = "R.H.x###n#R";
        completed[3] = "R##.nnnnn#R";
        PlayerAction.TagArea untag = oldMark with { Untag = true };
        Assert.Contains(untag, player.Decide(Observe(2, map: completed, rooms: [], tick: 10)).Actions);
        var refused = new PlayerReceipt(new PlayerActionId(2), PlayerReceiptStatus.Refused, PlayerRefusalReason.NotOffered);
        Assert.Contains(untag, player.Decide(Observe(3, map: completed, rooms: [], tick: 20, receipts: [refused])).Actions);
        completed[2] = initial[2];
        PlayerDecision result = player.Decide(Observe(4, map: completed, rooms: [], tick: 1000));
        Assert.False(result.IsLimitation, result.Reason);
        Assert.DoesNotContain(untag, result.Actions);
    }

}
