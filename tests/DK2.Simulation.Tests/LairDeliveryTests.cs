// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Systems;

namespace DK2.Simulation.Tests;

/// <summary>State 45's delivery and the casualty chooser (<c>0x00468420</c>, <c>0x0046E610</c>): the body is freed to
/// 1 and 79, and the rest is its own. The fixture's floor is (1..3, 1..3).</summary>
public sealed class LairDeliveryTests
{
    private const byte Keeper = PlayerIds.FirstKeeper;
    private const byte Rival = 1;
    private const byte DwarfId = 99;

    /// <summary>Any Lair tile wakes it, a rival's too (<c>0x004684A5</c> asks the room's type alone); 79 then has no
    /// tile of its keeper's under it.</summary>
    [Theory]
    [InlineData(RoomTypeId.Lair, Rival, true)]
    [InlineData(RoomTypeId.Hatchery, Keeper, false)]
    public void ALairOfAnyOwnerWakesIt(RoomTypeId room, byte owner, bool wakes)
    {
        GameDatabase db = Dk2TerrainFixture.Database();
        WorldState world = World(db);
        RoomRules.Place(db, ref world.Tile(2, 2), db.Room(room), owner);
        CreatureState goblin = Fallen(db, world, Dk2TerrainFixture.GoblinCreatureId, new TilePos(2, 2));
        int left = CreatureDeathRules.DyingCountdown(db, goblin);

        Assert.Equal(wakes, CreatureDeathRules.Rescue(new StateHookContext(world, db), goblin));
        Assert.Equal(!wakes, CreatureDeathRules.IsDying(goblin));
        if (wakes)
        {
            new GameSimulation(db, world, 1, [new CreatureSleepSystem()]).Tick();
            Assert.Equal((CreatureStateMachine.Idle, left), (goblin.Dk2StateId, goblin.Health));
        }
    }

    /// <summary>A worker is set to 1 alone, and needs no Lair (<c>0x00468470</c>).</summary>
    [Fact]
    public void AWorkerIsOnlyWoken()
    {
        GameDatabase db = Dk2TerrainFixture.Database(Dwarf());
        WorldState world = World(db);
        CreatureState dwarf = Fallen(db, world, DwarfId, new TilePos(2, 2));

        Assert.True(CreatureDeathRules.Rescue(new StateHookContext(world, db), dwarf));
        Assert.Equal(CreatureStateMachine.Idle, dwarf.Dk2StateId);
    }

    /// <summary>A keeper's Dwarf, which has no lair object, is carried to the Lair and lives.</summary>
    [Fact]
    public void AnOwnDwarfIsCarriedToTheLairAndWakes()
    {
        GameDatabase db = Dk2TerrainFixture.Database(Dwarf());
        WorldState world = World(db);
        RoomRules.Place(db, ref world.Tile(1, 1), db.Room(RoomTypeId.Lair), Keeper);
        CreatureState dwarf = Fallen(db, world, DwarfId, new TilePos(3, 3));
        (GameSimulation sim, ListEventSink events, _) = WithImp(db, world);

        RunUntil(sim, events, "creature_rescued");

        Assert.Equal(new TilePos(1, 1), dwarf.Tile);
        Assert.Equal(ImpStates.TaskSelection, dwarf.Dk2StateId); // 1's handler has sent the worker on already
        Assert.InRange(dwarf.Health, 1, CreatureDeathRules.DyingWindowTicks(db));
    }

    /// <summary>The Lair sold during the carry: the worker is put down and woken where the walk ends.</summary>
    [Fact]
    public void AnOwnDwarfIsPutDownAwakeWhereTheLairWas()
    {
        GameDatabase db = Dk2TerrainFixture.Database(Dwarf());
        WorldState world = World(db);
        RoomRules.Place(db, ref world.Tile(1, 1), db.Room(RoomTypeId.Lair), Keeper);
        CreatureState dwarf = Fallen(db, world, DwarfId, new TilePos(3, 3));
        (GameSimulation sim, ListEventSink events, _) = WithImp(db, world);
        RunUntil(sim, events, "body_picked_up");
        ref TileState sold = ref world.Tile(1, 1);
        byte before = sold.TerrainId;
        sold.TerrainId = Dk2TerrainFixture.ClaimedPath;
        SlabChain.Changed(world, db, world.TileIndex(new TilePos(1, 1)), before, sold.OwnerPlayerId);

        RunUntil(sim, events, "creature_rescued");

        Assert.Equal(new TilePos(1, 1), dwarf.Tile);
        Assert.False(CreatureDeathRules.IsDying(dwarf));
    }

    /// <summary>With no bed it walks to a tile it draws, makes its home there and sleeps: one tile, one bed, its own.</summary>
    [Fact]
    public void ABedlessCreatureMakesItsOwnBedAfterTheDelivery()
    {
        GameDatabase db = Dk2TerrainFixture.Database();
        WorldState world = World(db);
        RoomRules.Place(db, ref world.Tile(1, 1), db.Room(RoomTypeId.Lair), Keeper);
        RoomRules.Place(db, ref world.Tile(2, 1), db.Room(RoomTypeId.Lair), Keeper);
        CreatureState goblin = Fallen(db, world, Dk2TerrainFixture.GoblinCreatureId, new TilePos(3, 3));
        (GameSimulation sim, ListEventSink events, _) = WithImp(db, world);

        RunUntil(sim, events, "creature_rescued");
        Assert.False(LairRules.HasBed(world, db, goblin));
        Assert.DoesNotContain(events.Events, e => e.Kind == "bed_claimed");

        for (int i = 0; i < 60 && goblin.Dk2StateId != LairRules.SleepingState; i++)
        {
            sim.Tick();
        }

        Assert.Equal(LairRules.SleepingState, goblin.Dk2StateId);
        Assert.Equal(world.TileIndex(goblin.Tile), LairRules.BedTileIndex(world, db, goblin));
        Assert.Single(events.Events, e => e.Kind == "bed_claimed");
    }

    /// <summary>81 with no way to the bed falls to 1 (<c>0x0046F8EC</c>).</summary>
    [Fact]
    public void GoingToBedWithNoWayEndsInIdle()
    {
        GameDatabase db = Dk2TerrainFixture.Database();
        WorldState world = World(db);
        CreatureState goblin = world.SpawnCreature(db, Dk2TerrainFixture.GoblinCreatureId, Keeper, new TilePos(2, 2));
        StatePlacement.Place(goblin, LairRules.GoingToBedState);

        new GameSimulation(db, world, 1, [new CreatureSleepSystem()]).Tick();

        Assert.Equal(CreatureStateMachine.Idle, goblin.Dk2StateId);
    }

    /// <summary>Both of the own casualty's walks push 0xE0 (<c>0x0046E6BB</c>, <c>0x0046E73A</c>).</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AnOwnCasualtysWalkStopsAtTheSpotLoosely(bool withBed)
    {
        GameDatabase db = Dk2TerrainFixture.Database();
        WorldState world = World(db);
        RoomRules.Place(db, ref world.Tile(1, 1), db.Room(RoomTypeId.Lair), Keeper);
        CreatureState goblin = world.SpawnCreature(db, Dk2TerrainFixture.GoblinCreatureId, Keeper, new TilePos(1, 1));
        if (withBed)
        {
            Assert.True(LairRules.TryPlaceBedInAnyLair(world, db, goblin));
        }

        goblin.PosX = goblin.PosY = CreatureState.CentreOf(3);
        Assert.True(CreatureDeathRules.Collapse(new StateHookContext(world, db), goblin));
        (GameSimulation sim, ListEventSink events, CreatureState imp) = WithImp(db, world);

        RunUntil(sim, events, "body_picked_up");

        Assert.Equal(Navigation.MoveOptions.Spot, imp.RouteOptions);
    }

    private static void RunUntil(GameSimulation sim, ListEventSink events, string kind)
    {
        for (int i = 0; i < 120 && !events.Events.Any(e => e.Kind == kind); i++)
        {
            sim.Tick();
        }

        Assert.Contains(events.Events, e => e.Kind == kind);
    }

    private static (GameSimulation Sim, ListEventSink Events, CreatureState Imp) WithImp(GameDatabase db, WorldState world)
    {
        CreatureState imp = world.SpawnCreature(db, Dk2TerrainFixture.ImpCreatureId, Keeper, new TilePos(2, 3));
        var sim = new GameSimulation(db, world, 42,
            [new CreatureMovementSystem(), new ImpTaskSystem(), new CreatureSleepSystem(), new CreatureHealthSystem()]);
        var events = new ListEventSink();
        sim.ObserveWith(events);
        return (sim, events, imp);
    }

    private static CreatureDef Dwarf()
    {
        CreatureDef goblin = Dk2TerrainFixture.Database().CreatureById(Dk2TerrainFixture.GoblinCreatureId);
        return goblin with { Name = "Dwarf", CreatureId = DwarfId, Flags = goblin.Flags | CreatureFlags.IsWorker, LairObjectId = 0 };
    }

    private static CreatureState Fallen(GameDatabase db, WorldState world, byte type, TilePos at)
    {
        CreatureState body = world.SpawnCreature(db, type, Keeper, at);
        Assert.True(CreatureDeathRules.Collapse(new StateHookContext(world, db), body));
        return body;
    }

    private static WorldState World(GameDatabase db)
    {
        return WorldState.FromMap(db, Dk2TerrainFixture.Map(), [(byte)0, Rival, PlayerIds.Neutral, Keeper]);
    }
}
