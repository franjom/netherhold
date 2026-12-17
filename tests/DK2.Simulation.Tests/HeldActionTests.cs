// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Systems;
using DK2.Simulation.Commands;

namespace DK2.Simulation.Tests;

public sealed class HeldActionTests
{
    private static (GameDatabase Database, WorldState World, CreatureState Creature) Setup(byte owner = 3, bool worker = false, bool good = false, bool art = false)
    {
        GameDatabase database = Dk2TerrainFixture.Database();
        if (good)
        {
            database = new GameDatabase(database.Terrain.Values, database.Rooms.Values,
                database.Creatures.Values.Select(c => c with { Flags = c.Flags | CreatureFlags.IsGood }),
                database.Variables, objects: database.Objects.Values);
        }
        if (art)
        {
            var slots = new CreatureAnimationTiming[CreatureDef.ArtSlotCount];
            slots[11] = new CreatureAnimationTiming { ResourceType = 6, FrameCount = 20, FramesPerSecond = 20 };
            database = new GameDatabase(database.Terrain.Values, database.Rooms.Values,
                database.Creatures.Values.Select(c => c with { ArtSlots = slots }),
                database.Variables, objects: database.Objects.Values);
        }
        var world = WorldState.FromMap(database, Dk2TerrainFixture.Map(), [(byte)3, (byte)4, PlayerIds.Good]);
        CreatureState creature = world.SpawnCreature(database,
            worker ? Dk2TerrainFixture.ImpCreatureId : Dk2TerrainFixture.GoblinCreatureId, owner, new TilePos(2, 2));
        creature.Dk2StateId = 78;
        creature.InHand = true;
        world.Player(3).Hand.Add(HandItem.Of(creature));
        return (database, world, creature);
    }

    [Theory]
    [InlineData(3, false)]
    [InlineData(0, false)]
    [InlineData(3, true)]
    public void SharedDispatcherStartsHeldActionForEveryCreatureKind(byte owner, bool worker)
    {
        (GameDatabase database, WorldState world, CreatureState creature) = Setup(owner, worker);
        var simulation = new GameSimulation(database, world, 1, [new CreatureExperienceSystem(), new CreatureJobSystem(), new HeroSystem(), new ImpTaskSystem()]);
        simulation.Tick();
        Assert.Equal(18, CreatureCurrentAction.IndexOf(creature, database.CreatureById(creature.CreatureTypeId), new GameTick(1)));
        Assert.Equal(11, creature.ActionArtSlot);
        simulation.Run(20);
        Assert.Equal(IdleActionId.Held, creature.IdleAction);
    }

    [Fact]
    public void State78HasNoAgeOrInHandGuardAndPreservesABusyAction()
    {
        (GameDatabase database, WorldState world, CreatureState creature) = Setup();
        creature.InHand = false;
        creature.ActionUntilTick = 10;
        var simulation = new GameSimulation(database, world, 1, [new CreatureExperienceSystem()]);
        simulation.Tick();
        Assert.Equal(IdleActionId.None, creature.IdleAction);
        creature.ActionUntilTick = 0;
        creature.StateEnteredTick = simulation.CurrentTick.Value;
        simulation.Tick();
        Assert.Equal(IdleActionId.Held, creature.IdleAction);
    }

    [Theory]
    [InlineData(0, 0, 0, 0)]
    [InlineData(100, 100, 1000, 2)]
    public void CustomHandlerNeverCompletesWithMissingOrFinishedArt(int rate, int phase, int flags, byte count)
    {
        (GameDatabase database, WorldState world, CreatureState creature) = Setup();
        creature.IdleAction = IdleActionId.Held;
        creature.ActionAnimationRate = rate;
        creature.ActionAnimationPhase = phase;
        creature.ActionAnimationFlags = (ActionAnimationFlags)flags;
        creature.ActionCount = count;
        var simulation = new GameSimulation(database, world, 1, [new CreatureExperienceSystem()]);
        simulation.Run(5);
        Assert.Equal(IdleActionId.Held, creature.IdleAction);
        Assert.Equal(count, creature.ActionCount);
    }

    [Theory]
    [InlineData(0, 0, true)]
    [InlineData(1000, 100, true)]
    [InlineData(100, 1000, false)]
    [InlineData(100, 100, false)]
    public void HeldSoundUsesStoredPreviousPhaseOrExactZero(int previous, int phase, bool expected)
    {
        (GameDatabase database, WorldState world, CreatureState creature) = Setup();
        creature.IdleAction = IdleActionId.Held;
        creature.ActionAnimationPhase = phase;
        creature.ActionAnimationPreviousPhase = previous;
        creature.ActionAnimationRate = 2000;
        var sink = new ListEventSink();
        var simulation = new GameSimulation(database, world, 1, [new CreatureExperienceSystem()]);
        simulation.ObserveWith(sink);
        simulation.Tick();
        Assert.Equal(expected ? 1 : 0, sink.Events.Count(e => e.ThingSound.HasValue));
    }

    [Theory]
    [InlineData(0, 0xCC)]
    [InlineData(4, 0xCC)]
    [InlineData(5, 0xC9)]
    [InlineData(-1, 0xC9)]
    [InlineData(4294967296, 0xCC)]
    public void SoundUsesStrictUnsignedReversedDeadlineDifference(long deadline, ushort sound)
    {
        (GameDatabase database, WorldState world, CreatureState creature) = Setup();
        creature.IdleAction = IdleActionId.Held;
        creature.StateDeadlineTick = deadline;
        var sink = new ListEventSink();
        var simulation = new GameSimulation(database, world, 1, [new CreatureExperienceSystem()]);
        simulation.ObserveWith(sink);
        simulation.Tick();
        ThingSoundRequest request = Assert.Single(sink.Events, e => e.ThingSound.HasValue).ThingSound!.Value;
        Assert.Equal(sound, (ushort)request.Event);
        Assert.Equal(new PlayerId(3), request.ViewerOnlyFor);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void OnlyTheLastThingInTheViewersHandCanSpeak(bool objectOnTop, bool otherViewer)
    {
        (GameDatabase database, WorldState world, CreatureState creature) = Setup();
        creature.IdleAction = IdleActionId.Held;
        if (otherViewer) { world.LocalPlayerId = new PlayerId(4); }
        else if (objectOnTop) { world.Player(3).Hand.Add(HandItem.Of(world.SpawnObject(database, 1, 2, 2))); }
        else { world.Player(3).Hand.Clear(); }
        var sink = new ListEventSink();
        var simulation = new GameSimulation(database, world, 1, [new CreatureExperienceSystem()]);
        simulation.ObserveWith(sink);
        simulation.Tick();
        Assert.DoesNotContain(sink.Events, e => e.ThingSound.HasValue);
    }

    [Fact]
    public void AnimationAdvanceRetainsPreviousPhaseAndCopiesItThroughSaveAndHash()
    {
        (GameDatabase database, WorldState world, CreatureState creature) = Setup();
        creature.ActionArtSlot = 11;
        creature.ActionAnimationPhase = 3900;
        creature.ActionAnimationPreviousPhase = 12;
        creature.ActionAnimationRate = 300;
        creature.ActionAnimationFlags = ActionAnimationFlags.Loop;
        var slots = new CreatureAnimationTiming[CreatureDef.ArtSlotCount];
        slots[11] = new CreatureAnimationTiming { ResourceType = 6, FrameCount = 10, FramesPerSecond = 20 };
        ActionAnimationClock.Advance(creature, database.CreatureById(creature.CreatureTypeId) with { ArtSlots = slots });
        Assert.Equal(3900, creature.ActionAnimationPreviousPhase);
        var simulation = new GameSimulation(database, world, 1, []);
        ulong before = simulation.StateHash();
        creature.ActionAnimationPreviousPhase++;
        Assert.NotEqual(before, simulation.StateHash());
        Assert.Equal(creature.ActionAnimationPreviousPhase, WorldState.CopyOf(world).Creatures[0].ActionAnimationPreviousPhase);
        GameSimulation restored = WorldSnapshot.FromBytes(WorldSnapshot.ToBytes(simulation), database, []);
        Assert.Equal(simulation.StateHash(), restored.StateHash());
        Assert.Equal(creature.ActionAnimationPreviousPhase, restored.World.Creatures[0].ActionAnimationPreviousPhase);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public void GoodWorkersSpeakAndOrdinaryWorkersStaySilent(bool good, bool audible)
    {
        (GameDatabase database, WorldState world, CreatureState creature) = Setup(worker: true, good: good);
        creature.IdleAction = IdleActionId.Held;
        var sink = new ListEventSink();
        var simulation = new GameSimulation(database, world, 1, [new CreatureExperienceSystem()]);
        simulation.ObserveWith(sink);
        simulation.Tick();
        Assert.Equal(audible ? 1 : 0, sink.Events.Count(e => e.ThingSound.HasValue));
    }

    [Fact]
    public void PossessionSuppressesStateHandlerButStillPollsAnExistingAction()
    {
        (GameDatabase database, WorldState world, CreatureState creature) = Setup();
        creature.Possessed = true;
        var sink = new ListEventSink();
        var simulation = new GameSimulation(database, world, 1, [new CreatureExperienceSystem()]);
        simulation.ObserveWith(sink);
        simulation.Tick();
        Assert.Equal(IdleActionId.None, creature.IdleAction);
        creature.IdleAction = IdleActionId.Held;
        simulation.Tick();
        Assert.Equal(IdleActionId.Held, creature.IdleAction);
        Assert.Single(sink.Events, e => e.ThingSound.HasValue);
    }

    [Theory]
    [InlineData(0, ActionAnimationFlags.None, 123, 456)]
    [InlineData(100, ActionAnimationFlags.Complete, 4096, 4096)]
    public void StalledAndCompletedClockPreserveNativePreviousPhaseRules(int rate, ActionAnimationFlags flags, int expectedPhase, int expectedPrevious)
    {
        (GameDatabase database, WorldState world, CreatureState creature) = Setup(art: true);
        creature.ActionArtSlot = 11;
        creature.ActionAnimationPhase = 123;
        creature.ActionAnimationPreviousPhase = 456;
        creature.ActionAnimationRate = rate;
        creature.ActionAnimationFlags = flags;
        ActionAnimationClock.Advance(creature, database.CreatureById(creature.CreatureTypeId));
        Assert.Equal(expectedPhase, creature.ActionAnimationPhase);
        Assert.Equal(expectedPrevious, creature.ActionAnimationPreviousPhase);
    }

    /// <summary>The stamp is renewed for a creature already in 75 too: the skip at <c>0x004BFBF8</c>
    /// never fires (DK2-101).</summary>
    [Theory]
    [InlineData(false, 9)]
    [InlineData(true, 9)]
    public void PickupPreparationStampsEveryPreparation(bool alreadyPrepared, long expectedStamp)
    {
        (GameDatabase database, WorldState world, CreatureState creature) = Setup();
        creature.InHand = false;
        world.Player(3).Hand.Clear();
        creature.Dk2StateId = alreadyPrepared ? HandRules.PreparationState : CreatureStateMachine.Idle;
        creature.StateDeadlineTick = 123;
        var simulation = new GameSimulation(database, world, 1, [new HandSystem()]);
        simulation.Run(9);
        simulation.Tick(InputFrame.Of(new PickUpCreatureCommand(3, creature.Id)));
        Assert.Equal(expectedStamp, creature.StateDeadlineTick);
        simulation.Run(2);
        Assert.True(creature.InHand);
        Assert.Equal(HandRules.HeldState, creature.Dk2StateId);
        Assert.Equal(expectedStamp, creature.StateDeadlineTick);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void DropEnters76AndRetainsHeldActionUntilTheDeferredLandingReplacesIt(bool worker)
    {
        (GameDatabase database, WorldState world, CreatureState creature) = Setup(worker: worker);
        creature.IdleAction = IdleActionId.Held;
        var simulation = new GameSimulation(database, world, 1, [new HandSystem(), new CreatureExperienceSystem()]);
        simulation.Tick(InputFrame.Of(new DropCommand(3, new TilePos(2, 2))));
        Assert.False(creature.InHand);
        Assert.True(creature.LandingPending);
        Assert.Equal((byte)76, creature.Dk2StateId);
        Assert.Equal(IdleActionId.Held, creature.IdleAction);
        simulation.Tick();
        Assert.False(creature.LandingPending);
        Assert.Equal(worker ? IdleActionId.None : IdleActionId.Stun, creature.IdleAction);
        Assert.NotEqual(IdleActionId.Held, creature.IdleAction);
        if (!worker)
        {
            Assert.Equal(255, creature.Dk2StateId);
            Assert.Equal(24, creature.ActionArtSlot);
            Assert.Equal(2, creature.ActionCount);
        }
    }

    [Fact]
    public void FloorContactAttemptsIdleAndEndsHeldActionBeforeTheHealthGuardReturns()
    {
        (GameDatabase database, WorldState world, CreatureState creature) = Setup();
        creature.IdleAction = IdleActionId.Held;
        var simulation = new GameSimulation(database, world, 1, [new HandSystem()]);
        simulation.Tick(InputFrame.Of(new DropCommand(3, new TilePos(2, 2))));
        Assert.Equal(DropLandingRules.LandingState, creature.Dk2StateId);
        Assert.Equal(IdleActionId.Held, creature.IdleAction);
        creature.Health = 0;
        simulation.Tick();
        Assert.False(creature.LandingPending);
        Assert.Equal(CreatureStateMachine.Idle, creature.Dk2StateId);
        Assert.Equal(IdleActionId.None, creature.IdleAction);
    }

    [Fact]
    public void SharedPipelineRequestsHeldSoundOnTheClipWrapWithoutRestartingIt()
    {
        (GameDatabase database, WorldState world, CreatureState creature) = Setup(art: true);
        var sink = new ListEventSink();
        var simulation = new GameSimulation(database, world, 1, [new CreatureExperienceSystem(), new CreatureJobSystem(), new HeroSystem()]);
        simulation.ObserveWith(sink);
        simulation.Run(4);
        Assert.Equal(IdleActionId.Held, creature.IdleAction);
        Assert.Equal(0, creature.ActionAnimationPhase);
        Assert.Equal(3072, creature.ActionAnimationPreviousPhase);
        Assert.DoesNotContain(sink.Events, e => e.ThingSound.HasValue);
        simulation.Tick();
        Assert.Single(sink.Events, e => e.ThingSound.HasValue);
        Assert.Equal(1024, creature.ActionAnimationPhase);
    }

    [Fact]
    public void SegmentCarryKeepsThePreviousPhaseBeforeChangingTheRate()
    {
        (GameDatabase database, WorldState world, CreatureState creature) = Setup();
        var slots = new CreatureAnimationTiming[CreatureDef.ArtSlotCount];
        slots[11] = new CreatureAnimationTiming { ResourceType = 6, FrameCount = 20, FramesPerSecond = 20,
            Flags = CreatureAnimationFlags.StartSegment, StartSegmentFrames = 10 };
        CreatureDef definition = database.CreatureById(creature.CreatureTypeId) with { ArtSlots = slots };
        creature.ActionArtSlot = 11;
        creature.ActionAnimationPhase = 3900;
        creature.ActionAnimationRate = 300;
        creature.ActionAnimationFlags = ActionAnimationFlags.InStart | ActionAnimationFlags.Loop;
        ActionAnimationClock.Advance(creature, definition);
        Assert.Equal(3900, creature.ActionAnimationPreviousPhase);
        Assert.NotEqual(300, creature.ActionAnimationRate);
        Assert.InRange(creature.ActionAnimationPhase, 0, 4095);
        ActionAnimationClock.Begin(creature, definition, 5, new SimRandom(1));
        Assert.Equal(0, creature.ActionAnimationPreviousPhase);
        Assert.Equal(0, creature.ActionAnimationPhase);
    }

}
