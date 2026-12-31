// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Systems;

namespace DK2.Simulation.Tests;

/// <summary>A bed destroyed under its owner (<c>0x0049CC20</c>): its tile sold or lost (<c>0x00488EB0</c>), its Lair captured
/// (<c>0x004E00D0</c>) or a boulder over it (<c>0x0049B720</c>) (Q1457, Q1864).</summary>
public sealed class LostBedTests
{
    private const byte Keeper = PlayerIds.FirstKeeper;
    private const byte Rival = 4;
    private const ushort BedEffect = 52;
    private const int Working = 64;
    private static readonly TilePos BedAt = new TilePos(2, 2);
    private static readonly TilePos Elsewhere = new TilePos(8, 8);

    private static (GameSimulation Sim, CreatureState Owner, ListEventSink Events) Start(params ISimulationSystem[] systems)
    {
        GameDatabase basis = Dk2TerrainFixture.Database();
        var db = new GameDatabase(basis.Terrain.Values,
            basis.Rooms.Values.Select(r => r.TypeId == RoomTypeId.Lair ? r with { CreatedObjectEffectId = BedEffect } : r),
            basis.Creatures.Values, basis.Variables, objects: basis.Objects.Values);
        var world = WorldState.FromMap(db, Dk2TerrainFixture.Map(), [PlayerIds.Unowned, PlayerIds.Neutral, Keeper, Rival]);
        for (int y = 1; y <= 3; y++)
        {
            for (int x = 1; x <= 3; x++)
            {
                RoomRules.Place(db, ref world.Tile(x, y), db.Room(RoomTypeId.Lair), Keeper);
            }
        }

        CreatureState owner = Bedded(db, world, BedAt);
        var sim = new GameSimulation(db, world, 42, systems);
        var events = new ListEventSink();
        sim.ObserveWith(events);
        return (sim, owner, events);
    }

    /// <summary>A creature at work away from its bed.</summary>
    private static CreatureState Bedded(GameDatabase db, WorldState world, TilePos bed)
    {
        CreatureState it = world.SpawnCreature(db, Dk2TerrainFixture.GoblinCreatureId, Keeper, Elsewhere);
        LairRules.PlaceBed(world, db, it, world.TileIndex(bed)).Heading = 300;
        it.Dk2StateId = Working;
        it.SleepTicks = 7;
        it.Body.Vel = new DK2.Simulation.Steering.Fixed16Vector(0x1000, 0);
        return it;
    }

    private static List<ViewEffectRequest> Effects(ListEventSink events)
    {
        return [.. events.Events.Where(e => e.EffectRequest?.EffectId == new EffectId(BedEffect)).Select(e => e.EffectRequest!.Value)];
    }

    [Theory]
    [InlineData(Working)]
    [InlineData(LairRules.SleepingState)]
    [InlineData(LairRules.LyingDownState)]
    [InlineData(6)]
    public void WhateverACreatureIsDoingItStopsWhenTheTileUnderItsBedIsSold(int state)
    {
        (GameSimulation sim, CreatureState owner, ListEventSink events) = Start(new CreatureStatusSystem());
        owner.Dk2StateId = state;
        owner.UtilityNewState = LairRules.SleepingState; // where the walk, 6, is going
        sim.Tick();
        Assert.Equal(state, owner.Dk2StateId);
        Assert.Single(sim.World.Objects);

        RoomRules.Unmake(sim.Database, ref sim.World.Tile(BedAt));
        sim.Tick();

        Assert.Empty(sim.World.Objects);
        Assert.Equal(CreatureStateMachine.Idle, owner.Dk2StateId);
        Assert.Equal((0, DK2.Simulation.Steering.Fixed16Vector.Zero), (owner.SleepTicks, owner.Body.Vel));
        ViewEffectRequest shown = Assert.Single(Effects(events));
        Assert.Equal(new FpPosition3(new Fp32(CreatureState.CentreOf(BedAt.X)), new Fp32(CreatureState.CentreOf(BedAt.Y)), new Fp32(0)), shown.Position);
        Assert.Equal((new PlayerId(Keeper), new Dk2Angle(300)), (shown.Owner, shown.Heading));
    }

    [Fact]
    public void ACaptiveAndACreatureInTheHandLoseTheBedAndKeepTheirState()
    {
        // 0x0049CCE6 asks +0x3CB; SetState refuses whatever is in the hand (0x00476D5A).
        foreach (bool captive in new[] { true, false })
        {
            (GameSimulation sim, CreatureState owner, _) = Start(new CreatureStatusSystem());
            owner.PrisonOwnerPlayerId = captive ? Rival : PrisonRules.NoPrison;
            owner.InHand = !captive;
            RoomRules.Unmake(sim.Database, ref sim.World.Tile(BedAt));
            sim.Tick();

            Assert.Empty(sim.World.Objects);
            Assert.Equal(Working, owner.Dk2StateId);
        }
    }

    /// <summary>Ours, stated: DK2 idles it and lays it down again a turn later with the same time left (Q1450).</summary>
    [Fact]
    public void ACreatureLyingUnconsciousLosesTheBedAndLiesOn()
    {
        (GameSimulation sim, CreatureState owner, _) = Start(new CreatureStatusSystem());
        owner.Health = 0;
        Assert.True(CreatureDeathRules.Collapse(new StateHookContext(sim.World, sim.Database), owner));
        RoomRules.Unmake(sim.Database, ref sim.World.Tile(BedAt));
        sim.Tick();

        Assert.Empty(sim.World.Objects);
        Assert.Equal(CreatureDeathRules.DyingState, owner.Dk2StateId);
        Assert.True(CreatureDeathRules.IsDying(owner));
    }

    /// <summary>The two other ways a bed goes show the same effect: a creature that dies, and one that takes a bed in
    /// another Lair (<c>0x0046F5C3</c>, <c>0x0048818B</c>; Q1459).</summary>
    [Fact]
    public void ADeadCreaturesBedAndABedLeftForAnotherLairShowTheEffect()
    {
        (GameSimulation sim, CreatureState dead, ListEventSink events) = Start(new CreatureHealthSystem());
        dead.Health = 0;
        Assert.True(CreatureDeathRules.Collapse(new StateHookContext(sim.World, sim.Database), dead));
        dead.DyingTicks = CreatureDeathRules.DyingWindowTicks(sim.Database);
        for (int i = 0; i < 4 && sim.World.Objects.Count > 0; i++)
        {
            sim.Tick();
        }

        Assert.Empty(sim.World.Objects);
        Assert.Single(Effects(events));

        (sim, CreatureState mover, events) = Start(new CreatureSleepSystem());
        RoomRules.Place(sim.Database, ref sim.World.Tile(Elsewhere), sim.Database.Room(RoomTypeId.Lair), Keeper);
        mover.Dk2StateId = LairRules.SelectingBedState;
        sim.Tick();

        Assert.False(LairRules.HasBed(sim.World, sim.Database, mover));
        Assert.Single(Effects(events));
    }

    [Fact]
    public void ACapturedLairLosesItsBedsInsideTheTransfer_AndTheirOwnersStop()
    {
        (GameSimulation sim, CreatureState owner, ListEventSink events) = Start();
        WorldState world = sim.World;
        RoomRules.Place(sim.Database, ref world.Tile(9, 9), sim.Database.Room(RoomTypeId.Lair), Keeper);
        CreatureState second = Bedded(sim.Database, world, new TilePos(3, 3)), other = Bedded(sim.Database, world, new TilePos(9, 9));
        second.Dk2StateId = LairRules.SleepingState;
        RoomInstance lair = RoomIndex.RoomAt(world, sim.Database, world.TileIndex(BedAt))!;

        Assert.Equal(RoomHealthOutcome.TookOver, RoomHealthRules.Apply(world, sim.Database, lair, -1_000_000, Rival));

        Assert.Equal(new TilePos(9, 9), world.TilePosition(Assert.Single(world.Objects).TileIndex));
        Assert.Equal((CreatureStateMachine.Idle, CreatureStateMachine.Idle, Working), (owner.Dk2StateId, second.Dk2StateId, other.Dk2StateId));
        Assert.Empty(events.Events);
    }

    [Fact]
    public void ACapturedLairsBedsGoAsTheirOldOwners_WithTheEffect()
    {
        (GameSimulation sim, CreatureState owner, ListEventSink events) = Start(new Capture());
        sim.World.Objects[0].AutoPlaced = true;
        sim.Tick();

        Assert.Empty(sim.World.Objects);
        Assert.Equal(CreatureStateMachine.Idle, owner.Dk2StateId);
        Assert.Equal(new PlayerId(Keeper), Assert.Single(Effects(events)).Owner);
    }

    /// <summary><c>0x0048D09C</c>-<c>0x0048D0B4</c>: the bed goes in the change of owner itself, so nothing idles the
    /// creature a turn later (Q1120).</summary>
    [Fact]
    public void ACreatureThatChangesOwnerLosesItsBedAtOnce_AndKeepsWhatItIsGivenToDo()
    {
        (GameSimulation sim, CreatureState owner, _) = Start(new CreatureStatusSystem());
        sim.World.ChangeCreatureOwner(sim.Database, owner, Keeper);
        Assert.Single(sim.World.Objects);

        sim.World.ChangeCreatureOwner(sim.Database, owner, Rival);
        Assert.Empty(sim.World.Objects);
        sim.Tick();
        Assert.Equal(Working, owner.Dk2StateId);
    }

    private sealed class Capture : ISimulationSystem
    {
        public string Name
        {
            get
            {
                return "Capture";
            }
        }

        public void Execute(SimulationContext context)
        {
            RoomInstance lair = RoomIndex.RoomAt(context.World, context.Database, context.World.TileIndex(BedAt))!;
            RoomHealthRules.Apply(context.World, context.Database, lair, -1_000_000, Rival, context);
        }
    }

    [Fact]
    public void ABoulderOverABedSendsItsOwnerToIdle()
    {
        (GameSimulation sim, CreatureState owner, ListEventSink events) = Start(new BoulderSystem());
        WorldState world = sim.World;
        ObjectState boulder = world.SpawnObject(sim.Database, BoulderRules.ObjectId, Rival, world.TileIndex(new TilePos(1, 2)));
        boulder.ProcessState = BoulderRules.ProcessState;
        (boulder.PosX, boulder.PosY) = (CreatureState.CentreOf(1), CreatureState.CentreOf(2));
        boulder.Health = sim.Database[VariableTypeId.BoulderInitialHealth];
        boulder.RollSpeed = sim.Database[VariableTypeId.BoulderSpeedTilesPerSecond] / SimulationTiming.OriginalTicksPerGameSecond;
        (boulder.RollX, boulder.RollSignX) = (0x1000, 1);
        for (int i = 0; i < 12 && LairRules.HasBed(world, sim.Database, owner); i++)
        {
            sim.Tick();
        }

        Assert.False(LairRules.HasBed(world, sim.Database, owner));
        Assert.Equal(CreatureStateMachine.Idle, owner.Dk2StateId);
        Assert.Single(Effects(events));
    }
}
