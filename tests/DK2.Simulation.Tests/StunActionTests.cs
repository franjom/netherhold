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
    /// <summary><c>CombatStates.Stunned</c>.</summary>
    private const int Stunned = 255;
    /// <summary><c>CombatStates.GettingUp</c>.</summary>
    private const int GettingUp = 257;
    private const int BoulderStunned = BoulderRules.StunnedState;
    private const int Starter = StatusEffectRules.StunStarterState;

    /// <summary>Action 52's art (<c>StunActionRules.StunArtSlot</c>).</summary>
    private const byte StunArt = 24;
    /// <summary>The late chooser's standing slot (LateArtChooser).</summary>
    private const byte StandingArt = 39;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void DirectEntryBeforeTheCreatureSweepPollsTheHandlerInTheSameTurn(bool missingArt)
    {
        (GameSimulation sim, CreatureState creature) = Start(Stunned, missingArt);
        sim.Tick();
        Assert.Equal((int)IdleActionId.Stun, CreatureCurrentAction.IndexOf(creature, sim.Database.CreatureById(creature.CreatureTypeId), sim.CurrentTick));
        Assert.Equal(StunArt, creature.ActionArtSlot);
        Assert.Equal(missingArt ? 0 : 1024, creature.ActionAnimationPhase);
        Assert.Equal(2, creature.ActionCount);
        Assert.True(creature.ActionAnimationFlags.HasFlag(ActionAnimationFlags.Stop));
    }

    /// <summary>The boulder's state runs 255's handler, but the callback (0x00499880) holds only for raw 255:
    /// the first poll ends action 52, and with no action the late chooser (0x0048BE50, 0x0048C369) replaces
    /// art 24 with the standing or movement clip that turn, as the assertions below verify.</summary>
    [Fact]
    public void BoulderStunLosesItsActionInItsFirstTurnAndTheChooserStandsIt()
    {
        (GameSimulation sim, CreatureState creature) = Start(BoulderStunned);
        sim.Tick();
        Assert.Equal(BoulderStunned, creature.Dk2StateId);
        Assert.Equal(IdleActionId.None, creature.IdleAction);
        Assert.Equal(StandingArt, creature.ActionArtSlot);
        sim.Tick();
        Assert.Equal(StandingArt, creature.ActionArtSlot);
    }

    /// <summary>0x0048BE50 returns before the advance when the chosen art resolves absent (0x0048C41A): the lost
    /// stun's clip stays, unadvanced.</summary>
    [Fact]
    public void WithoutStandingArtTheLostStunsClipStaysUnadvanced()
    {
        (GameSimulation sim, CreatureState creature) = Start(Stunned, standingArt: false);
        sim.Run(2);
        StatePlacement.Place(creature, CreatureStateMachine.Idle);
        sim.Tick();
        Assert.Equal(IdleActionId.None, creature.IdleAction);
        Assert.Equal(StunArt, creature.ActionArtSlot);
        int phase = creature.ActionAnimationPhase;
        sim.Tick();
        Assert.Equal(StunArt, creature.ActionArtSlot);
        Assert.Equal(phase, creature.ActionAnimationPhase);
    }

    [Fact]
    public void CallbackSetsStopAndHoldsRawState255RegardlessOfCompletedArt()
    {
        (GameSimulation sim, CreatureState creature) = Start(Stunned);
        sim.Tick();
        creature.ActionAnimationFlags |= ActionAnimationFlags.Complete;
        creature.ActionAnimationRate = 0;
        sim.Tick();
        Assert.True(creature.ActionAnimationFlags.HasFlag(ActionAnimationFlags.Stop));
        Assert.Equal(IdleActionId.Stun, creature.IdleAction);
        Assert.Equal(2, creature.ActionCount);
        Assert.Equal(StunArt, creature.ActionArtSlot);
    }

    [Fact]
    public void StopRunsThroughAuthoredStartMainAndEndWhileState255KeepsTheAction()
    {
        (GameSimulation sim, CreatureState creature) = Start(Stunned, segments: true);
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
        Assert.Equal(IdleActionId.Stun, creature.IdleAction);
        Assert.Equal(2, creature.ActionCount);
    }

    [Fact]
    public void ExpiryReplacesStunWithTheCountedGetUpAction()
    {
        (GameSimulation sim, CreatureState creature) = Start(Stunned, statusSystem: true);
        sim.Tick();
        creature.StunTicks = 1;
        sim.Tick();
        Assert.Equal(GettingUp, creature.Dk2StateId);
        Assert.Equal(IdleActionId.GetUp, creature.IdleAction);
        Assert.NotEqual(StunArt, creature.ActionArtSlot);
        Assert.Equal(0, creature.ActionUntilTick);
        Assert.Equal(1024, creature.ActionAnimationPhase);
        sim.Tick();
        Assert.Equal(2048, creature.ActionAnimationPhase);
        Assert.Equal(GettingUp, creature.Dk2StateId);
        Assert.Equal(IdleActionId.GetUp, creature.IdleAction);
    }

    [Fact]
    public void SaveRestoresTheHeldCallbackAndClock()
    {
        (GameSimulation sim, _) = Start(Stunned);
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
    public void LosingState255EndsTheActionAndLeavesTheClipToTheChooser()
    {
        (GameSimulation sim, CreatureState creature) = Start(Stunned);
        sim.Run(2);
        StatePlacement.Place(creature, CreatureStateMachine.Idle);
        sim.Tick();
        Assert.Equal(IdleActionId.None, creature.IdleAction);
        Assert.Equal(StandingArt, creature.ActionArtSlot);
        Assert.Equal(0, creature.ActionCount);
    }

    [Fact]
    public void StarterRequestsKnockdownSoundAndBeginsBeforeEntering255()
    {
        (GameSimulation sim, CreatureState creature) = Start(Starter);
        var sink = new ListEventSink();
        sim.ObserveWith(sink);
        sim.Tick();
        Assert.Equal(Stunned, creature.Dk2StateId);
        Assert.Equal(IdleActionId.Stun, creature.IdleAction);
        Assert.Equal(2, creature.ActionCount);
        Assert.Single(sink.Events, e => e.ThingSound?.Event == ThingSoundEvent.KnockedDown);
    }

    /// <summary>0x00491830 requests event 15 (0x00491862); the Stun Imps starter 0x00481020 makes no such request.</summary>
    [Theory]
    [InlineData(Stunned, 1)]
    [InlineData(Starter, 0)]
    public void OnlyTheDirectEntryFiresTheStunnedCreatureEvent(int state, int firings)
    {
        (GameSimulation sim, CreatureState creature) = Start(state, triggers: EventCounterTree.For(CreatureTriggerEvent.Stunned));
        creature.TriggerId = EventCounterTree.Root;
        sim.Tick();
        Assert.Equal(Stunned, creature.Dk2StateId);
        Assert.Equal(firings, sim.World.Triggers.Read(EventCounterTree.CountFlag));
    }

    /// <summary>Stun Imps' real target: a worker, whose own update leaves a stunned body alone.</summary>
    [Fact]
    public void AStarterStunnedImpKeepsTheActionThroughItsWorkerUpdate()
    {
        (GameSimulation sim, CreatureState imp) = Start(Starter, worker: true);
        sim.Run(3);
        Assert.Equal(Stunned, imp.Dk2StateId);
        Assert.Equal(IdleActionId.Stun, imp.IdleAction);
        Assert.Equal(StunArt, imp.ActionArtSlot);
        Assert.Equal(2, imp.ActionCount);
    }

    [Fact]
    public void ReplacementClearsTheOldSwingAndRetainsAMatchingClock()
    {
        (GameSimulation sim, CreatureState creature) = Start(Stunned);
        creature.SwingInProgress = true;
        creature.ActionArtSlot = StunArt;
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

    private static (GameSimulation Sim, CreatureState Creature) Start(int state, bool missingArt = false, bool statusSystem = false, bool segments = false,
        TriggerTree? triggers = null, bool worker = false, bool standingArt = true)
    {
        var slots = new CreatureAnimationTiming[CreatureDef.ArtSlotCount];
        slots[27] = new CreatureAnimationTiming { ResourceType = 6, FrameCount = 20, FramesPerSecond = 20 };
        if (standingArt)
        {
            slots[StandingArt] = new CreatureAnimationTiming { ResourceType = 6, FrameCount = 20, FramesPerSecond = 20 };
        }
        if (!missingArt)
        {
            slots[StunArt] = new CreatureAnimationTiming
            {
                ResourceType = 6, FrameCount = 20, FramesPerSecond = 20,
                Flags = segments ? CreatureAnimationFlags.StartSegment | CreatureAnimationFlags.EndSegment : CreatureAnimationFlags.None,
                StartSegmentFrames = segments ? (byte)5 : (byte)0,
                EndSegmentFrames = segments ? (byte)5 : (byte)0,
            };
        }
        CreatureDef body = worker ? Dk2TerrainFixture.Imp() : Dk2TerrainFixture.Goblin();
        CreatureDef definition = body with { CreatureId = 60, ArtSlots = slots, StunDuration = Fp32.FromDouble(30), GetUpFrames = 20, GetUpFramesPerSecond = 20 };
        GameDatabase database = Dk2TerrainFixture.Database(definition);
        var world = WorldState.FromMap(database, Dk2TerrainFixture.Map(), [PlayerIds.Unowned, PlayerIds.Neutral, PlayerIds.FirstKeeper]);
        CreatureState creature = world.SpawnCreature(database, definition.CreatureId, PlayerIds.FirstKeeper, new TilePos(3, 3));
        ISimulationSystem update = worker ? new ImpTaskSystem() : statusSystem ? new CreatureStatusSystem() : new CreatureExperienceSystem();
        return (new GameSimulation(database, world, 42, [new BeginSystem(creature, state), update], triggers), creature);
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
