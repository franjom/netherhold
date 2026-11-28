// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.AI.Players;
using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Players;
using Xunit;

namespace DK2.AI.Tests.Players;

public partial class CampaignPlayerTests
{
    [Fact]
    public void ATrapPurchaseLeavesTheWageReserveStanding()
    {
        PlayerDecision decision = Player().Decide(Observe(map: TrapRun, rooms: [], gold: 4900, wageBill: 4000,
            workshop: [Boulder, Gas]));
        Assert.DoesNotContain(decision.Actions, action => action is PlayerAction.PlaceTrap);

        PlayerDecision funded = Player().Decide(Observe(map: TrapRun, rooms: [], gold: 5000, wageBill: 4000,
            workshop: [Boulder, Gas]));
        Assert.Contains(funded.Actions, action => action is PlayerAction.PlaceTrap trap && trap.Trap == Boulder.Id);
    }

    [Fact]
    public void ATrapAndBridgeDoNotSpendTheSameGold()
    {
        string[] map = [.. TrapRun];
        map[3] = "R...#w##########";
        PlayerDecision decision = Player().Decide(Observe(map: map, rooms: [WaterBridgeOffer], owned: [OwnPrison],
            things: [Body(new TilePos(5, 3))], gold: 5800, wageBill: 4000, workshop: [Boulder]));
        Assert.Contains(decision.Actions, action => action is PlayerAction.PlaceTrap);
        Assert.DoesNotContain(decision.Actions, action => action is PlayerAction.BuildRoom);

        PlayerDecision funded = Player().Decide(Observe(map: map, rooms: [WaterBridgeOffer], owned: [OwnPrison],
            things: [Body(new TilePos(5, 3))], gold: 5850, wageBill: 4000, workshop: [Boulder]));
        Assert.Contains(funded.Actions, action => action is PlayerAction.BuildRoom { Room: RoomTypeId.WoodenBridge });
    }

    [Fact]
    public void ADiscretionaryFirstRoomWaitsForGoldBeyondTheWageBill()
    {
        CampaignPlayer player = Player();
        player.Apply(player.Strategy with { Rooms = [RoomTypeId.TrainingRoom], ExtraRooms = [RoomTypeId.Workshop] });
        var training = new PlayerRoomOffer(RoomTypeId.TrainingRoom, new GoldAmount(500), true);
        var workshop = new PlayerRoomOffer(RoomTypeId.Workshop, new GoldAmount(50), true);
        PlayerDecision decision = player.Decide(Observe(rooms: [training, workshop], gold: 7500, wageBill: 4000));
        Assert.DoesNotContain(decision.Actions, action => action is PlayerAction.BuildRoom);

        CampaignPlayer funded = Player();
        funded.Apply(funded.Strategy with { Rooms = [RoomTypeId.TrainingRoom] });
        Assert.Contains(funded.Decide(Observe(rooms: [training], gold: 8500, wageBill: 4000)).Actions,
            action => action is PlayerAction.BuildRoom { Room: RoomTypeId.TrainingRoom });
    }

    [Fact]
    public void ATrainingDropIsCancelledIfGoldFallsBelowTheReserveWhileTheFighterIsHeld()
    {
        PlayerRoomSummary[] rooms = CoreOwned(more: new PlayerRoomSummary(RoomTypeId.TrainingRoom, 9));
        CampaignPlayer player = Trainer();
        PlayerDecision lift = player.Decide(Observe(map: WithTraining, owned: rooms, things: [Creature(0, 7, 7, Goblin)],
            gold: 5000, wageBill: 1000, tick: 100));
        Assert.Contains(new PlayerAction.PickUp(Handle(0)), lift.Actions);
        PlayerAction.DropAt drop = Assert.Single(player.Decide(Observe(2, map: WithTraining, owned: rooms, hand: 1,
            gold: 1150, wageBill: 1000, tick: 104)).Actions.OfType<PlayerAction.DropAt>());
        Assert.Equal(default, Map(WithTraining)[drop.Tile].Room);
    }

    [Fact]
    public void ATrainerIsMovedToOwnFloorWhenItsSpendingReachesTheWageReserve()
    {
        var training = new TilePos(3, 3);
        var trainee = new PlayerCreatureSummary(Goblin, training, false, Handle(0), Level: 2, Petals: 6, Mood: PlayerCreatureMood.Happy);
        PlayerRoomSummary[] rooms = CoreOwned(more: new PlayerRoomSummary(RoomTypeId.TrainingRoom, 9));
        CampaignPlayer player = Player();
        PlayerDecision lift = player.Decide(Observe(map: WithTraining, owned: rooms, creatures: [trainee],
            things: [Creature(0, training.X, training.Y, Goblin)], gold: 1150, wageBill: 1000, tick: 100));
        Assert.Contains(new PlayerAction.PickUp(Handle(0)), lift.Actions);
        PlayerAction.DropAt drop = Assert.Single(player.Decide(Observe(2, map: WithTraining, owned: rooms, hand: 1,
            gold: 1150, wageBill: 1000, tick: 104)).Actions.OfType<PlayerAction.DropAt>());
        Assert.True(PlayerActionRoutines.IsOwnFloor(Map(WithTraining)[drop.Tile], Me));
        Assert.Equal(default, Map(WithTraining)[drop.Tile].Room);
    }

    [Fact]
    public void AReachableGoldSeamGetsTheLastDigSlotWhenWagesAreShort()
    {
        CampaignPlayer player = Player();
        player.Apply(player.Strategy with { Dig = DigMode.Frontier, MaxOutstandingTags = 1 });
        PlayerDecision decision = player.Decide(Observe(map: WithTraining, rooms: [], gold: 1150, wageBill: 1000));
        Assert.Contains(new PlayerAction.TagArea(new TilePos(5, 9), new TilePos(5, 9)), decision.Actions);
    }
}
