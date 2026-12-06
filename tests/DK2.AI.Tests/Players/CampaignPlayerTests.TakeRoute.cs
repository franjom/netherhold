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
    private static readonly TilePos TakeRouteGoal = new TilePos(10, 3);
    private static readonly TilePos TakeRouteBend = new TilePos(5, 2);
    private static readonly string[] SideRoute =
    [
        "RRRRRRRRRRRRR",
        "RRRRR??????RR",
        "RRRRR.RRRR?RR",
        "R..H...RRRpRR",
        "R.....RRRRRRR",
        "RRRRRRRRRRRRR",
    ];

    private static CampaignPlayer RoutePlayer(TilePos goal)
    {
        CampaignPlayer player = Player();
        player.Apply(player.Strategy with { TakeAt = [goal], TakeRooms = [], RouteTake = 1 });
        return player;
    }

    [Fact]
    public void ABlockedStraightApproachScoutsFromTheOwnedSideBend()
    {
        CampaignPlayer player = RoutePlayer(TakeRouteGoal);
        PlayerVisibleThing imp = Creature(0, 2, 3, Imp);
        PlayerDecision lift = player.Decide(Observe(map: SideRoute, rooms: [], things: [imp], tick: 100));
        Assert.Contains(new PlayerAction.PickUp(Handle(0)), lift.Actions);
        PlayerDecision drop = player.Decide(Observe(2, map: SideRoute, rooms: [], hand: 1, tick: 104));
        Assert.Contains(new PlayerAction.DropAt(TakeRouteBend), drop.Actions);
    }

    [Fact]
    public void ARouteUsesAnIntermediateNamedTakeBeforeSeekingItsFinalGoal()
    {
        CampaignPlayer player = Player();
        var destination = new TilePos(9, 1);
        player.Apply(player.Strategy with { TakeAt = [new TilePos(4, 3), TakeRouteGoal, destination], TakeRooms = [], RouteTake = 3 });
        PlayerVisibleThing imp = Creature(0, 2, 3, Imp);
        PlayerDecision towardWaypoint = player.Decide(Observe(map: SideRoute, rooms: [], things: [imp], tick: 100));
        Assert.Contains(new PlayerAction.PickUp(imp.Handle), towardWaypoint.Actions);
        Assert.Contains(towardWaypoint.Thoughts, thought => thought.Routine == "route-plan"
            && thought.Note.Contains("goal=(10,3)", StringComparison.Ordinal)
            && thought.Note.Contains("known=13x6:", StringComparison.Ordinal));
        Assert.Contains(new PlayerAction.DropAt(TakeRouteBend),
            player.Decide(Observe(2, map: SideRoute, rooms: [], hand: 1, tick: 104)).Actions);

        string[] claimed = [.. SideRoute];
        claimed[3] = claimed[3].Replace('p', '.');
        imp = new PlayerVisibleThing(Handle(0, 3), PlayerThingKind.Creature, imp.Tile, Me, PlayerThingActions.PickUp, Imp);
        PlayerDecision towardDestination = player.Decide(Observe(3, map: claimed, rooms: [], things: [imp], tick: 108));
        Assert.Contains(new PlayerAction.PickUp(imp.Handle), towardDestination.Actions);
        Assert.Contains(towardDestination.Thoughts, thought => thought.Routine == "route-plan"
            && thought.Note.Contains("goal=(9,1) from=(10,3)", StringComparison.Ordinal));
        Assert.Contains(new PlayerAction.DropAt(TakeRouteGoal),
            player.Decide(Observe(4, map: claimed, rooms: [], hand: 1, tick: 112)).Actions);
    }

    [Fact]
    public void AnOutOfRangeRouteIndexLeavesTheOrdinaryTakeAvailable()
    {
        PlayerVisibleThing imp = Creature(0, 2, 3, Imp);
        PlayerObservation observation = Observe(map: SideRoute, rooms: [], things: [imp], tick: 100);
        CampaignPlayer ordinary = Player();
        ordinary.Apply(ordinary.Strategy with { TakeAt = [new TilePos(4, 3), new TilePos(8, 1)], TakeRooms = [] });
        CampaignPlayer invalid = Player();
        invalid.Apply(ordinary.Strategy with { RouteTake = 3 });

        PlayerDecision expected = ordinary.Decide(observation);
        Assert.Contains(expected.Thoughts, thought => thought.Note.Contains("toward the room to take at (8,1)", StringComparison.Ordinal));
        Assert.Equal(expected.Thoughts, invalid.Decide(observation).Thoughts);
    }

    [Fact]
    public void ARouteSurveysAnotherFrontierWhileTheCheapestFogApproachIsOnCooldown()
    {
        string[] map =
        [
            "RRRRRRRRRRRRR",
            "RRRRR.?????RR",
            "RRRRR.RRRR?RR",
            "R..H...???pRR",
            "R.....RRRRRRR",
            "RRRRRRRRRRRRR",
        ];
        CampaignPlayer player = RoutePlayer(TakeRouteGoal);
        PlayerVisibleThing imp = Creature(0, 2, 3, Imp);
        Assert.Contains(new PlayerAction.PickUp(Handle(0)), player.Decide(Observe(map: map, rooms: [], things: [imp], tick: 100)).Actions);
        Assert.Contains(new PlayerAction.DropAt(new TilePos(6, 3)), player.Decide(Observe(2, map: map, rooms: [], hand: 1, tick: 104)).Actions);

        PlayerDecision alternate = player.Decide(Observe(3, map: map, rooms: [], things: [Creature(0, 2, 3, Imp)], tick: 120));
        Assert.Contains(new PlayerAction.PickUp(Handle(0)), alternate.Actions);
        Assert.Contains(new PlayerAction.DropAt(TakeRouteBend), player.Decide(Observe(4, map: map, rooms: [], hand: 1, tick: 124)).Actions);
    }

    [Fact]
    public void AScoutingImpIsNotDroppedWhenAnEnemyAppearsAtTheBend()
    {
        CampaignPlayer player = RoutePlayer(TakeRouteGoal);
        PlayerVisibleThing imp = Creature(0, 2, 3, Imp);
        PlayerDecision lift = player.Decide(Observe(map: SideRoute, rooms: [], things: [imp], tick: 100));
        Assert.Contains(new PlayerAction.PickUp(Handle(0)), lift.Actions);
        string[] map = [.. SideRoute];
        map[1] = "RRRRRe?????RR";
        var enemy = new PlayerVisibleThing(Handle(8, 2), PlayerThingKind.Creature, new TilePos(5, 1), Heroes, PlayerThingActions.None, Goblin);
        PlayerDecision drop = player.Decide(Observe(2, map: map, rooms: [], hand: 1, things: [enemy], tick: 104));
        Assert.DoesNotContain(new PlayerAction.DropAt(TakeRouteBend), drop.Actions);
        Assert.Empty(drop.Actions.OfType<PlayerAction.DropAt>());
    }

    [Fact]
    public void ARouteWithNoMappedPassageSurveysAnOwnedFrontierInstead()
    {
        string[] map = [.. SideRoute];
        map[1] = "RRRRR?RRRRRRR";
        map[2] = "RRRRR.RRRRRRR";
        PlayerVisibleThing imp = Creature(0, 2, 3, Imp);
        CampaignPlayer player = RoutePlayer(TakeRouteGoal);
        Assert.Contains(new PlayerAction.PickUp(Handle(0)), player.Decide(Observe(map: map, rooms: [], things: [imp], tick: 100)).Actions);
        Assert.Contains(new PlayerAction.DropAt(TakeRouteBend), player.Decide(Observe(2, map: map, rooms: [], hand: 1, tick: 104)).Actions);
    }

    [Fact]
    public void AClaimingImpUsesTheLastVisibleNeutralTileBeforeFog()
    {
        string[] map = ["RRRRRRRRRRRRRR", "R..H....nnn??R", "RRRRRRRRRRRRRR"];
        CampaignPlayer player = RoutePlayer(new TilePos(12, 1));
        PlayerVisibleThing imp = Creature(0, 2, 1, Imp);
        Assert.Contains(new PlayerAction.PickUp(Handle(0)), player.Decide(Observe(map: map, rooms: [], things: [imp], tick: 100)).Actions);
        Assert.Contains(new PlayerAction.DropAt(new TilePos(10, 1)), player.Decide(Observe(2, map: map, rooms: [], hand: 1, tick: 104)).Actions);
    }

    [Fact]
    public void AClaimingImpDoesNotTreatGroundWithNoVisibleOwnerAsNeutral()
    {
        string[] map = ["RRRRRRRRRRRRRR", "R..H....ddd??R", "RRRRRRRRRRRRRR"];
        CampaignPlayer player = RoutePlayer(new TilePos(12, 1));
        PlayerVisibleThing imp = Creature(0, 2, 1, Imp);
        Assert.Contains(new PlayerAction.PickUp(Handle(0)), player.Decide(Observe(map: map, rooms: [], things: [imp], tick: 100)).Actions);
        PlayerDecision drop = player.Decide(Observe(2, map: map, rooms: [], hand: 1, tick: 104));
        Assert.Contains(new PlayerAction.DropAt(new TilePos(7, 1)), drop.Actions);
    }

    [Fact]
    public void AClaimingImpReturnsToOwnedFloorWhenADoorCutsTheRoute()
    {
        string[] map = ["RRRRRRRRRRRRRR", "R..H....nnn??R", "RRRRRRRRRRRRRR"];
        CampaignPlayer player = RoutePlayer(new TilePos(12, 1));
        PlayerVisibleThing imp = Creature(0, 2, 1, Imp);
        Assert.Contains(new PlayerAction.PickUp(Handle(0)), player.Decide(Observe(map: map, rooms: [], things: [imp], tick: 100)).Actions);
        var door = new PlayerVisibleDoor(new TilePos(9, 1), 1, Heroes, Locked: true);
        PlayerDecision drop = player.Decide(Observe(2, map: map, rooms: [], hand: 1, doors: [door], tick: 104));
        Assert.DoesNotContain(new PlayerAction.DropAt(new TilePos(10, 1)), drop.Actions);
        Assert.Single(drop.Actions.OfType<PlayerAction.DropAt>());
    }

    [Fact]
    public void AnImpOnTheRouteIsTakenOutOfAVisibleTrapsReach()
    {
        string[] map = ["RRRRRRRRRRRRRR", "R..H....nnn??R", "RRRRRRRRRRRRRR"];
        CampaignPlayer player = RoutePlayer(new TilePos(12, 1));
        PlayerVisibleThing imp = Creature(0, 8, 1, Imp);
        var trap = new PlayerVisibleTrap(new TilePos(10, 1), 14, Heroes, ReachTiles: 2);
        PlayerDecision lift = player.Decide(Observe(map: map, rooms: [], things: [imp], enemyTraps: [trap], tick: 100));
        Assert.Contains(new PlayerAction.PickUp(imp.Handle), lift.Actions);

        PlayerDecision release = player.Decide(Observe(2, map: map, rooms: [], hand: 1, enemyTraps: [trap], tick: 104));
        PlayerAction.DropAt drop = Assert.Single(release.Actions.OfType<PlayerAction.DropAt>());
        Assert.InRange(drop.Tile.X, 1, 7);
        Assert.Equal(1, drop.Tile.Y);
    }

    [Fact]
    public void ARepeatedRouteImpRescueWaitsForTheRetryInterval()
    {
        string[] map = ["RRRRRRRRRRRRRR", "R..H....nnn??R", "RRRRRRRRRRRRRR"];
        CampaignPlayer player = RoutePlayer(new TilePos(12, 1));
        var trap = new PlayerVisibleTrap(new TilePos(10, 1), 14, Heroes, ReachTiles: 2);
        PlayerVisibleThing imp = Creature(0, 8, 1, Imp);
        Assert.Contains(new PlayerAction.PickUp(imp.Handle),
            player.Decide(Observe(map: map, rooms: [], things: [imp], enemyTraps: [trap], tick: 100)).Actions);
        Assert.Single(player.Decide(Observe(2, map: map, rooms: [], hand: 1, enemyTraps: [trap], tick: 104)).Actions.OfType<PlayerAction.DropAt>());

        var returning = new PlayerVisibleThing(Handle(0, 3), PlayerThingKind.Creature, new TilePos(9, 1), Me, PlayerThingActions.PickUp, Imp);
        PlayerDecision immediate = player.Decide(Observe(3, map: map, rooms: [], things: [returning], enemyTraps: [trap], tick: 112));
        Assert.DoesNotContain(new PlayerAction.PickUp(returning.Handle), immediate.Actions);

        returning = new PlayerVisibleThing(Handle(0, 4), PlayerThingKind.Creature, returning.Tile, Me, PlayerThingActions.PickUp, Imp);
        PlayerDecision later = player.Decide(Observe(4, map: map, rooms: [], things: [returning], enemyTraps: [trap], tick: 220));
        Assert.Contains(new PlayerAction.PickUp(returning.Handle), later.Actions);
    }

    [Fact]
    public void ASurveyIsNotRepeatedWhileTheVisibleEdgeIsUnchanged()
    {
        CampaignPlayer player = RoutePlayer(TakeRouteGoal);
        PlayerVisibleThing imp = Creature(0, 2, 3, Imp);
        Assert.Contains(new PlayerAction.PickUp(Handle(0)), player.Decide(Observe(map: SideRoute, rooms: [], things: [imp], tick: 100)).Actions);
        Assert.Contains(new PlayerAction.DropAt(TakeRouteBend), player.Decide(Observe(2, map: SideRoute, rooms: [], hand: 1, tick: 104)).Actions);
        imp = new PlayerVisibleThing(Handle(0, 3), PlayerThingKind.Creature, imp.Tile, Me, PlayerThingActions.PickUp, Imp);
        PlayerDecision repeat = player.Decide(Observe(3, map: SideRoute, rooms: [], things: [imp], tick: 245));
        Assert.DoesNotContain(new PlayerAction.PickUp(imp.Handle), repeat.Actions);

        imp = new PlayerVisibleThing(Handle(0, 4), PlayerThingKind.Creature, imp.Tile, Me, PlayerThingActions.PickUp, Imp);
        PlayerDecision later = player.Decide(Observe(4, map: SideRoute, rooms: [], things: [imp], tick: 1305));
        Assert.DoesNotContain(new PlayerAction.PickUp(imp.Handle), later.Actions);

        string[] revealed = [.. SideRoute];
        revealed[1] = "RRRRR?R????RR";
        imp = new PlayerVisibleThing(Handle(0, 5), PlayerThingKind.Creature, imp.Tile, Me, PlayerThingActions.PickUp, Imp);
        PlayerDecision changed = player.Decide(Observe(5, map: revealed, rooms: [], things: [imp], tick: 1450));
        Assert.Contains(new PlayerAction.PickUp(imp.Handle), changed.Actions);
    }

    [Fact]
    public void AnImpReturnedHomeDoesNotSpendTheSurveysRetry()
    {
        CampaignPlayer player = RoutePlayer(TakeRouteGoal);
        PlayerVisibleThing imp = Creature(0, 2, 3, Imp);
        Assert.Contains(new PlayerAction.PickUp(imp.Handle),
            player.Decide(Observe(map: SideRoute, rooms: [], things: [imp], tick: 100)).Actions);
        var door = new PlayerVisibleDoor(TakeRouteBend, 1, Me, Locked: false);
        PlayerAction.DropAt returned = Assert.Single(player.Decide(Observe(2, map: SideRoute, rooms: [], hand: 1, doors: [door], tick: 104))
            .Actions.OfType<PlayerAction.DropAt>());
        Assert.NotEqual(TakeRouteBend, returned.Tile);

        imp = new PlayerVisibleThing(Handle(0, 3), PlayerThingKind.Creature, imp.Tile, Me, PlayerThingActions.PickUp, Imp);
        Assert.Contains(new PlayerAction.PickUp(imp.Handle),
            player.Decide(Observe(3, map: SideRoute, rooms: [], things: [imp], tick: 125)).Actions);
    }

    [Fact]
    public void AClaimStepWithRepeatedUnsafeLandingsIsNotRetriedImmediately()
    {
        string[] map = ["RRRRRRRRRRRRR", "R..H...nnnpRR", "RRRRRRRRRRRRR"];
        var goal = new TilePos(10, 1);
        CampaignPlayer player = RoutePlayer(goal);
        PlayerVisibleThing imp = Creature(0, 2, 1, Imp);
        Assert.Contains(new PlayerAction.PickUp(imp.Handle),
            player.Decide(Observe(map: map, rooms: [], things: [imp], tick: 100)).Actions);
        var blocked = new PlayerVisibleDoor(new TilePos(6, 1), 1, Me, Locked: false);
        PlayerDecision returned = player.Decide(Observe(2, map: map, rooms: [], hand: 1, doors: [blocked], tick: 104));
        Assert.InRange(Assert.Single(returned.Actions.OfType<PlayerAction.DropAt>()).Tile.X, 1, 5);

        imp = new PlayerVisibleThing(Handle(0, 3), PlayerThingKind.Creature, imp.Tile, Me, PlayerThingActions.PickUp, Imp);
        Assert.Contains(new PlayerAction.PickUp(imp.Handle),
            player.Decide(Observe(3, map: map, rooms: [], things: [imp], tick: 225)).Actions);
        returned = player.Decide(Observe(4, map: map, rooms: [], hand: 1, doors: [blocked], tick: 229));
        Assert.InRange(Assert.Single(returned.Actions.OfType<PlayerAction.DropAt>()).Tile.X, 1, 5);

        imp = new PlayerVisibleThing(Handle(0, 5), PlayerThingKind.Creature, imp.Tile, Me, PlayerThingActions.PickUp, Imp);
        Assert.DoesNotContain(new PlayerAction.PickUp(imp.Handle),
            player.Decide(Observe(5, map: map, rooms: [], things: [imp], tick: 350)).Actions);
    }

    [Fact]
    public void ANewRouteClaimCountsAsProgressWhenAnotherTileWasLost()
    {
        string[] map = ["RRRRRRRRRRRRR", "R..H...nnnpRR", "RxRRRRRRRRRRR"];
        CampaignPlayer player = RoutePlayer(new TilePos(10, 1));
        player.Decide(Observe(map: map, rooms: [], tick: 100));

        map[1] = "Rn.H....nnpRR";
        PlayerDecision decision = player.Decide(Observe(2, map: map, rooms: [], tick: 1301));
        Assert.DoesNotContain(decision.Thoughts, note => note.Routine == "recover");
    }

    [Fact]
    public void ARouteImpDoesNotPickAnOwnedDoorAsItsLanding()
    {
        var door = new PlayerVisibleDoor(TakeRouteBend, 1, Me, Locked: false);
        PlayerVisibleThing imp = Creature(0, 2, 3, Imp);
        PlayerDecision decision = RoutePlayer(TakeRouteGoal).Decide(Observe(map: SideRoute, rooms: [], things: [imp], doors: [door], tick: 100));
        Assert.DoesNotContain(new PlayerAction.PickUp(Handle(0)), decision.Actions);
    }

    [Fact]
    public void ARefusedRouteDropKeepsTheWorkerSafetyCheck()
    {
        CampaignPlayer player = RoutePlayer(TakeRouteGoal);
        PlayerVisibleThing imp = Creature(0, 2, 3, Imp);
        PlayerDecision lift = player.Decide(Observe(map: SideRoute, rooms: [], things: [imp], tick: 100));
        Assert.Contains(new PlayerAction.PickUp(Handle(0)), lift.Actions);
        Assert.Contains(new PlayerAction.DropAt(TakeRouteBend),
            player.Decide(Observe(2, map: SideRoute, rooms: [], hand: 1, tick: 104)).Actions);
        var enemy = new PlayerVisibleThing(Handle(8, 3), PlayerThingKind.Creature, new TilePos(5, 1), Heroes, PlayerThingActions.None, Goblin);
        PlayerDecision refused = player.Decide(Observe(3, map: SideRoute, rooms: [], hand: 1, things: [enemy], tick: 108));
        Assert.Empty(refused.Actions.OfType<PlayerAction.DropAt>());
    }

    [Fact]
    public void MarksTheRockOnTheRouteBeforeAnUnconnectedNearerRock()
    {
        string[] map = [.. SideRoute];
        map[1] = "RRRRR#eeeeeRR";
        map[2] = "RRRRR.RRRReRR";
        map[3] = "R..H...#RRpRR";
        PlayerDecision dig = RoutePlayer(TakeRouteGoal).Decide(Observe(map: map, rooms: [], tick: 100));
        Assert.Equal(new TilePos(5, 1), dig.Actions.OfType<PlayerAction.TagArea>().First().From);
    }

    [Fact]
    public void MarksTheRockOnTheRouteWhenAllDigSlotsAreUsed()
    {
        string[] map = [.. SideRoute];
        map[1] = "RRRRR#eeeeeRR";
        map[2] = "RRRRR.RRRReRR";
        map[4] = "R.x...RRRRRRR";
        CampaignPlayer player = RoutePlayer(TakeRouteGoal);
        player.Apply(player.Strategy with { MaxOutstandingTags = 1 });
        PlayerDecision decision = player.Decide(Observe(map: map, rooms: [], tick: 100));
        var oldMark = new TilePos(2, 4);
        var next = new TilePos(5, 1);
        Assert.Contains(new PlayerAction.TagArea(oldMark, oldMark, Untag: true), decision.Actions);
        Assert.Contains(new PlayerAction.TagArea(next, next), decision.Actions);
    }

    [Fact]
    public void MarksTheRockOnTheRouteBeyondVisibleOpenGroundBeforeItIsClaimed()
    {
        string[] map = [.. SideRoute];
        map[1] = "RRRRRe#eeeeRR";
        map[2] = "RRRRR.RRRReRR";
        PlayerDecision dig = RoutePlayer(TakeRouteGoal).Decide(Observe(map: map, rooms: [], tick: 100));
        var next = new TilePos(6, 1);
        Assert.Contains(new PlayerAction.TagArea(next, next), dig.Actions);
    }

    [Fact]
    public void AMarkedRouteExcavationGetsAnImpFromOutsideTheFrontier()
    {
        string[] map = [.. SideRoute];
        map[1] = "RRRRRxeeeeeRR";
        map[2] = "RRRRR.RRRReRR";
        PlayerVisibleThing imp = Creature(0, 2, 3, Imp);
        CampaignPlayer player = RoutePlayer(TakeRouteGoal);
        PlayerDecision lift = player.Decide(Observe(map: map, rooms: [], things: [imp], tick: 100));
        Assert.Contains(new PlayerAction.PickUp(Handle(0)), lift.Actions);
        PlayerDecision drop = player.Decide(Observe(2, map: map, rooms: [], hand: 1, tick: 104));
        Assert.Contains(new PlayerAction.DropAt(TakeRouteBend), drop.Actions);
    }

    [Fact]
    public void BridgesTheNamedRouteEvenWithAnOutstandingMarkElsewhere()
    {
        string[] map = ["RRRRRRRRRRRRR", "RRxRRRRRRRRRR", "R..H..wwwwpRR", "RRRRRRRRRRRRR"];
        PlayerRoomOffer[] rooms = [new PlayerRoomOffer(RoomTypeId.WoodenBridge, new GoldAmount(100), true)];
        PlayerDecision decision = RoutePlayer(new TilePos(10, 2)).Decide(Observe(map: map, rooms: rooms, tick: 100));
        PlayerAction.BuildRoom span = Assert.Single(decision.Actions.OfType<PlayerAction.BuildRoom>());
        Assert.Equal(new PlayerAction.BuildRoom(RoomTypeId.WoodenBridge, new TilePos(6, 2), new TilePos(9, 2)), span);
    }

    [Fact]
    public void AnUnbuiltRouteBridgeIsRetriedAfterTheAttemptExpires()
    {
        string[] map = ["RRRRRRRRRRRRR", "RRxRRRRRRRRRR", "R..H..wwwwpRR", "RRRRRRRRRRRRR"];
        PlayerRoomOffer[] rooms = [new PlayerRoomOffer(RoomTypeId.WoodenBridge, new GoldAmount(100), true)];
        CampaignPlayer player = RoutePlayer(new TilePos(10, 2));
        Assert.Single(player.Decide(Observe(map: map, rooms: rooms, tick: 100)).Actions.OfType<PlayerAction.BuildRoom>());
        Assert.Empty(player.Decide(Observe(2, map: map, rooms: rooms, tick: 200)).Actions.OfType<PlayerAction.BuildRoom>());
        Assert.Single(player.Decide(Observe(3, map: map, rooms: rooms, tick: 505)).Actions.OfType<PlayerAction.BuildRoom>());
    }

    [Fact]
    public void AVisibleDoorOnTheSideRouteGetsAFitPartyAtTheBend()
    {
        string[] map = [.. SideRoute];
        map[1] = "RRRRReeeeeeRR";
        map[2] = "RRRRR.RRRReRR";
        var door = new PlayerVisibleDoor(new TilePos(5, 1), 1, Heroes, Locked: true);
        PlayerVisibleThing[] fighters =
        [
            Creature(0, 1, 3, Goblin) with { Level = 3 },
            Creature(1, 2, 3, Goblin) with { Level = 3 },
            Creature(2, 3, 4, Goblin) with { Level = 3 },
        ];
        CampaignPlayer player = RoutePlayer(TakeRouteGoal);
        PlayerDecision lift = player.Decide(Observe(map: map, rooms: [], things: fighters, creatures: Fit(fighters), doors: [door], tick: 100));
        Assert.Equal(3, lift.Actions.OfType<PlayerAction.PickUp>().Count());
        PlayerDecision drop = player.Decide(Observe(2, map: map, rooms: [], doors: [door], hand: 3, tick: 104));
        Assert.Equal(3, drop.Actions.OfType<PlayerAction.DropAt>().Count(a => a.Tile == TakeRouteBend));
    }
}
