// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Combat;
using DK2.Simulation.Systems;

namespace DK2.Simulation.Tests;

public sealed class StunActionTests
{
    [Theory]
    [InlineData(255, false)]
    [InlineData(256, false)]
    [InlineData(255, true)]
    public void DirectEntryBeforeTheCreatureSweepPollsTheHandlerInTheSameTurn(int state, bool missingArt)
    {
        (GameSimulation sim, CreatureState creature) = Start(state, missingArt);
        sim.Tick();
        Assert.Equal(state == 255 ? 52 : 0, CreatureCurrentAction.IndexOf(creature, sim.Database.CreatureById(creature.CreatureTypeId), sim.CurrentTick));
        Assert.Equal(24, creature.ActionArtSlot);
        Assert.Equal(missingArt ? 4096 : 1024, creature.ActionAnimationPhase);
        Assert.Equal(state == 255 ? 2 : 0, creature.ActionCount);
        Assert.True(creature.ActionAnimationFlags.HasFlag(ActionAnimationFlags.Stop));
    }

    [Theory]
    [InlineData(255, true)]
    [InlineData(256, false)]
    public void CallbackSetsStopAndHoldsOnlyRawState255RegardlessOfCompletedArt(int state, bool holds)
    {
        (GameSimulation sim, CreatureState creature) = Start(state);
        sim.Tick();
        creature.ActionAnimationFlags |= ActionAnimationFlags.Complete;
        creature.ActionAnimationRate = 0;
        sim.Tick();
        Assert.True(creature.ActionAnimationFlags.HasFlag(ActionAnimationFlags.Stop));
        Assert.Equal(holds ? 52 : 0, (int)creature.IdleAction);
        Assert.Equal(holds ? 2 : 0, creature.ActionCount);
        Assert.Equal(24, creature.ActionArtSlot);
    }

    [Fact]
    public void RetainedArtAdvancesAfterCallbackLossUnlessAnotherActionOwnsTheCreature()
    {
        (GameSimulation sim, CreatureState creature) = Start(256);
        sim.Tick();
        Assert.Equal(1024, creature.ActionAnimationPhase);
        sim.Tick();
        Assert.Equal(2048, creature.ActionAnimationPhase);
        creature.SwingInProgress = true;
        sim.Tick();
        Assert.Equal(2048, creature.ActionAnimationPhase);
    }

    [Fact]
    public void StopRunsThroughAuthoredStartMainAndEndWhileState255KeepsTheAction()
    {
        (GameSimulation sim, CreatureState creature) = Start(255, segments: true);
        sim.Tick();
        for (int i = 0; i < 12 && !creature.ActionAnimationFlags.HasFlag(ActionAnimationFlags.InEnd); i++)
        {
            sim.Tick();
        }
        Assert.False(creature.ActionAnimationFlags.HasFlag(ActionAnimationFlags.InStart));
        Assert.True(creature.ActionAnimationFlags.HasFlag(ActionAnimationFlags.InEnd));
        Assert.False(creature.ActionAnimationFlags.HasFlag(ActionAnimationFlags.Complete));
        for (int i = 0; i < 12 && !creature.ActionAnimationFlags.HasFlag(ActionAnimationFlags.Complete); i++)
        {
            sim.Tick();
        }
        Assert.True(creature.ActionAnimationFlags.HasFlag(ActionAnimationFlags.Complete));
        sim.Tick();
        Assert.Equal(0, creature.ActionAnimationRate);
        Assert.Equal(52, (int)creature.IdleAction);
        Assert.Equal(2, creature.ActionCount);
    }

    [Fact]
    public void ExpiryReplacesStunBeforeInstallingTheGetUpDeadline()
    {
        (GameSimulation sim, CreatureState creature) = Start(255, statusSystem: true);
        sim.Tick();
        creature.StunTicks = 1;
        sim.Tick();
        Assert.Equal(257, creature.Dk2StateId);
        Assert.Equal(IdleActionId.None, creature.IdleAction);
        long deadline = creature.ActionUntilTick;
        Assert.True(deadline > sim.CurrentTick.Value);
        sim.Tick();
        Assert.Equal(deadline, creature.ActionUntilTick);
        Assert.Equal(257, creature.Dk2StateId);
        Assert.Equal(IdleActionId.None, creature.IdleAction);
    }

    [Fact]
    public void SaveRestoresTheHeldCallbackAndClock()
    {
        (GameSimulation sim, _) = Start(255);
        sim.Run(2);
        GameSimulation restored = WorldSnapshot.FromBytes(WorldSnapshot.ToBytes(sim), sim.Database, [new CreatureExperienceSystem()]);
        for (int i = 0; i < 8; i++)
        {
            sim.Tick();
            restored.Tick();
            Assert.Equal(sim.StateHash(), restored.StateHash());
        }
    }

    [Fact]
    public void LosingState255ClearsOnlyTheActionMetadata()
    {
        (GameSimulation sim, CreatureState creature) = Start(255);
        sim.Run(2);
        StatePlacement.Place(creature, CreatureStateMachine.Idle);
        sim.Tick();
        Assert.Equal(IdleActionId.None, creature.IdleAction);
        Assert.Equal(24, creature.ActionArtSlot);
        Assert.True(creature.ActionAnimationFlags.HasFlag(ActionAnimationFlags.Stop));
    }

    [Fact]
    public void StarterRequestsKnockdownSoundAndBeginsBeforeEntering255()
    {
        (GameSimulation sim, CreatureState creature) = Start(209);
        var sink = new ListEventSink();
        sim.ObserveWith(sink);
        sim.Tick();
        Assert.Equal(255, creature.Dk2StateId);
        Assert.Equal(52, (int)creature.IdleAction);
        Assert.Single(sink.Events, e => e.ThingSound?.Event == ThingSoundEvent.KnockedDown);
    }

    [Fact]
    public void ReplacementClearsTheOldSwingAndRetainsAMatchingClock()
    {
        (GameSimulation sim, CreatureState creature) = Start(255);
        creature.SwingInProgress = true;
        creature.ActionArtSlot = 24;
        creature.ActionAnimationPhase = 700;
        creature.ActionAnimationPreviousPhase = 600;
        creature.ActionAnimationRate = 100;
        creature.ActionAnimationFlags = ActionAnimationFlags.Loop;
        sim.Tick();
        Assert.False(creature.SwingInProgress);
        Assert.Equal(800, creature.ActionAnimationPhase);
        Assert.Equal(700, creature.ActionAnimationPreviousPhase);
        Assert.Equal(2, creature.ActionCount);
    }

    private static (GameSimulation Sim, CreatureState Creature) Start(int state, bool missingArt = false, bool statusSystem = false, bool segments = false)
    {
        var slots = new CreatureAnimationTiming[CreatureDef.ArtSlotCount];
        if (!missingArt)
        {
            slots[24] = new CreatureAnimationTiming
            {
                ResourceType = 6, FrameCount = 20, FramesPerSecond = 20,
                Flags = segments ? CreatureAnimationFlags.StartSegment | CreatureAnimationFlags.EndSegment : CreatureAnimationFlags.None,
                StartSegmentFrames = segments ? (byte)5 : (byte)0,
                EndSegmentFrames = segments ? (byte)5 : (byte)0,
            };
        }
        CreatureDef definition = Dk2TerrainFixture.Goblin() with { CreatureId = 60, ArtSlots = slots, StunDuration = Fp32.FromDouble(30), GetUpFrames = 20, GetUpFramesPerSecond = 20 };
        GameDatabase database = Dk2TerrainFixture.Database(definition);
        var world = WorldState.FromMap(database, Dk2TerrainFixture.Map(), [PlayerIds.Unowned, PlayerIds.Neutral, PlayerIds.FirstKeeper]);
        CreatureState creature = world.SpawnCreature(database, definition.CreatureId, PlayerIds.FirstKeeper, new TilePos(3, 3));
        return (new GameSimulation(database, world, 42, [new BeginSystem(creature, state), statusSystem ? new CreatureStatusSystem() : new CreatureExperienceSystem()]), creature);
    }

    private sealed class BeginSystem : ISimulationSystem
    {
        private readonly CreatureState _creature;
        private readonly int _state;

        public BeginSystem(CreatureState creature, int state)
        {
            _creature = creature;
            _state = state;
        }

        public string Name { get { return nameof(BeginSystem); } }

        public void Execute(SimulationContext context)
        {
            if (context.Tick.Value == 0)
            {
                CreatureDef definition = context.Database.CreatureById(_creature.CreatureTypeId);
                Assert.True(_state == StatusEffectRules.StunStarterState
                    ? StatusEffectRules.StunFromStarter(context, _creature, definition)
                    : StatusEffectRules.StunInto(context, _creature, definition, _state, "test"));
            }
        }
    }
}
