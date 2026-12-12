// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Commands;
using DK2.Simulation.Systems;

namespace DK2.Simulation.Tests;

public class HeartHandDropTests
{
    private static readonly PlayerId Keeper = new PlayerId(PlayerIds.FirstKeeper);
    private static readonly PlayerId Rival = new PlayerId(PlayerIds.FirstKeeper + 1);

    [Fact]
    public void HeartRemovalEmptiesTheHandOnTheLethalTurn()
    {
        GameDatabase database = Dk2TerrainFixture.Database();
        var world = WorldState.FromMap(database, Dk2TerrainFixture.Map(),
            [PlayerIds.Good, PlayerIds.Neutral, Keeper.Value, Rival.Value]);
        RoomRules.Place(database, ref world.Tile(5, 5), database.Room(RoomTypeId.DungeonHeart), Keeper.Value);
        CreatureState creature = world.SpawnCreature(database, Dk2TerrainFixture.GoblinCreatureId, Keeper.Value, new TilePos(2, 2));
        creature.InHand = true;
        creature.Dk2StateId = HandRules.HeldState;
        world.Player(Keeper).Hand.Add(HandItem.Of(creature));
        var simulation = new GameSimulation(database, world, 1, SimulationSystems.Default());
        world.DamageHeart(Keeper, world.Player(Keeper).HeartHealth, Rival);

        simulation.Tick();

        Assert.Empty(world.Player(Keeper).Hand);
        Assert.False(creature.InHand);
        simulation.Tick();
        Assert.DoesNotContain(creature, world.Creatures);
    }

    [Fact]
    public void EmptyHandCleanupDoesNotTouchOtherCreaturesOrConsumeRandomness()
    {
        (GameDatabase database, WorldState world) = Setup();
        CreatureState creature = world.SpawnCreature(database, Dk2TerrainFixture.GoblinCreatureId, Keeper.Value, new TilePos(2, 2));
        int health = creature.Health;
        var simulation = new GameSimulation(database, world, 1, [new HeartDestructionSystem()]);
        (ulong, ulong, ulong, ulong) random = simulation.Rng.SaveState();
        world.DamageHeart(Keeper, world.Player(Keeper).HeartHealth, Rival);

        simulation.Tick();

        Assert.Empty(world.Player(Keeper).Hand);
        Assert.Equal(health, creature.Health);
        Assert.Equal(random, simulation.Rng.SaveState());
        Assert.Equal(new TilePos(2, 2), creature.Tile);
    }

    [Fact]
    public void SeveralCreaturesAreReleasedTopFirstAtTheirOwnExactPositionsThenKilledWithoutBodies()
    {
        (GameDatabase database, WorldState world) = Setup();
        CreatureState first = HoldCreature(database, world, Keeper, new TilePos(2, 2));
        CreatureState second = HoldCreature(database, world, Keeper, new TilePos(3, 2));
        CreatureState third = HoldCreature(database, world, Rival, new TilePos(3, 3));
        third.PrisonOwnerPlayerId = Keeper.Value;
        var events = new ListEventSink();
        var simulation = new GameSimulation(database, world, 1, [new HeartDestructionSystem()]);
        simulation.ObserveWith(events);
        world.DamageHeart(Keeper, world.Player(Keeper).HeartHealth, Rival);

        simulation.Tick();

        Assert.Empty(world.Player(Keeper).Hand);
        Assert.Equal(new[] { third.Id, second.Id, first.Id }, events.Events
            .Where(e => e.Kind == "dropped_falling")
            .Select(e => int.Parse(e.Detail.Split("creature=")[1].Split(' ')[0])));
        foreach (CreatureState creature in new[] { first, second, third })
        {
            Assert.False(creature.InHand);
            Assert.Equal(DropLandingRules.LandingState, creature.Dk2StateId);
            Assert.Equal(0, creature.Health);
            Assert.True(creature.CorpseSuppressed);
            Assert.False(creature.DeathUncounted);
            Assert.Equal(0, creature.DroppedTick);
            Assert.Equal(0, creature.PickupTick);
            Assert.Equal(0, creature.Heading);
            Assert.Equal(creature.PosX, creature.LastPosX);
            Assert.Equal(creature.PosY, creature.LastPosY);
            Assert.Equal(123, creature.PosZ);
            Assert.Equal(123, creature.LastPosZ);
            Assert.Equal(0x125, creature.PosX % Fp32.One);
            Assert.Equal(0x456, creature.PosY % Fp32.One);
            Assert.True(creature.LandingPending);
            Assert.Contains(creature, world.Creatures);
        }
        Assert.Equal(Rival.Value, third.OwnerPlayerId);
        Assert.Equal(Keeper.Value, third.PrisonOwnerPlayerId);
    }

    [Fact]
    public void MixedGoldObjectAndCreatureAreReleasedWithoutLandingOrDelivery()
    {
        (GameDatabase database, WorldState world) = Setup();
        CreatureState creature = HoldCreature(database, world, Keeper, new TilePos(2, 2));
        ObjectState gold = HoldObject(database, world, FloorGold.FloorGoldObjectId, new TilePos(2, 3));
        gold.GoldHeld = 351;
        ObjectState chicken = HoldObject(database, world, HatcheryRules.ChickenObjectId, new TilePos(3, 2));
        var events = new ListEventSink();
        var simulation = new GameSimulation(database, world, 1, [new HeartDestructionSystem()]);
        simulation.ObserveWith(events);
        world.DamageHeart(Keeper, world.Player(Keeper).HeartHealth, Rival);

        simulation.Tick();

        Assert.Empty(world.Player(Keeper).Hand);
        Assert.Equal(new[] { "object_dropped", "object_dropped", "dropped_falling" },
            events.Events.Where(e => e.Kind is "object_dropped" or "dropped_falling").Select(e => e.Kind));
        foreach (ObjectState thing in new[] { gold, chicken })
        {
            Assert.False(thing.InHand);
            Assert.Equal(0, thing.Health);
            Assert.Equal(1, thing.ProcessState);
            Assert.Equal(0, thing.ProcessAgeTicks);
            Assert.Equal(0, thing.Heading);
            Assert.Equal(FloorHeightRules.Ordinary + 93, thing.PosZ);
            Assert.Equal(0x321, thing.PosX % Fp32.One);
            Assert.Equal(0x654, thing.PosY % Fp32.One);
        }
        Assert.Equal(351, gold.GoldHeld);
        Assert.Equal(PlayerIds.Neutral, gold.OwnerPlayerId);
        Assert.Equal(0, creature.Health);
        Assert.Single(events.Events, e => e.EffectRequest?.EffectId == HandSystem.GoldFromHandEffect);
        Assert.DoesNotContain(events.Events, e => e.Kind == "object_delivered");
    }

    [Theory]
    [InlineData(Dk2TerrainFixture.ClaimedPath, (byte)4)]
    [InlineData(Dk2TerrainFixture.Rock, PlayerIds.Neutral)]
    [InlineData(Dk2TerrainFixture.ReinforcedWall, PlayerIds.FirstKeeper)]
    public void HeartLossBypassesTheCommandsTerrainGate(byte terrain, byte owner)
    {
        (GameDatabase database, WorldState world) = Setup();
        var tile = new TilePos(3, 2);
        CreatureState creature = HoldCreature(database, world, Keeper, tile);
        world.Tile(tile).TerrainId = terrain;
        world.Tile(tile).OwnerPlayerId = owner;
        Assert.False(HandRules.CanDrop(world, database, Keeper, HandItem.Of(creature), tile));
        var simulation = new GameSimulation(database, world, 1, [new HandSystem(), new HeartDestructionSystem()]);
        simulation.Tick(new InputFrame([new DropCommand(Keeper, tile)]));
        Assert.True(creature.InHand);
        world.DamageHeart(Keeper, world.Player(Keeper).HeartHealth, Rival);

        simulation.Tick();

        Assert.Empty(world.Player(Keeper).Hand);
        Assert.False(creature.InHand);
        Assert.Equal(tile, creature.Tile);
        Assert.Equal(0, creature.Health);
        Assert.Equal(1, creature.DroppedTick);
    }

    [Fact]
    public void DeathOnAHealthTickWaitsForTheNextRemovalWalkAndLeavesNoRescueWindow()
    {
        (GameDatabase database, WorldState world) = Setup();
        var simulation = new GameSimulation(database, world, 1,
            [new HandSystem(), new CreatureRemovalSystem(), new HeartDestructionSystem(), new CreatureHealthSystem()]);
        simulation.Run(SimulationTiming.TicksPerSecond - 1);
        CreatureState creature = HoldCreature(database, world, Keeper, new TilePos(2, 2));
        world.DamageHeart(Keeper, world.Player(Keeper).HeartHealth, Rival);

        simulation.Tick();

        Assert.Contains(creature, world.Creatures);
        Assert.Equal(DropLandingRules.LandingState, creature.Dk2StateId);
        Assert.Equal(0, creature.Health);
        Assert.False(CreatureDeathRules.IsDying(creature));
        simulation.Tick();
        Assert.DoesNotContain(creature, world.Creatures);
    }

    [Theory]
    [InlineData(-40, 0)]
    [InlineData(3 * Fp32.One, Fp32.One)]
    public void ForcedReleaseUsesTheNativeHeightClampForBothClasses(int relativeHeight, int expectedRelativeHeight)
    {
        (GameDatabase database, WorldState world) = Setup();
        CreatureState creature = HoldCreature(database, world, Keeper, new TilePos(2, 2));
        ObjectState thing = HoldObject(database, world, HatcheryRules.ChickenObjectId, new TilePos(2, 3));
        creature.PosZ = relativeHeight;
        thing.PosZ = relativeHeight + FloorHeightRules.Ordinary;
        var simulation = new GameSimulation(database, world, 1, [new HeartDestructionSystem()]);
        world.DamageHeart(Keeper, world.Player(Keeper).HeartHealth, Rival);

        simulation.Tick();

        Assert.Equal(expectedRelativeHeight, creature.PosZ);
        Assert.Equal(expectedRelativeHeight, creature.LastPosZ);
        Assert.Equal(expectedRelativeHeight + FloorHeightRules.Ordinary, thing.PosZ);
    }

    [Fact]
    public void DropEventsPrecedeDestructionCreditAndThePlayerVerdict()
    {
        (GameDatabase database, WorldState world) = Setup();
        HoldCreature(database, world, Keeper, new TilePos(2, 2));
        var observer = new CreditObserver(world);
        var simulation = new GameSimulation(database, world, 1,
            [new CreatureRemovalSystem(), new HeartDestructionSystem(), new DungeonHeartSystem(frames: false)]);
        simulation.ObserveWith(observer);
        world.DamageHeart(Keeper, world.Player(Keeper).HeartHealth, Rival);
        Assert.Equal(0, world.Player(Rival).Statistics.DungeonHeartsDestroyed);

        simulation.Tick();

        Assert.Equal(0, observer.CreditAtDrop);
        Assert.Equal(PlayerStatus.Playing, observer.StatusAtDrop);
        Assert.Equal(1, world.Player(Rival).Statistics.DungeonHeartsDestroyed);
        Assert.Equal(PlayerStatus.Conquered, world.Player(Keeper).Status);
        simulation.Tick();
        Assert.Equal(1, world.Player(Rival).Statistics.DungeonHeartsDestroyed);
    }

    [Theory]
    [InlineData((byte)4, (byte)4)]
    [InlineData(PlayerIds.FirstKeeper, PlayerIds.Good)]
    public void RetainedLairTransfersTheCreatureOnlyWhenItsOwnerAlsoDiffersFromTheHandKeeper(byte roomOwner, byte expectedOwner)
    {
        (GameDatabase database, WorldState world) = Setup();
        var tile = new TilePos(2, 2);
        CreatureState creature = HoldCreature(database, world, new PlayerId(PlayerIds.Good), tile);
        RoomRules.Place(database, ref world.Tile(tile), database.Room(RoomTypeId.Lair), roomOwner);
        var simulation = new GameSimulation(database, world, 1, [new HeartDestructionSystem()]);
        world.DamageHeart(Keeper, world.Player(Keeper).HeartHealth, Rival);

        simulation.Tick();

        Assert.Equal(expectedOwner, creature.OwnerPlayerId);
        Assert.Equal(0, creature.Health);
    }

    [Fact]
    public void RetainedHatcheryTransfersTheChickenBeforeItIsKilled()
    {
        (GameDatabase database, WorldState world) = Setup();
        var tile = new TilePos(2, 2);
        ObjectState chicken = HoldObject(database, world, HatcheryRules.ChickenObjectId, tile);
        RoomRules.Place(database, ref world.Tile(tile), database.Room(RoomTypeId.Hatchery), Rival.Value);
        var simulation = new GameSimulation(database, world, 1, [new HeartDestructionSystem()]);
        world.DamageHeart(Keeper, world.Player(Keeper).HeartHealth, Rival);

        simulation.Tick();

        Assert.Equal(Rival.Value, chicken.OwnerPlayerId);
        Assert.Equal(0, chicken.Health);
    }

    [Fact]
    public void LaterDropAndPickupCannotRecoverTheReleasedDeadCreature()
    {
        (GameDatabase database, WorldState world) = Setup();
        CreatureState creature = HoldCreature(database, world, Keeper, new TilePos(2, 2));
        var simulation = new GameSimulation(database, world, 1,
            [new HandSystem(), new HeartDestructionSystem(), new DungeonHeartSystem(frames: false)]);
        ObjectState gold = HoldObject(database, world, FloorGold.FloorGoldObjectId, new TilePos(3, 2));
        world.DamageHeart(Keeper, world.Player(Keeper).HeartHealth, Rival);
        simulation.Tick();
        Assert.Equal(PlayerStatus.Conquered, world.Player(Keeper).Status);

        simulation.Tick(new InputFrame([new DropCommand(Keeper, new TilePos(3, 2)),
            new TakeCreatureCommand(Keeper, creature.Id), new PickUpObjectCommand(Keeper, gold.Id)]));

        Assert.Empty(world.Player(Keeper).Hand);
        Assert.Equal(new TilePos(2, 2), creature.Tile);
        Assert.Equal(0, creature.Health);
    }

    private static (GameDatabase Database, WorldState World) Setup()
    {
        GameDatabase database = Dk2TerrainFixture.Database();
        var world = WorldState.FromMap(database, Dk2TerrainFixture.Map(),
            [PlayerIds.Good, PlayerIds.Neutral, Keeper.Value, Rival.Value]);
        RoomRules.Place(database, ref world.Tile(5, 5), database.Room(RoomTypeId.DungeonHeart), Keeper.Value);
        return (database, world);
    }

    private static CreatureState HoldCreature(GameDatabase database, WorldState world, PlayerId owner, TilePos tile)
    {
        CreatureState creature = world.SpawnCreature(database, Dk2TerrainFixture.GoblinCreatureId, owner, tile);
        creature.PosX = tile.X * Fp32.One + 0x125;
        creature.PosY = tile.Y * Fp32.One + 0x456;
        creature.PosZ = 123;
        creature.InHand = true;
        creature.Dk2StateId = HandRules.HeldState;
        creature.Heading = 780;
        creature.PickupTick = -4;
        creature.DroppedTick = -5;
        world.Player(Keeper).Hand.Add(HandItem.Of(creature));
        return creature;
    }

    private static ObjectState HoldObject(GameDatabase database, WorldState world, byte type, TilePos tile)
    {
        ObjectState thing = world.SpawnObject(database, type, Keeper, world.TileIndex(tile));
        thing.PosX = tile.X * Fp32.One + 0x321;
        thing.PosY = tile.Y * Fp32.One + 0x654;
        thing.PosZ = FloorHeightRules.Ordinary + 93;
        thing.Heading = 481;
        thing.ProcessAgeTicks = 19;
        thing.InHand = true;
        world.Player(Keeper).Hand.Add(HandItem.Of(thing));
        return thing;
    }

    private sealed class CreditObserver : ISimulationEventSink
    {
        private readonly WorldState _world;

        public CreditObserver(WorldState world)
        {
            _world = world;
        }

        public int CreditAtDrop { get; private set; } = -1;
        public byte StatusAtDrop { get; private set; } = byte.MaxValue;

        public void Emit(in SimEvent simEvent)
        {
            if (simEvent.Kind == "dropped_falling")
            {
                CreditAtDrop = _world.Player(Rival).Statistics.DungeonHeartsDestroyed;
                StatusAtDrop = _world.Player(Keeper).Status;
            }
        }
    }
}
