// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Systems;

namespace DK2.Simulation.Tests;

public sealed class SleepingActionTests
{
    [Fact]
    public void CompletionRetainsTheLoopRemainderAndPreviousPhase()
    {
        (GameSimulation sim, CreatureState creature, _) = Start();
        sim.Tick();
        creature.ActionAnimationPhase = 31;
        creature.ActionAnimationPreviousPhase = 3900;
        creature.ActionAnimationFlags |= ActionAnimationFlags.Wrapped;
        sim.Tick();
        Assert.Equal(31, creature.ActionAnimationPreviousPhase);
        Assert.Equal(1055, creature.ActionAnimationPhase);
        Assert.True((creature.ActionAnimationFlags & ActionAnimationFlags.Wrapped) != 0);
    }

    [Fact]
    public void StickyWrapRestartsEachPollButTableSoundUsesTheActualPreviousPhase()
    {
        (GameSimulation sim, CreatureState creature, ListEventSink sink) = Start();
        sim.Run(4);
        sim.Tick();
        Assert.Equal(4, sink.Events.Count(e => e.ThingSound.HasValue));
        sim.Tick();
        Assert.Equal(5, sink.Events.Count(e => e.ThingSound.HasValue));
        sim.Tick();
        Assert.Equal(6, sink.Events.Count(e => e.ThingSound.HasValue));
        Assert.Equal(3072, creature.ActionAnimationPhase);
    }

    [Fact]
    public void ASameSlotLoopWithItsPreviousPhaseAheadRequestsBothSounds()
    {
        (GameSimulation sim, CreatureState creature, ListEventSink sink) = Start();
        creature.ActionArtSlot = 12;
        creature.ActionAnimationPhase = 1300;
        creature.ActionAnimationPreviousPhase = 2000;
        creature.ActionAnimationRate = 1024;
        creature.ActionAnimationFlags = ActionAnimationFlags.Loop;
        sim.Tick();
        Assert.Equal(2324, creature.ActionAnimationPhase);
        Assert.Equal(2, sink.Events.Count(e => e.ThingSound.HasValue));
    }

    [Fact]
    public void BusyActionKeepsItsClockAndSkipsTheSleepingSounds()
    {
        (GameSimulation sim, CreatureState creature, ListEventSink sink) = Start();
        creature.ActionUntilTick = 100;
        sim.Tick();
        Assert.Equal(100, creature.ActionUntilTick);
        Assert.Equal(IdleActionId.None, creature.IdleAction);
        Assert.DoesNotContain(sink.Events, e => e.ThingSound.HasValue);
    }

    [Fact]
    public void LosingTheLairReturnsToIdleWhileTheSleepingActionRemains()
    {
        (GameSimulation sim, CreatureState creature, _) = Start();
        sim.Tick();
        sim.World.Tile(creature.Tile).TerrainId = Dk2TerrainFixture.ClaimedPath;
        sim.Tick();
        Assert.Equal(CreatureStateMachine.Idle, creature.Dk2StateId);
        Assert.Equal(IdleActionId.Sleep, creature.IdleAction);
        Assert.True(CreatureCurrentAction.IsRunning(creature, sim.CurrentTick));
    }

    [Fact]
    public void ARunningSleepingActionSurvivesTheBedEnteringItsOwnersHand()
    {
        (GameSimulation sim, CreatureState creature, _) = Start();
        sim.Tick();
        ObjectState bed = LairRules.BedOf(sim.World, sim.Database, creature)!;
        sim.World.Player(bed.OwnerPlayerId).Hand.Add(HandItem.Of(bed));
        sim.Tick();
        Assert.Equal(CreatureStateMachine.Idle, creature.Dk2StateId);
        Assert.Equal(IdleActionId.Sleep, creature.IdleAction);
    }

    [Fact]
    public void OrdinaryRestedWakeEndsAnAlreadyRunningSleepingAction()
    {
        (GameSimulation sim, CreatureState creature, _) = Start();
        sim.Tick();
        creature.SleepDebtTicks = 0;
        sim.Tick();
        Assert.Equal(CreatureStateMachine.Idle, creature.Dk2StateId);
        Assert.Equal(IdleActionId.None, creature.IdleAction);
        Assert.False(CreatureCurrentAction.IsRunning(creature, sim.CurrentTick));
    }

    [Fact]
    public void MistressWaitsForTheBedEntryClipButCanWakeBeforeItEnds()
    {
        (GameSimulation sim, CreatureState creature, ListEventSink sink) = Start(mistress: true);
        sim.Run(5);
        Assert.Equal(IdleActionId.None, creature.IdleAction);
        Assert.DoesNotContain(sink.Events, e => e.ThingSound.HasValue);
        sim.Tick();
        Assert.Equal(IdleActionId.Sleep, creature.IdleAction);

        (GameSimulation early, CreatureState rested, _) = Start(mistress: true);
        rested.SleepDebtTicks = 0;
        early.Tick();
        Assert.Equal(LairRules.MistressBedExitState, rested.Dk2StateId);
        Assert.Equal(IdleActionId.None, rested.IdleAction);
    }

    [Fact]
    public void SleepDoesNotTurnAnAlreadyAlignedCreatureOrResetItsRouteOptions()
    {
        (GameSimulation sim, CreatureState creature, _) = Start();
        creature.Heading = 717;
        creature.RouteOptions = Navigation.MoveOptions.Spot;
        sim.Tick();
        Assert.Equal(717, creature.Heading);
        Assert.Equal(Navigation.MoveOptions.Spot, creature.RouteOptions);
    }

    [Fact]
    public void SleepBeginsAction24AndRestartsAfterTheLoopWraps()
    {
        (GameSimulation sim, CreatureState creature, ListEventSink sink) = Start();
        sim.Tick();
        Assert.Equal(24, CreatureCurrentAction.IndexOf(creature, sim.Database.CreatureById(creature.CreatureTypeId), sim.CurrentTick));
        Assert.Equal(12, creature.ActionArtSlot);
        Assert.Equal(1024, creature.ActionAnimationPhase);
        Assert.Equal(2, sink.Events.Count(e => e.ThingSound.HasValue));
        sim.Run(3);
        Assert.Equal(0, creature.ActionAnimationPhase);
        sim.Tick();
        Assert.Equal(1024, creature.ActionAnimationPhase);
        Assert.Equal(4, sink.Events.Count(e => e.ThingSound.HasValue));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MissingArtSkipsActionButDoesNotPreventWaking(bool missingArt)
    {
        (GameSimulation sim, CreatureState creature, ListEventSink sink) = Start(missingArt);
        creature.SleepDebtTicks = 0;
        sim.Tick();
        Assert.Equal(CreatureStateMachine.Idle, creature.Dk2StateId);
        Assert.False(CreatureCurrentAction.IsRunning(creature, sim.CurrentTick));
        Assert.Equal(missingArt ? 0 : 2, sink.Events.Count(e => e.ThingSound.HasValue));
    }

    [Fact]
    public void ABedInItsOwnersHandRefusesSleepAfterTheHooksDebt()
    {
        (GameSimulation sim, CreatureState creature, ListEventSink sink) = Start();
        ObjectState bed = LairRules.BedOf(sim.World, sim.Database, creature)!;
        sim.World.Player(creature.OwnerPlayerId).Hand.Add(HandItem.Of(bed));
        sim.Tick();
        Assert.Equal(CreatureStateMachine.Idle, creature.Dk2StateId);
        Assert.Equal(99, creature.SleepDebtTicks);   // 0x0047AC0B, ahead of 83's handler
        Assert.DoesNotContain(sink.Events, e => e.ThingSound.HasValue);
    }

    [Fact]
    public void SaveRestoresTheSleepingActionAndContinuesIdentically()
    {
        (GameSimulation sim, CreatureState creature, _) = Start();
        sim.Run(2);
        Assert.Equal(24, CreatureCurrentAction.IndexOf(creature, sim.Database.CreatureById(creature.CreatureTypeId), sim.CurrentTick));
        GameSimulation restored = WorldSnapshot.FromBytes(WorldSnapshot.ToBytes(sim), sim.Database, [new CreatureSleepSystem()]);
        for (int i = 0; i < 10; i++)
        {
            sim.Tick();
            restored.Tick();
            Assert.Equal(sim.StateHash(), restored.StateHash());
        }
    }

    private static (GameSimulation Sim, CreatureState Creature, ListEventSink Sink) Start(bool missingArt = false, bool mistress = false)
    {
        var slots = new CreatureAnimationTiming[CreatureDef.ArtSlotCount];
        if (!missingArt)
        {
            slots[12] = new CreatureAnimationTiming { ResourceType = 6, FrameCount = 20, FramesPerSecond = 20 };
        }
        CreatureDef definition = Dk2TerrainFixture.Goblin() with { CreatureId = 60, ArtSlots = slots, TimeAwake = 1000,
            LairObjectId = mistress ? LairRules.MistressBedObjectId : Dk2TerrainFixture.Goblin().LairObjectId };
        GameDatabase database = Dk2TerrainFixture.Database(definition);
        if (mistress)
        {
            var bedSlots = new CreatureAnimationTiming[8];
            bedSlots[7] = new CreatureAnimationTiming { ResourceType = 6, FrameCount = 20, FramesPerSecond = 20 };
            ObjectDef bed = database.ObjectById(Dk2TerrainFixture.Goblin().LairObjectId)! with
                { ObjectId = LairRules.MistressBedObjectId, Name = "Test bed", ArtSlots = bedSlots };
            database = new GameDatabase(database.Terrain.Values, database.Rooms.Values, database.Creatures.Values,
                database.Variables, objects: database.Objects.Values.Where(o => o.ObjectId != bed.ObjectId).Append(bed));
        }
        var world = WorldState.FromMap(database, Dk2TerrainFixture.Map(), [PlayerIds.Unowned, PlayerIds.Neutral, PlayerIds.FirstKeeper]);
        var at = new TilePos(2, 2);
        RoomRules.Place(database, ref world.Tile(at), database.Room(RoomTypeId.Lair), PlayerIds.FirstKeeper);
        CreatureState creature = world.SpawnCreature(database, definition.CreatureId, PlayerIds.FirstKeeper, at).Unstaggered();
        LairRules.PlaceBed(world, database, creature, world.TileIndex(at));
        creature.SleepDebtTicks = 100;
        StatePlacement.Place(creature, LairRules.SleepingState);
        creature.StateEnteredTick = 0;
        var sim = new GameSimulation(database, world, 42, [new CreatureStatusSystem(), new CreatureSleepSystem()]);
        var sink = new ListEventSink();
        sim.ObserveWith(sink);
        return (sim, creature, sink);
    }
}
