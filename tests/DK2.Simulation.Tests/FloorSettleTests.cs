// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Commands;
using DK2.Simulation.Systems;

namespace DK2.Simulation.Tests;

/// <summary>The end of a room build or sale moves what lies there to the new floor (<c>0x004EDF20</c>).</summary>
public sealed class FloorSettleTests
{
    private static readonly PlayerId Keeper = new PlayerId(PlayerIds.FirstKeeper);
    private static readonly TilePos Middle = new TilePos(5, 5);

    private static (GameDatabase Database, WorldState World, ObjectState[] Things, CreatureState Body) Setup()
    {
        GameDatabase database = Dk2TerrainFixture.Database();
        var world = WorldState.FromMap(database, Dk2TerrainFixture.Map(), [PlayerIds.Good, PlayerIds.Neutral, Keeper.Value]);
        for (int y = 3; y <= 7; y++)
        {
            for (int x = 3; x <= 7; x++)
            {
                world.Tile(x, y).TerrainId = Dk2TerrainFixture.ClaimedPath;
                world.Tile(x, y).OwnerPlayerId = Keeper.Value;
            }
        }

        RoomRules.Place(database, ref world.Tile(1, 1), database.Room(RoomTypeId.Treasury), Keeper.Value);
        world.Tile(1, 1).GoldHeld = 1_000_000;
        world.Player(Keeper).Availabilities.RemoveAll(a => a.Kind == AvailabilityKind.Room);
        world.Player(Keeper).Availabilities.Add(new AvailabilityState(AvailabilityKind.Room, (int)RoomTypeId.CombatPit, RoomNeedRules.Available));
        ObjectState[] things = [.. new[] { Dk2TerrainFixture.RevealMapSpecialObjectId, Dk2TerrainFixture.WoodenDoorCrateObjectId }.Select(type =>
        {
            ObjectState thing = world.SpawnObject(database, type, PlayerIds.Neutral, world.TileIndex(Middle));
            (thing.PosX, thing.PosY, thing.PosZ) = (CreatureState.CentreOf(Middle.X), CreatureState.CentreOf(Middle.Y), FloorHeightRules.Ordinary);
            return thing;
        })];
        CreatureState body = world.SpawnCreature(database, Dk2TerrainFixture.GoblinCreatureId, Keeper, Middle);
        CreatureDeathRules.BecomeCorpse(world, database, body);
        return (database, world, things, body);
    }

    [Fact]
    public void ThingsFollowACombatPitsFloorWhenTheDragEndsAndWhenItIsSold()
    {
        (GameDatabase database, WorldState world, ObjectState[] things, CreatureState body) = Setup();
        var simulation = new GameSimulation(database, world, 1, [new RoomBuildSystem(), new RoomBuildWaveSystem(), new RoomSellSystem(), new RoomSellWaveSystem()]);

        simulation.Tick(InputFrame.Of(BuildRoomCommand.Rect(Keeper, RoomTypeId.CombatPit, 3, 3, 7, 7)));
        Drain(simulation, 20);

        int pit = FloorHeightRules.At(world, database, things[0].PosX, things[0].PosY);
        Assert.Equal(0x400, pit);
        Assert.All(things, thing => Assert.Equal(pit, thing.PosZ));
        Assert.Equal(pit - FloorHeightRules.Ordinary, body.PosZ);

        simulation.Tick(InputFrame.Of(SellRoomCommand.Rect(Keeper, 3, 3, 7, 7)));
        Drain(simulation, 20);

        Assert.Equal(Dk2TerrainFixture.ClaimedPath, world.Tile(Middle).TerrainId);
        Assert.All(things, thing => Assert.Equal(FloorHeightRules.Ordinary, thing.PosZ));
        Assert.Equal(0, body.PosZ);
    }

    /// <summary>A build settles its own rectangle and a sale one tile more; a change that is neither settles nothing.</summary>
    [Fact]
    public void OnlyTheClosesSettleAndOnlyTheirRectangle()
    {
        (GameDatabase database, WorldState world, ObjectState[] things, _) = Setup();
        ObjectState box = things[0];
        box.PosZ = 0;
        var beside = new TilePos(Middle.X + 1, Middle.Y);

        SlabChain.Changed(world, database, world.TileIndex(Middle), 0, PlayerIds.Neutral);
        FloorSettleRules.BuildClosed(world, database, beside, beside);
        Assert.Equal(0, box.PosZ);

        FloorSettleRules.SaleClosed(world, database, beside, beside);
        Assert.Equal(FloorHeightRules.Ordinary, box.PosZ);
    }

    private static void Drain(GameSimulation simulation, int ticks)
    {
        for (int i = 0; i < ticks; i++)
        {
            simulation.Tick();
        }
    }
}
