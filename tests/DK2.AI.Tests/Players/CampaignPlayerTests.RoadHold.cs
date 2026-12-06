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
    private static readonly TilePos RoadPost = new TilePos(2, 2);

    private static CampaignPlayer RoadKeeper(TilePos? castle = null)
    {
        CampaignPlayer player = Attacker();
        player.Apply(player.Strategy with
        {
            AttackAt = new TilePos(5, 5),
            AttackThen = [castle ?? Objective],
            RoadHoldParty = 1,
            TakeAt = [RoadPost],
            FollowUpPursuit = Lord,
        });
        return player;
    }

    [Fact]
    public void BuildsTheGuardRoomAtTheRoadPostFromGoldBeyondPayday()
    {
        PlayerRoomOffer[] rooms = [new PlayerRoomOffer(RoomTypeId.GuardRoom, new GoldAmount(100), true)];
        PlayerDecision shortGold = RoadKeeper().Decide(Observe(map: Dungeon, rooms: rooms, wageBill: 1_000, gold: 1_000));
        Assert.DoesNotContain(shortGold.Actions.OfType<PlayerAction.BuildRoom>(), a => a.Room == RoomTypeId.GuardRoom);

        PlayerDecision funded = RoadKeeper().Decide(Observe(map: Dungeon, rooms: rooms, wageBill: 1_000, gold: 5_000));
        PlayerAction.BuildRoom room = Assert.Single(funded.Actions.OfType<PlayerAction.BuildRoom>(), a => a.Room == RoomTypeId.GuardRoom);
        Assert.Equal(RoadPost, room.From);
    }

    [Fact]
    public void ElectiveTrainingLeavesTheGuardRoomPatrolInPlace()
    {
        string[] map = [.. Dungeon];
        map[2] = "R#J......#R";
        map[7] = "R#......G#R";
        CampaignPlayer player = RoadKeeper();
        player.Apply(player.Strategy with { UseRooms = [RoomTypeId.TrainingRoom], UseRoomMinGold = 0 });
        PlayerVisibleThing guard = Creature(0, 2, 2, Skeleton);
        PlayerVisibleThing patrol = Creature(1, 3, 2, Skeleton);
        PlayerCreatureSummary[] panel =
        [
            new PlayerCreatureSummary(Skeleton, guard.Tile, false, guard.Handle, Level: 4, Petals: 6),
            new PlayerCreatureSummary(Skeleton, patrol.Tile, false, patrol.Handle, Level: 2, Petals: 6),
        ];
        PlayerDecision next = player.Decide(Observe(map: map, rooms: [], things: [guard, patrol], creatures: panel, gold: 50_000,
            owned: [new PlayerRoomSummary(RoomTypeId.TrainingRoom, 1, 0, 0)], tick: 100));
        Assert.DoesNotContain(new PlayerAction.PickUp(patrol.Handle), next.Actions);
    }

    [Fact]
    public void PostsAFighterBeforeTheCastleWaveAndLeavesTheGarrisonInPlace()
    {
        CampaignPlayer player = RoadKeeper();
        (PlayerVisibleThing[] things, PlayerCreatureSummary[] creatures) = Army(Goblin, Goblin, Goblin, Goblin);
        PlayerDecision lift = player.Decide(Observe(map: Dungeon, rooms: [], things: things, creatures: creatures, tick: 101));
        Assert.Single(lift.Actions.OfType<PlayerAction.PickUp>());

        PlayerDecision drop = player.Decide(Observe(2, map: Dungeon, rooms: [], hand: 1, tick: 105));
        Assert.Equal(new PlayerAction.DropAt(RoadPost), Assert.Single(drop.Actions.OfType<PlayerAction.DropAt>()));

        (things, creatures) = ArmyAt(3, Goblin, Goblin, Goblin, Goblin, Goblin, Goblin, Goblin);
        var guard = new PlayerVisibleThing(Handle(90, 3), PlayerThingKind.Creature, RoadPost, Me, PlayerThingActions.PickUp, Skeleton);
        var flower = new PlayerCreatureSummary(Skeleton, RoadPost, false, guard.Handle, Level: 6, Petals: 6);
        PlayerDecision wave = player.Decide(Observe(3, map: Dungeon, rooms: [], things: [guard, .. things], creatures: [flower, .. creatures], tick: 109));
        Assert.Equal(4, wave.Actions.OfType<PlayerAction.PickUp>().Count());
        Assert.DoesNotContain(new PlayerAction.PickUp(guard.Handle), wave.Actions);
        Assert.Contains("attack on", AttackNote(wave));
    }

    [Fact]
    public void TheRoadPartyPostsTheStrongerFightersAndDropsTogether()
    {
        CampaignPlayer player = RoadKeeper();
        var portal = new TilePos(3, 6);
        player.Apply(player.Strategy with { RoadHoldParty = 3, RouteTake = 1, TakeAt = [portal, RoadPost] });
        string[] map = [.. Dungeon];
        map[6] = "R#.U.....#R";
        (PlayerVisibleThing[] army, PlayerCreatureSummary[] summaries) = Army(Goblin, Goblin, Goblin, Goblin);
        var recruit = new PlayerVisibleThing(Handle(90), PlayerThingKind.Creature, portal, Me, PlayerThingActions.PickUp, Goblin)
        { Level = 1 };
        var flower = new PlayerCreatureSummary(Goblin, portal, false, recruit.Handle, Level: 1, Petals: 6);

        PlayerDecision lift = player.Decide(Observe(map: map, rooms: [], things: [.. army, recruit], creatures: [.. summaries, flower], tick: 101));
        PlayerAction.PickUp[] picks = [.. lift.Actions.OfType<PlayerAction.PickUp>()];
        Assert.Equal(3, picks.Length);
        Assert.DoesNotContain(new PlayerAction.PickUp(recruit.Handle), picks);

        PlayerDecision drop = player.Decide(Observe(2, map: map, rooms: [], hand: 3, tick: 105));
        Assert.Equal(3, drop.Actions.OfType<PlayerAction.DropAt>().Count(action => action.Tile == RoadPost));
    }

    [Fact]
    public void TheRoadPartyPrefersAFearlessFighterThatCanHoldThePost()
    {
        CampaignPlayer player = RoadKeeper();
        (PlayerVisibleThing[] army, PlayerCreatureSummary[] summaries) = Army(Goblin, Skeleton);
        summaries[0] = summaries[0] with { Level = 4 };

        PlayerDecision lift = player.Decide(Observe(map: Dungeon, rooms: [], things: army, creatures: summaries, tick: 101));

        Assert.Equal(new PlayerAction.PickUp(army[1].Handle), Assert.Single(lift.Actions.OfType<PlayerAction.PickUp>()));
    }

    [Fact]
    public void DoesNotMarkTheCastleDoorWhileTheRoadPostIsUnclaimed()
    {
        var castle = new TilePos(9, 5);
        string[] map = [.. Dungeon.Select(row => row.Replace('#', 'R').Replace('$', 'R'))];
        map[2] = "RRe......RR";
        map[5] = "RR...H...#R";
        PlayerDecision decision = RoadKeeper(castle).Decide(Observe(map: map, rooms: []));
        Assert.DoesNotContain(decision.Actions.OfType<PlayerAction.TagArea>(), mark => mark.From == castle);
    }

    [Fact]
    public void RecallsAWanderingFighterFromTheClosedCastleApproach()
    {
        var castle = new TilePos(9, 5);
        string[] map = [.. Dungeon];
        map[2] = "R#e......#R";
        PlayerDecision lift = RoadKeeper(castle).Decide(Observe(map: map, rooms: [], things: [Creature(0, 8, 5, Goblin)]));
        Assert.Contains(new PlayerAction.PickUp(Handle(0)), lift.Actions);
        Assert.Contains(lift.Thoughts, thought => thought.Routine == "hand" && thought.Note.Contains("recall fighters", StringComparison.Ordinal));
    }

    [Fact]
    public void ClearsAnExistingCastleMarkBeforeTheRoadIsHeld()
    {
        var castle = new TilePos(9, 5);
        string[] map = [.. Dungeon];
        map[2] = "R#e......#R";
        map[5] = "R#...H...xR";
        PlayerDecision decision = RoadKeeper(castle).Decide(Observe(map: map, rooms: []));
        Assert.Contains(new PlayerAction.TagArea(castle, castle, Untag: true), decision.Actions);
    }

    [Fact]
    public void ReplacesAMissingGuardBeforeTheCastleWave()
    {
        CampaignPlayer player = RoadKeeper();
        var guard = new PlayerVisibleThing(Handle(90), PlayerThingKind.Creature, RoadPost, Me, PlayerThingActions.PickUp, Skeleton);
        var flower = new PlayerCreatureSummary(Skeleton, RoadPost, false, guard.Handle, Level: 6, Petals: 6);
        player.Decide(Observe(map: Dungeon, rooms: [], things: [guard], creatures: [flower], tick: 101));

        (PlayerVisibleThing[] things, PlayerCreatureSummary[] creatures) = ArmyAt(2, Goblin, Goblin, Goblin, Goblin);
        PlayerDecision decision = player.Decide(Observe(2, map: Dungeon, rooms: [], things: things, creatures: creatures, tick: 105));
        Assert.Single(decision.Actions.OfType<PlayerAction.PickUp>());
        Assert.Contains("for the road", AttackNote(decision));
    }

    [Fact]
    public void PostsOnOwnedFloorIfRoomFundsNeverBecomeAvailable()
    {
        CampaignPlayer player = RoadKeeper();
        PlayerRoomOffer[] rooms = [new PlayerRoomOffer(RoomTypeId.GuardRoom, new GoldAmount(100), true)];
        player.Decide(Observe(map: Dungeon, rooms: rooms, wageBill: 1_000, gold: 1_000, tick: 101));

        (PlayerVisibleThing[] things, PlayerCreatureSummary[] creatures) = ArmyAt(2, Goblin, Goblin, Goblin, Goblin);
        PlayerDecision decision = player.Decide(Observe(2, map: Dungeon, rooms: rooms, wageBill: 1_000, gold: 1_000,
            things: things, creatures: creatures, tick: 505));
        Assert.Single(decision.Actions.OfType<PlayerAction.PickUp>());
        Assert.DoesNotContain(decision.Actions.OfType<PlayerAction.BuildRoom>(), a => a.Room == RoomTypeId.GuardRoom);
        Assert.Contains("for the road", AttackNote(decision));
    }

    [Fact]
    public void ARefusedCastleWaveDoesNotOpenTheRoadIfTheGuardLeaves()
    {
        CampaignPlayer player = RoadKeeper();
        (PlayerVisibleThing[] things, PlayerCreatureSummary[] creatures) = Army(Goblin, Goblin, Goblin, Goblin, Goblin, Goblin, Goblin);
        var guard = new PlayerVisibleThing(Handle(90), PlayerThingKind.Creature, RoadPost, Me, PlayerThingActions.PickUp, Skeleton);
        var flower = new PlayerCreatureSummary(Skeleton, RoadPost, false, guard.Handle, Level: 6, Petals: 6);
        PlayerDecision lift = player.Decide(Observe(map: Dungeon, rooms: [], things: [guard, .. things], creatures: [flower, .. creatures], tick: 101));
        Assert.Equal(4, lift.Actions.OfType<PlayerAction.PickUp>().Count());
        guard = new PlayerVisibleThing(Handle(90, 2), PlayerThingKind.Creature, RoadPost, Me, PlayerThingActions.PickUp, Skeleton);
        PlayerDecision release = player.Decide(Observe(2, map: Dungeon, rooms: [], hand: 4, things: [guard],
            creatures: [flower with { Handle = guard.Handle }], tick: 105));
        Assert.Equal(4, release.Actions.OfType<PlayerAction.DropAt>().Count());

        PlayerDecision refused = player.Decide(Observe(3, map: Dungeon, rooms: [], hand: 4, tick: 109));
        Assert.Single(refused.Actions.OfType<PlayerAction.DropAt>());
        Assert.Contains("near home", AttackNote(refused));
    }

    [Fact]
    public void AVisibleEnemyCannotDrawTheAttackBeforeTheRoadIsHeld()
    {
        string[] map = [.. Dungeon];
        map[2] = "R#e......#R";
        (PlayerVisibleThing[] things, PlayerCreatureSummary[] creatures) = Army(Goblin, Goblin, Goblin, Goblin);
        PlayerDecision decision = RoadKeeper().Decide(Observe(map: map, rooms: [],
            things: [.. things, EnemyLord(1, new TilePos(8, 2))], creatures: creatures));
        Assert.Empty(decision.Actions.OfType<PlayerAction.PickUp>());
    }

    [Theory]
    [InlineData(1, 6, 4)]
    [InlineData(8, 5, 4)]
    [InlineData(8, 6, 5)]
    public void RoadStrengthUsesGuardLevelsAndHealthAgainstTheVisibleLord(int level, int petals, int lordLevel)
    {
        CampaignPlayer player = RoadKeeper();
        var guard = new PlayerVisibleThing(Handle(91), PlayerThingKind.Creature, RoadPost, Me, PlayerThingActions.PickUp, Skeleton);
        var flower = new PlayerCreatureSummary(Skeleton, RoadPost, false, guard.Handle, Level: level, Petals: petals);
        PlayerVisibleThing lord = EnemyLord(1, Objective) with { Level = lordLevel };
        PlayerDecision decision = player.Decide(Observe(map: Dungeon, rooms: [], things: [guard, lord], creatures: [flower], tick: 101));

        Assert.DoesNotContain(decision.Thoughts, note => note.Routine == "hold" && note.Note.StartsWith("road held", StringComparison.Ordinal));
    }
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OnlyTheBuiltRoadTrapSuppliesTheMissingStrength(bool built)
    {
        CampaignPlayer player = RoadKeeper();
        string[] map = [.. Dungeon];
        map[1] = "R####k####R";
        var trap = new PlayerVisibleTrap(new TilePos(5, 1), 3, Me, 3);
        var guard = new PlayerVisibleThing(Handle(91), PlayerThingKind.Creature, RoadPost, Me, PlayerThingActions.PickUp, Skeleton);
        var flower = new PlayerCreatureSummary(Skeleton, RoadPost, false, guard.Handle, Level: 9, Petals: 6);
        PlayerDecision decision = player.Decide(Observe(map: map, rooms: [], things: [guard, EnemyLord(1, Objective)],
            creatures: [flower], tick: 101, ownBuiltTraps: built ? [trap] : []));

        Assert.Equal(built, decision.Thoughts.Any(note => note.Routine == "hold" && note.Note.StartsWith("road held", StringComparison.Ordinal)));
    }
    [Fact]
    public void EnoughBuiltTrapsStillNeedALiveGuardOnTheRoad()
    {
        CampaignPlayer player = RoadKeeper();
        PlayerVisibleTrap[] traps =
        [
            new PlayerVisibleTrap(new TilePos(5, 1), 3, Me, 3),
            new PlayerVisibleTrap(new TilePos(5, 2), 3, Me, 3),
        ];
        (PlayerVisibleThing[] things, PlayerCreatureSummary[] creatures) = Army(Goblin);
        PlayerDecision lift = player.Decide(Observe(map: Dungeon, rooms: [], things: things, creatures: creatures,
            tick: 101, ownBuiltTraps: traps));

        Assert.Equal(new PlayerAction.PickUp(things[0].Handle), Assert.Single(lift.Actions.OfType<PlayerAction.PickUp>()));
        Assert.DoesNotContain(lift.Thoughts, note => note.Routine == "hold" && note.Note.StartsWith("road held", StringComparison.Ordinal));

        PlayerDecision drop = player.Decide(Observe(2, map: Dungeon, rooms: [], hand: 1, tick: 105, ownBuiltTraps: traps));
        Assert.Equal(new PlayerAction.DropAt(RoadPost), Assert.Single(drop.Actions.OfType<PlayerAction.DropAt>()));
    }

    [Fact]
    public void ReservesAndPlacesATrapOnTheCastleSideOfTheRoadPost()
    {
        PlayerDecision decision = RoadKeeper().Decide(Observe(map: Dungeon, rooms: [],
            workshop: [TrapOffer(3, 100, name: "Sentry Trap")], gold: 5_000));
        PlayerAction.PlaceTrap trap = Assert.Single(decision.Actions.OfType<PlayerAction.PlaceTrap>());
        Assert.True(trap.Tile.X > RoadPost.X);
        Assert.Equal(RoadPost.Y, trap.Tile.Y);
    }
}
