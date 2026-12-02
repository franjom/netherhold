// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Combat;
using DK2.Simulation.Commands;
using DK2.Simulation.Systems;

namespace DK2.Simulation.Tests;

public sealed class AlarmActionTests
{
    private const int StandingDown = 252;
    private const int RespondingToThreat = 251;
    private const byte AlarmAction = 79;
    private const byte AlarmArt = 29;

    [Fact]
    public void DefaultRuntimeStartsTheWorkersCountedActionBeforeTheLateAdvance()
    {
        (GameSimulation sim, CreatureState creature) = Start();
        sim.Tick();
        Assert.Equal(StandingDown, creature.Dk2StateId);
        Assert.Equal(AlarmAction, (byte)creature.IdleAction);
        Assert.Equal(AlarmArt, creature.ActionArtSlot);
        Assert.Equal(2, creature.ActionCount);
        Assert.Equal(1024, creature.ActionAnimationPhase);
        Assert.Equal(0, creature.ActionUntilTick);
        Assert.False(creature.ActionAnimationFlags.HasFlag(ActionAnimationFlags.Loop));
        Assert.False(creature.LateChooserOwnsArt);
    }

    [Fact]
    public void ANonWorkerEndsItsResponseWithoutStartingTheAlarmAction()
    {
        (GameSimulation sim, CreatureState creature) = Start(worker: false);
        sim.Tick();
        Assert.Equal(CreatureStateMachine.Idle, creature.Dk2StateId);
        Assert.Equal(IdleActionId.None, creature.IdleAction);
    }

    [Fact]
    public void TheStateWaitsForItsLiveActionRatherThanAnExpiredDeadline()
    {
        (GameSimulation sim, CreatureState creature) = Start();
        sim.Tick();
        creature.ActionUntilTick = 0;
        sim.Tick();
        Assert.Equal(StandingDown, creature.Dk2StateId);
        Assert.Equal(AlarmAction, (byte)creature.IdleAction);
        Assert.Equal(2048, creature.ActionAnimationPhase);
    }

    [Fact]
    public void StandingDownWaitsForAnotherRunningActionAsWell()
    {
        (GameSimulation sim, CreatureState creature) = Start();
        sim.Tick();
        creature.IdleAction = IdleActionId.Held;
        creature.ActionUntilTick = 0;
        sim.Tick();
        Assert.Equal(StandingDown, creature.Dk2StateId);
        Assert.Equal(IdleActionId.Held, creature.IdleAction);
    }

    [Fact]
    public void MissingOrdinaryArtStopsTheAlarmClockWithoutEndingItsAction()
    {
        (GameSimulation sim, CreatureState creature) = Start(ordinaryArt: false);
        sim.Run(6);
        Assert.Equal(StandingDown, creature.Dk2StateId);
        Assert.Equal(AlarmAction, (byte)creature.IdleAction);
        Assert.Equal(0, creature.ActionAnimationPhase);
    }

    [Fact]
    public void MissingActionArtStartsThenEndsAtTheNextPoll()
    {
        (GameSimulation sim, CreatureState creature) = Start(missingArt: true);
        sim.Tick();
        Assert.Equal(AlarmAction, (byte)creature.IdleAction);
        Assert.Equal(StandingDown, creature.Dk2StateId);
        sim.Tick();
        Assert.Equal(IdleActionId.None, creature.IdleAction);
        Assert.Equal(CreatureStateMachine.Idle, creature.Dk2StateId);
        Assert.Equal((39, true, 1024), ((int)creature.ActionArtSlot, creature.LateChooserOwnsArt, creature.ActionAnimationPhase));
    }

    [Theory]
    [InlineData(ActionAnimationFlags.None, 2, 1024, true, 2)]
    [InlineData(ActionAnimationFlags.Complete, 2, 1024, true, 1)]
    [InlineData(ActionAnimationFlags.Complete, 1, 1024, true, 255)]
    [InlineData(ActionAnimationFlags.Wrapped | ActionAnimationFlags.Loop, 4, 1024, true, 3)]
    [InlineData(ActionAnimationFlags.Complete, 0, 1024, false, 0)]
    [InlineData(ActionAnimationFlags.Wrapped | ActionAnimationFlags.Loop, 4, 0, false, 0)]
    public void ModeThreePollsTheLiveCycleAndStoppedRate(ActionAnimationFlags flags, byte count,
        int rate, bool running, byte remaining)
    {
        (GameSimulation sim, CreatureState creature) = Start(ordinaryArt: false);
        sim.Tick();
        creature.ActionAnimationFlags = flags;
        creature.ActionCount = count;
        creature.ActionAnimationRate = rate;
        sim.Tick();
        Assert.Equal(running ? AlarmAction : 0, (byte)creature.IdleAction);
        Assert.Equal(running ? StandingDown : CreatureStateMachine.Idle, creature.Dk2StateId);
        Assert.Equal(remaining, creature.ActionCount);
    }

    [Fact]
    public void CompletionHandsTheArtToTheOrdinaryChooserBeforeTheNextIdleHandler()
    {
        (GameSimulation sim, CreatureState creature) = Start();
        sim.Run(4);
        Assert.Equal(StandingDown, creature.Dk2StateId);
        Assert.True(creature.ActionAnimationFlags.HasFlag(ActionAnimationFlags.Complete));
        sim.Tick();
        Assert.Equal(1, creature.ActionCount);
        Assert.Equal(0, creature.ActionAnimationRate);
        Assert.Equal(StandingDown, creature.Dk2StateId);
        sim.Tick();
        Assert.Equal(CreatureStateMachine.Idle, creature.Dk2StateId);
        Assert.Equal(IdleActionId.None, creature.IdleAction);
        Assert.Equal(39, creature.ActionArtSlot);
        Assert.Equal(1024, creature.ActionAnimationPhase);
    }

    [Fact]
    public void SnapshotAndCopyKeepTheLiveActionThroughItsCompletion()
    {
        (GameSimulation sim, CreatureState creature) = Start();
        sim.Run(2);
        GameSimulation resumed = WorldSnapshot.FromBytes(WorldSnapshot.ToBytes(sim), sim.Database,
            SimulationSystems.Default());
        var copy = new CreatureState();
        copy.CopyFrom(creature);
        Assert.Equal(creature.IdleAction, copy.IdleAction);
        Assert.Equal(creature.ActionAnimationPhase, copy.ActionAnimationPhase);
        Assert.Equal(creature.ActionCount, copy.ActionCount);
        for (int i = 0; i < 6; i++)
        {
            Assert.Equal(sim.StateHash(), resumed.StateHash());
            sim.Tick();
            resumed.Tick();
        }
    }

    [Theory]
    [InlineData(ActionAnimationFlags.Loop, 2560)]
    [InlineData(ActionAnimationFlags.Loop | ActionAnimationFlags.Wrapped, 2560)]
    [InlineData(ActionAnimationFlags.Loop | ActionAnimationFlags.Complete, 4096)]
    [InlineData(ActionAnimationFlags.Complete, 1024)]
    [InlineData(ActionAnimationFlags.Wrapped, 1024)]
    public void BeginKeepsOnlyTheNativeMatchingLiveCache(ActionAnimationFlags flags, int expectedPhase)
    {
        (GameSimulation sim, CreatureState creature) = Start();
        creature.ActionArtSlot = AlarmArt;
        creature.ActionAnimationPhase = 1536;
        creature.ActionAnimationPreviousPhase = 512;
        creature.ActionAnimationRate = 1024;
        creature.ActionAnimationFlags = flags;
        sim.Tick();
        Assert.Equal(AlarmAction, (byte)creature.IdleAction);
        Assert.Equal(expectedPhase, creature.ActionAnimationPhase);
        Assert.Equal(2, creature.ActionCount);
        Assert.False(creature.ActionAnimationFlags.HasFlag(ActionAnimationFlags.Loop));
    }

    [Fact]
    public void AFreshClipConsumesOneMoreInstallerDrawThanTheRetainedClip()
    {
        (GameSimulation sim, CreatureState creature) = Start(randomArt: true);
        (GameSimulation retained, CreatureState cached) = Start(randomArt: true);
        cached.ActionArtSlot = AlarmArt;
        cached.ActionAnimationPhase = 700;
        cached.ActionAnimationPreviousPhase = 600;
        cached.ActionAnimationRate = 100;
        sim.Tick();
        retained.Tick();
        var expected = SimRandom.Restore(retained.Rng.SaveState());
        expected.NextInt(2);
        Assert.Equal(AlarmAction, (byte)creature.IdleAction);
        Assert.Equal(800, cached.ActionAnimationPhase);
        Assert.Equal(expected.NextInt(int.MaxValue), sim.Rng.NextInt(int.MaxValue));
    }

    [Fact]
    public void TheResponseRequestsOneSoundAndTheActionAddsNoTableSound()
    {
        (GameSimulation sim, CreatureState creature) = Start();
        var sink = new ListEventSink();
        sim.ObserveWith(sink);
        sim.Tick();
        ThingSoundRequest sound = Assert.Single(sink.Events.Where(e => e.ThingSound.HasValue)
            .Select(e => e.ThingSound!.Value));
        Assert.Equal(ThingSoundEvent.RespondedToThreat, sound.Event);
        Assert.Equal(SoundSourceId.Of(new CreatureId(creature.Id)), sound.Source);
        Assert.Equal(AlarmAction, (byte)creature.IdleAction);
    }

    [Fact]
    public void PickupInterruptsTheLiveActionBeforeTheHeldStateRuns()
    {
        (GameSimulation sim, CreatureState creature) = Start();
        sim.Tick();
        sim.Tick(InputFrame.Of(new PickUpCreatureCommand(PlayerIds.FirstKeeper, creature.Id)));
        Assert.NotEqual(AlarmAction, (byte)creature.IdleAction);
        sim.Run(2);
        Assert.True(creature.InHand);
        Assert.Equal(HandRules.HeldState, creature.Dk2StateId);
    }

    [Theory]
    [InlineData(false, 1024)]
    [InlineData(true, 0)]
    public void TheRequestedSlotUsesItsFallbackOrStartsTheStaticResource(bool staticArt, int phase)
    {
        (GameSimulation sim, CreatureState creature) = Start(fallback: !staticArt, staticArt: staticArt);
        sim.Tick();
        Assert.Equal(AlarmAction, (byte)creature.IdleAction);
        Assert.Equal(AlarmArt, creature.ActionArtSlot);
        Assert.Equal(phase, creature.ActionAnimationPhase);
        sim.Tick();
        Assert.Equal(staticArt ? IdleActionId.None : (IdleActionId)AlarmAction, creature.IdleAction);
    }

    private static (GameSimulation Simulation, CreatureState Creature) Start(bool worker = true,
        bool ordinaryArt = true, bool missingArt = false, bool randomArt = false,
        bool fallback = false, bool staticArt = false)
    {
        var slots = new CreatureAnimationTiming[CreatureDef.ArtSlotCount];
        if (ordinaryArt)
        {
            slots[39] = new CreatureAnimationTiming { ResourceType = 6, FrameCount = 20, FramesPerSecond = 20 };
        }
        if (!missingArt)
        {
            slots[AlarmArt] = new CreatureAnimationTiming { ResourceType = 6, FrameCount = 20, FramesPerSecond = 20 };
        }
        if (randomArt) { slots[AlarmArt] = slots[AlarmArt] with { Flags = (CreatureAnimationFlags)0x800 }; }
        if (fallback) { slots[1] = slots[AlarmArt]; slots[AlarmArt] = default; }
        if (staticArt) { slots[AlarmArt] = new CreatureAnimationTiming { ResourceType = 5 }; }
        CreatureDef basis = Dk2TerrainFixture.Goblin();
        CreatureDef definition = basis with
        {
            CreatureId = 60, ArtSlots = slots,
            Flags = worker ? basis.Flags | CreatureFlags.IsWorker : basis.Flags & ~CreatureFlags.IsWorker,
        };
        GameDatabase database = Dk2TerrainFixture.Database(definition);
        var world = WorldState.FromMap(database, Dk2TerrainFixture.Map(),
            [PlayerIds.Unowned, PlayerIds.Neutral, PlayerIds.FirstKeeper]);
        world.Tile(new TilePos(3, 3)).TerrainId = Dk2TerrainFixture.ClaimedPath;
        world.Tile(new TilePos(3, 3)).OwnerPlayerId = PlayerIds.FirstKeeper;
        CreatureState creature = world.SpawnCreature(database, definition.CreatureId, PlayerIds.FirstKeeper, new TilePos(3, 3));
        StatePlacement.Place(creature, RespondingToThreat);
        creature.StateEnteredTick = -1;
        return (new GameSimulation(database, world, 42, SimulationSystems.Default()), creature);
    }
}
